using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ShiJian.Client.Controls.Input;

namespace ShiJian.Client.Librarys;

/// <summary>
/// 全局应用内平滑滚动拦截器（N13 + Interaction Motion Redesign）。
/// 为应用内 <see cref="ScrollViewer"/> 提供基于二阶临界阻尼弹簧（位置与速度 C1 连续）的双模态惯性滚动
/// （离散滚轮长滑行 / 高精度触控板高阻尼）与程序化曲线跳转（<see cref="AnimateTo"/> / <see cref="ScrollBy"/>），
/// 遵循 <see cref="Motion.IsEnabled"/> 系统减动效偏好，并处理嵌套边界穿透与滑块拖拽打断。
/// </summary>
public static class SmoothScroll
{
    /// <summary>单格离散鼠标滚轮的基础滚动步长（像素）</summary>
    public const double WheelStepPx = 87.0;

    /// <summary>离散鼠标滚轮临界阻尼弹簧角频率（rad/s）：柔和加速起滑 + ~500ms 无极滑行收敛</summary>
    public const double WheelSpringOmega = 11.5;

    /// <summary>高精度触控板/自由滚轮微增量临界阻尼弹簧角频率（rad/s）：跟手不粘滞且平滑过滤微小抖动</summary>
    public const double PrecisionSpringOmega = 20.0;

    /// <summary>低于该滚轮 delta 幅度判定为高精度触控板/微增量手势</summary>
    public const double PrecisionDeltaThreshold = 0.85;

    /// <summary>距离目标小于该阈值（像素）且速度低于 <see cref="SnapVelocityPxPerSec"/> 时对齐并结束动画</summary>
    public const double SnapThresholdPx = 0.25;

    /// <summary>弹簧收尾吸附的速度阈值（像素/秒）</summary>
    public const double SnapVelocityPxPerSec = 2.0;

    /// <summary>连续滚轮同向连击加速时间窗口（毫秒）</summary>
    public const double BurstWindowMs = 240.0;

    /// <summary>连击加速最大倍率</summary>
    public const double MaxBurstMultiplier = 1.35;

    /// <summary>未消费累积待滚距离上限（像素），兼顾长页面连续甩滚惯性与可控边界</summary>
    public const double MaxPendingDeltaPx = 2400.0;

    public static readonly AttachedProperty<bool> IsEnabledProperty =
        AvaloniaProperty.RegisterAttached<Control, ScrollViewer, bool>(
            "IsEnabled",
            defaultValue: true,
            inherits: true);

    public static bool GetIsEnabled(AvaloniaObject obj) => obj.GetValue(IsEnabledProperty);
    public static void SetIsEnabled(AvaloniaObject obj, bool value) => obj.SetValue(IsEnabledProperty, value);

    private enum ScrollAnimMode
    {
        CriticallyDampedSpring,
        TimedCurve
    }

    private sealed class ScrollAnimState
    {
        public ScrollAnimMode Mode;
        public Vector StartOffset;
        public Vector TargetOffset;
        public Vector LastAppliedOffset;
        public Vector Velocity;
        public Vector LastWheelDelta;
        public long LastWheelTickMs;
        public long LastWheelStopwatchTick;
        public TimeSpan LastFrameTimestamp;
        public double SpringOmega = WheelSpringOmega;
        public double CurveElapsedSeconds;
        public double CurveDurationSeconds;
        public Easing CurveEasing = MotionTokens.Standard();
        public bool IsAnimating;
        public TopLevel? AttachedTopLevel;
    }

    private static readonly ConditionalWeakTable<ScrollViewer, ScrollAnimState> States = new();
    private static readonly List<WeakReference<ScrollViewer>> ActiveViewers = [];
    private static readonly object RegistrationLock = new();
    private static bool _isRegistered;
    private static bool _frameScheduled;

    /// <summary>幂等注册全局 <see cref="ScrollViewer"/> 滚轮平滑、滑块拖拽打断、键盘翻页与减动效监听</summary>
    public static void EnsureRegistered()
    {
        lock (RegistrationLock)
        {
            if (_isRegistered) return;
            _isRegistered = true;

            InputElement.PointerWheelChangedEvent.AddClassHandler<ScrollViewer>(
                OnScrollViewerPointerWheelChanged,
                RoutingStrategies.Tunnel,
                handledEventsToo: false);

            InputElement.PointerPressedEvent.AddClassHandler<ScrollViewer>(
                OnScrollViewerPointerPressed,
                RoutingStrategies.Tunnel,
                handledEventsToo: true);

            InputElement.KeyDownEvent.AddClassHandler<ScrollViewer>(
                OnScrollViewerKeyDown,
                RoutingStrategies.Bubble,
                handledEventsToo: false);

            Motion.Changed += OnMotionChanged;
        }
    }

    /// <summary>查询 ScrollViewer 是否处于平滑滚动中</summary>
    public static bool IsAnimating(ScrollViewer? viewer)
        => viewer != null && States.TryGetValue(viewer, out var state) && state.IsAnimating;

    /// <summary>取消指定 ScrollViewer 正在进行的平滑惯性（用于拖拽滚动条、显式置位等场景）</summary>
    public static void CancelAnimation(ScrollViewer? viewer)
    {
        if (viewer == null) return;
        if (States.TryGetValue(viewer, out var state))
        {
            state.IsAnimating = false;
            state.TargetOffset = viewer.Offset;
            state.StartOffset = viewer.Offset;
            state.LastAppliedOffset = viewer.Offset;
            state.Velocity = Vector.Zero;
            state.LastFrameTimestamp = TimeSpan.Zero;
            state.CurveElapsedSeconds = 0;
        }
    }

    /// <summary>程序化平滑滚动至指定坐标，使用标准减速曲线；减动效开启或距离极小时直接到位</summary>
    public static void AnimateTo(ScrollViewer? viewer, Vector targetOffset, TimeSpan? duration = null)
    {
        if (viewer == null) return;

        var clamped = ClampOffset(viewer, targetOffset);
        var effectiveDuration = duration ?? MotionTokens.M;

        if (!Motion.IsEnabled || !GetIsEnabled(viewer) || effectiveDuration <= TimeSpan.Zero)
        {
            CancelAnimation(viewer);
            viewer.Offset = clamped;
            return;
        }

        if ((clamped - viewer.Offset).Length <= SnapThresholdPx)
        {
            CancelAnimation(viewer);
            viewer.Offset = clamped;
            return;
        }

        var topLevel = TopLevel.GetTopLevel(viewer);
        if (topLevel == null)
        {
            CancelAnimation(viewer);
            viewer.Offset = clamped;
            return;
        }

        var state = States.GetOrCreateValue(viewer);
        state.Mode = ScrollAnimMode.TimedCurve;
        state.StartOffset = viewer.Offset;
        state.TargetOffset = clamped;
        state.LastAppliedOffset = viewer.Offset;
        state.Velocity = Vector.Zero;
        state.LastFrameTimestamp = TimeSpan.Zero;
        state.CurveElapsedSeconds = 0;
        state.CurveDurationSeconds = effectiveDuration.TotalSeconds;
        state.CurveEasing = MotionTokens.Standard();
        state.AttachedTopLevel = topLevel;

        if (!state.IsAnimating)
        {
            state.IsAnimating = true;
            TrackActiveViewer(viewer);
        }

        ScheduleNextFrame(topLevel);
    }

    /// <summary>程序化平滑相对增量滚动（支持连按叠加未完成目标）</summary>
    public static void ScrollBy(ScrollViewer? viewer, Vector delta, TimeSpan? duration = null)
    {
        if (viewer == null) return;

        var baseOffset = States.TryGetValue(viewer, out var state) && state.IsAnimating
            ? state.TargetOffset
            : viewer.Offset;

        AnimateTo(viewer, baseOffset + delta, duration);
    }

    /// <summary>根据滚轮/触控板增量和连击间隔计算单次目标位移及匹配的临界阻尼弹簧角频率</summary>
    public static Vector ComputeWheelStep(Vector delta, double elapsedMs, Vector previousDelta, out double springOmega)
    {
        var magnitude = Math.Max(Math.Abs(delta.X), Math.Abs(delta.Y));
        if (magnitude > 0 && magnitude < PrecisionDeltaThreshold)
        {
            springOmega = PrecisionSpringOmega;
            return new Vector(-delta.X * WheelStepPx, -delta.Y * WheelStepPx);
        }

        springOmega = WheelSpringOmega;
        var multiplier = 1.0;

        var sameSignY = Math.Abs(delta.Y) > 1e-6 && Math.Sign(delta.Y) == Math.Sign(previousDelta.Y);
        var sameSignX = Math.Abs(delta.X) > 1e-6 && Math.Sign(delta.X) == Math.Sign(previousDelta.X);
        if ((sameSignY || sameSignX) && elapsedMs > 0 && elapsedMs < BurstWindowMs)
        {
            multiplier = 1.0 + (MaxBurstMultiplier - 1.0) * (1.0 - elapsedMs / BurstWindowMs);
        }

        return new Vector(-delta.X * WheelStepPx * multiplier, -delta.Y * WheelStepPx * multiplier);
    }

    /// <summary>使用默认离散滚轮弹簧角频率计算临界阻尼弹簧下一帧位置与速度</summary>
    public static Vector ComputeSpringStep(
        Vector current,
        Vector velocity,
        Vector target,
        double dtSeconds,
        out Vector nextVelocity,
        out bool snapped)
        => ComputeSpringStep(current, velocity, target, dtSeconds, WheelSpringOmega, out nextVelocity, out snapped);

    /// <summary>
    /// 使用二阶临界阻尼弹簧（Critically-Damped Spring）精确解析解计算下一帧位置与速度。
    /// 位置与速度 C1 连续、零过冲、严格帧率无关。
    /// </summary>
    public static Vector ComputeSpringStep(
        Vector current,
        Vector velocity,
        Vector target,
        double dtSeconds,
        double angularFrequency,
        out Vector nextVelocity,
        out bool snapped)
    {
        var dt = Math.Clamp(dtSeconds, 0.0, 0.05);
        var omega = Math.Max(0.1, angularFrequency);

        var nextX = StepAxisSpring(current.X, velocity.X, target.X, dt, omega, out var nextVelX, out var snapX);
        var nextY = StepAxisSpring(current.Y, velocity.Y, target.Y, dt, omega, out var nextVelY, out var snapY);

        nextVelocity = new Vector(nextVelX, nextVelY);
        snapped = snapX && snapY;
        return snapped ? target : new Vector(nextX, nextY);
    }

    private static double StepAxisSpring(
        double current,
        double velocity,
        double target,
        double dt,
        double omega,
        out double nextVelocity,
        out bool snapped)
    {
        var delta = current - target;
        if (Math.Abs(delta) <= SnapThresholdPx && Math.Abs(velocity) <= SnapVelocityPxPerSec)
        {
            nextVelocity = 0.0;
            snapped = true;
            return target;
        }

        var exp = Math.Exp(-omega * dt);
        var temp = velocity + omega * delta;
        var next = target + (delta + temp * dt) * exp;
        var nextVel = (velocity - omega * temp * dt) * exp;

        if (Math.Abs(target - next) <= SnapThresholdPx && Math.Abs(nextVel) <= SnapVelocityPxPerSec)
        {
            nextVelocity = 0.0;
            snapped = true;
            return target;
        }

        nextVelocity = nextVel;
        snapped = false;
        return next;
    }

    /// <summary>判断 ScrollViewer 在指定滚轮方向上是否仍有可滚动空间</summary>
    public static bool CanScrollInDirection(ScrollViewer sv, Vector wheelDelta)
    {
        var current = sv.Offset;
        var target = States.TryGetValue(sv, out var state) && state.IsAnimating && !HasExternalOffsetChange(sv, state)
            ? state.TargetOffset
            : current;

        var maxOffset = GetMaxOffset(sv);
        var canVertical = sv.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled
                          && maxOffset.Y > 0.5
                          && Math.Abs(wheelDelta.Y) > 1e-6;
        if (canVertical)
        {
            if (wheelDelta.Y > 0 && Math.Max(current.Y, target.Y) > SnapThresholdPx) return true;
            if (wheelDelta.Y < 0 && Math.Min(current.Y, target.Y) < maxOffset.Y - SnapThresholdPx) return true;
        }

        var canHorizontal = sv.HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled
                            && maxOffset.X > 0.5
                            && Math.Abs(wheelDelta.X) > 1e-6;
        if (canHorizontal)
        {
            if (wheelDelta.X > 0 && Math.Max(current.X, target.X) > SnapThresholdPx) return true;
            if (wheelDelta.X < 0 && Math.Min(current.X, target.X) < maxOffset.X - SnapThresholdPx) return true;
        }

        return false;
    }

    private static void OnMotionChanged(object? sender, EventArgs e)
    {
        if (Motion.IsEnabled) return;

        Dispatcher.UIThread.Post(SnapAllActiveToTarget);
    }

    private static void SnapAllActiveToTarget()
    {
        for (int i = ActiveViewers.Count - 1; i >= 0; i--)
        {
            if (ActiveViewers[i].TryGetTarget(out var sv) && States.TryGetValue(sv, out var state))
            {
                if (state.IsAnimating)
                {
                    sv.Offset = ClampOffset(sv, state.TargetOffset);
                }
                state.IsAnimating = false;
                state.LastAppliedOffset = sv.Offset;
                state.Velocity = Vector.Zero;
                state.LastFrameTimestamp = TimeSpan.Zero;
                state.CurveElapsedSeconds = 0;
            }
            ActiveViewers.RemoveAt(i);
        }
        _frameScheduled = false;
    }

    private static void OnScrollViewerPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not ScrollViewer sv) return;
        if (IsInsideScrollBar(e.Source as Visual, sv))
        {
            CancelAnimation(sv);
        }
    }

    private static void OnScrollViewerKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || sender is not ScrollViewer sv) return;
        if (!sv.IsEnabled || !sv.IsEffectivelyVisible) return;
        if (!Motion.IsEnabled || !GetIsEnabled(sv)) return;
        if (e.KeyModifiers != KeyModifiers.None) return;
        if (e.Key is not (Key.PageUp or Key.PageDown or Key.Home or Key.End)) return;
        if (IsEditableOrManagedListSource(e.Source as Visual, sv)) return;
        if (sv.VerticalScrollBarVisibility == ScrollBarVisibility.Disabled) return;

        var maxOffset = GetMaxOffset(sv);
        if (maxOffset.Y <= 0.5) return;

        var currentTargetY = States.TryGetValue(sv, out var st) && st.IsAnimating ? st.TargetOffset.Y : sv.Offset.Y;
        var pageStep = Math.Max(48.0, sv.Viewport.Height * 0.85);
        double targetY = e.Key switch
        {
            Key.PageDown => currentTargetY + pageStep,
            Key.PageUp => currentTargetY - pageStep,
            Key.Home => 0.0,
            Key.End => maxOffset.Y,
            _ => currentTargetY
        };

        targetY = Math.Clamp(targetY, 0.0, maxOffset.Y);
        if (Math.Abs(targetY - sv.Offset.Y) <= SnapThresholdPx && Math.Abs(targetY - currentTargetY) <= SnapThresholdPx)
            return;

        AnimateTo(sv, new Vector(sv.Offset.X, targetY));
        e.Handled = true;
    }

    private static void OnScrollViewerPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        if (e.Handled || sender is not ScrollViewer sv) return;
        if (!sv.IsEnabled || !sv.IsEffectivelyVisible) return;
        if (!Motion.IsEnabled || !GetIsEnabled(sv)) return;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;

        var effectiveDelta = e.Delta;
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)
            && Math.Abs(effectiveDelta.X) < 1e-6
            && Math.Abs(effectiveDelta.Y) > 1e-6
            && sv.HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled
            && GetMaxOffset(sv).X > 0.5)
        {
            effectiveDelta = new Vector(effectiveDelta.Y, 0);
        }

        // 优先让更内层的可滚动容器消化本次滚轮；仅当内层无法在该方向继续滚动时才由外层接管
        if (HasInnerScrollableConsumer(sv, e.Source as Visual, effectiveDelta))
        {
            return;
        }

        if (!CanScrollInDirection(sv, effectiveDelta))
        {
            return;
        }

        var state = States.GetOrCreateValue(sv);

        // 若外部操作（拖拽滚动条或编程重置）修改了 Offset，则从最新 Offset 重新起算
        var externalReset = !state.IsAnimating
                            || state.Mode != ScrollAnimMode.CriticallyDampedSpring
                            || HasExternalOffsetChange(sv, state);
        if (externalReset)
        {
            state.Mode = ScrollAnimMode.CriticallyDampedSpring;
            state.TargetOffset = sv.Offset;
            state.LastAppliedOffset = sv.Offset;
            state.Velocity = Vector.Zero;
            state.LastFrameTimestamp = TimeSpan.Zero;
        }

        var nowMs = Environment.TickCount64;
        var elapsedMs = state.LastWheelTickMs > 0 ? Math.Max(0.0, nowMs - state.LastWheelTickMs) : BurstWindowMs + 1;
        var step = ComputeWheelStep(effectiveDelta, elapsedMs, state.LastWheelDelta, out var springOmega);
        state.LastWheelTickMs = nowMs;
        state.LastWheelStopwatchTick = Stopwatch.GetTimestamp();
        state.LastWheelDelta = effectiveDelta;
        state.SpringOmega = springOmega;

        var maskedStep = new Vector(
            sv.HorizontalScrollBarVisibility != ScrollBarVisibility.Disabled ? step.X : 0,
            sv.VerticalScrollBarVisibility != ScrollBarVisibility.Disabled ? step.Y : 0);

        // 若滚轮在中途反向，将对应轴的目标基点重置到当前 Offset，再叠加新步长，确保反向立刻响应且速度平滑转向
        var reverseX = IsOppositeDirection(maskedStep.X, state.TargetOffset.X - sv.Offset.X);
        var reverseY = IsOppositeDirection(maskedStep.Y, state.TargetOffset.Y - sv.Offset.Y);
        var baseTargetX = reverseX ? sv.Offset.X : state.TargetOffset.X;
        var baseTargetY = reverseY ? sv.Offset.Y : state.TargetOffset.Y;
        state.Velocity = new Vector(reverseX ? 0 : state.Velocity.X, reverseY ? 0 : state.Velocity.Y);

        var rawTarget = new Vector(baseTargetX + maskedStep.X, baseTargetY + maskedStep.Y);
        var clampedPending = new Vector(
            sv.Offset.X + Math.Clamp(rawTarget.X - sv.Offset.X, -MaxPendingDeltaPx, MaxPendingDeltaPx),
            sv.Offset.Y + Math.Clamp(rawTarget.Y - sv.Offset.Y, -MaxPendingDeltaPx, MaxPendingDeltaPx));

        var nextTarget = ClampOffset(sv, clampedPending);
        if ((nextTarget - sv.Offset).Length <= SnapThresholdPx && state.Velocity.Length <= SnapVelocityPxPerSec)
        {
            CancelAnimation(sv);
            e.Handled = true;
            return;
        }

        state.TargetOffset = nextTarget;
        state.LastAppliedOffset = sv.Offset;
        state.AttachedTopLevel = TopLevel.GetTopLevel(sv);

        if (!state.IsAnimating)
        {
            state.IsAnimating = true;
            state.LastFrameTimestamp = TimeSpan.Zero;
            TrackActiveViewer(sv);
        }

        ScheduleNextFrame(state.AttachedTopLevel);
        e.Handled = true;
    }

    private static bool IsOppositeDirection(double step, double remaining)
        => (step > 1e-6 && remaining < -1e-6) || (step < -1e-6 && remaining > 1e-6);

    private static bool IsInsideScrollBar(Visual? source, ScrollViewer owner)
    {
        var cursor = source;
        while (cursor != null && !ReferenceEquals(cursor, owner))
        {
            if (cursor is Thumb or ScrollBar) return true;
            cursor = cursor.GetVisualParent();
        }
        return false;
    }

    private static bool IsEditableOrManagedListSource(Visual? source, ScrollViewer owner)
    {
        var cursor = source;
        while (cursor != null && !ReferenceEquals(cursor, owner))
        {
            if (cursor is TextBox or InputBox or KeyGestureCapture or ListBoxItem or ComboBox)
                return true;
            cursor = cursor.GetVisualParent();
        }
        return false;
    }

    private static bool HasInnerScrollableConsumer(ScrollViewer outer, Visual? source, Vector delta)
    {
        var cursor = source;
        while (cursor != null && !ReferenceEquals(cursor, outer))
        {
            if (cursor is ScrollViewer inner
                && inner.IsEnabled
                && inner.IsEffectivelyVisible
                && CanScrollInDirection(inner, delta))
            {
                return true;
            }
            cursor = cursor.GetVisualParent();
        }
        return false;
    }

    private static bool HasExternalOffsetChange(ScrollViewer sv, ScrollAnimState state)
    {
        return (sv.Offset - state.LastAppliedOffset).Length > 1.5;
    }

    private static Vector GetMaxOffset(ScrollViewer sv)
    {
        var maxX = Math.Max(0.0, sv.Extent.Width - sv.Viewport.Width);
        var maxY = Math.Max(0.0, sv.Extent.Height - sv.Viewport.Height);
        return new Vector(maxX, maxY);
    }

    private static Vector ClampOffset(ScrollViewer sv, Vector offset)
    {
        var max = GetMaxOffset(sv);
        return new Vector(
            Math.Clamp(offset.X, 0.0, max.X),
            Math.Clamp(offset.Y, 0.0, max.Y));
    }

    private static void TrackActiveViewer(ScrollViewer sv)
    {
        for (int i = ActiveViewers.Count - 1; i >= 0; i--)
        {
            if (!ActiveViewers[i].TryGetTarget(out var existing))
            {
                ActiveViewers.RemoveAt(i);
            }
            else if (ReferenceEquals(existing, sv))
            {
                return;
            }
        }
        ActiveViewers.Add(new WeakReference<ScrollViewer>(sv));
    }

    private static void ScheduleNextFrame(TopLevel? preferredTopLevel)
    {
        if (_frameScheduled) return;

        var topLevel = preferredTopLevel ?? FindActiveTopLevel();
        if (topLevel == null)
        {
            SnapAllActiveToTarget();
            return;
        }

        _frameScheduled = true;
        topLevel.RequestAnimationFrame(OnAnimationFrame);
    }

    private static TopLevel? FindActiveTopLevel()
    {
        for (int i = ActiveViewers.Count - 1; i >= 0; i--)
        {
            if (ActiveViewers[i].TryGetTarget(out var sv) && States.TryGetValue(sv, out var state))
            {
                var tl = TopLevel.GetTopLevel(sv) ?? state.AttachedTopLevel;
                if (tl != null) return tl;
            }
        }
        return null;
    }

    private static void OnAnimationFrame(TimeSpan timestamp)
    {
        _frameScheduled = false;

        if (!Motion.IsEnabled)
        {
            SnapAllActiveToTarget();
            return;
        }

        TopLevel? nextTopLevel = null;

        for (int i = ActiveViewers.Count - 1; i >= 0; i--)
        {
            if (!ActiveViewers[i].TryGetTarget(out var sv)
                || !States.TryGetValue(sv, out var state)
                || !state.IsAnimating)
            {
                ActiveViewers.RemoveAt(i);
                continue;
            }

            if (!sv.IsEffectivelyVisible || TopLevel.GetTopLevel(sv) == null)
            {
                state.IsAnimating = false;
                state.Velocity = Vector.Zero;
                ActiveViewers.RemoveAt(i);
                continue;
            }

            if (HasExternalOffsetChange(sv, state))
            {
                // 用户拖拽了滚动条或业务代码显式复位 Offset，停止惯性追踪
                state.IsAnimating = false;
                state.Velocity = Vector.Zero;
                state.LastAppliedOffset = sv.Offset;
                ActiveViewers.RemoveAt(i);
                continue;
            }

            var maxOffset = GetMaxOffset(sv);
            var target = new Vector(
                Math.Clamp(state.TargetOffset.X, 0.0, maxOffset.X),
                Math.Clamp(state.TargetOffset.Y, 0.0, maxOffset.Y));
            state.TargetOffset = target;

            double dt;
            if (state.LastFrameTimestamp == TimeSpan.Zero)
            {
                dt = state.LastWheelStopwatchTick > 0
                    ? Math.Clamp(Stopwatch.GetElapsedTime(state.LastWheelStopwatchTick).TotalSeconds, 1.0 / 240.0, 1.0 / 60.0)
                    : 1.0 / 120.0;
            }
            else
            {
                dt = Math.Max(0.001, (timestamp - state.LastFrameTimestamp).TotalSeconds);
            }
            state.LastFrameTimestamp = timestamp;

            Vector next;
            bool snapped;

            if (state.Mode == ScrollAnimMode.TimedCurve)
            {
                state.CurveElapsedSeconds += Math.Clamp(dt, 0.0, 0.1);
                var raw = state.CurveDurationSeconds <= 0
                    ? 1.0
                    : Math.Clamp(state.CurveElapsedSeconds / state.CurveDurationSeconds, 0.0, 1.0);
                var eased = state.CurveEasing.Ease(raw);
                next = new Vector(
                    state.StartOffset.X + (target.X - state.StartOffset.X) * eased,
                    state.StartOffset.Y + (target.Y - state.StartOffset.Y) * eased);
                snapped = raw >= 1.0;
                if (snapped) next = target;
            }
            else
            {
                next = ComputeSpringStep(sv.Offset, state.Velocity, target, dt, state.SpringOmega, out var nextVel, out snapped);
                next = new Vector(
                    Math.Clamp(next.X, 0.0, maxOffset.X),
                    Math.Clamp(next.Y, 0.0, maxOffset.Y));

                // 触及可滚边界时清零对应轴朝向边界的速度，避免余速顶住边界空转
                var velX = (next.X <= 0.0 && nextVel.X < 0.0) || (next.X >= maxOffset.X && nextVel.X > 0.0)
                    ? 0.0
                    : nextVel.X;
                var velY = (next.Y <= 0.0 && nextVel.Y < 0.0) || (next.Y >= maxOffset.Y && nextVel.Y > 0.0)
                    ? 0.0
                    : nextVel.Y;
                state.Velocity = new Vector(velX, velY);
            }

            sv.Offset = next;
            state.LastAppliedOffset = sv.Offset;

            if (snapped)
            {
                state.IsAnimating = false;
                state.Velocity = Vector.Zero;
                state.LastFrameTimestamp = TimeSpan.Zero;
                state.CurveElapsedSeconds = 0;
                ActiveViewers.RemoveAt(i);
            }
            else
            {
                nextTopLevel ??= TopLevel.GetTopLevel(sv) ?? state.AttachedTopLevel;
            }
        }

        if (ActiveViewers.Count > 0)
        {
            ScheduleNextFrame(nextTopLevel);
        }
    }
}
