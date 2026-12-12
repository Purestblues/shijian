using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using ShiJian.Client.Librarys;
using Xunit;

namespace ShiJian.Tests;

public class SmoothScrollTests
{
    [Fact]
    public void ComputeSpringStep_GentleStartZeroOvershootAndConvergesWithinBudget()
    {
        var current = new Vector(0, 0);
        var velocity = Vector.Zero;
        var target = new Vector(0, SmoothScroll.WheelStepPx);
        var snapped = false;

        // 临界阻尼弹簧第 1 帧速度从 0 平滑起升，不应像一阶指数衰减那样骤跳超过 6%
        var firstFrame = SmoothScroll.ComputeSpringStep(
            current, velocity, target, 1.0 / 60.0, SmoothScroll.WheelSpringOmega, out var firstVel, out _);
        var firstFrameFraction = firstFrame.Y / target.Y;
        Assert.InRange(firstFrameFraction, 0.008, 0.06);
        Assert.True(firstVel.Y > 0);

        for (var frame = 0; frame < 60; frame++)
        {
            var next = SmoothScroll.ComputeSpringStep(
                current, velocity, target, 1.0 / 60.0, SmoothScroll.WheelSpringOmega, out velocity, out snapped);
            Assert.True(next.Y >= current.Y, "Offset should move monotonically toward target");
            Assert.True(next.Y <= target.Y + 1e-6, "Critically-damped spring must not overshoot target");
            current = next;
            if (snapped)
            {
                break;
            }
        }

        Assert.True(snapped, "Wheel spring scroll should converge cleanly within ~60 frames at 60Hz");
        Assert.Equal(target, current);
        Assert.Equal(Vector.Zero, velocity);
    }

    [Fact]
    public void ComputeSpringStep_IsFramerateIndependentAcross60HzAnd144Hz()
    {
        var target = new Vector(0, SmoothScroll.WheelStepPx * 2);

        var pos60 = Vector.Zero;
        var vel60 = Vector.Zero;
        for (var i = 0; i < 9; i++)
        {
            pos60 = SmoothScroll.ComputeSpringStep(
                pos60, vel60, target, 1.0 / 60.0, SmoothScroll.WheelSpringOmega, out vel60, out _);
        }

        // 144Hz 下模拟同样的 0.15s（取 21 帧 + 补足剩余时间）
        var pos144 = Vector.Zero;
        var vel144 = Vector.Zero;
        const double totalSeconds = 9.0 / 60.0;
        const double dt144 = 1.0 / 144.0;
        var steps144 = (int)Math.Floor(totalSeconds / dt144);
        for (var i = 0; i < steps144; i++)
        {
            pos144 = SmoothScroll.ComputeSpringStep(
                pos144, vel144, target, dt144, SmoothScroll.WheelSpringOmega, out vel144, out _);
        }
        var remainder = totalSeconds - steps144 * dt144;
        if (remainder > 1e-6)
        {
            pos144 = SmoothScroll.ComputeSpringStep(
                pos144, vel144, target, remainder, SmoothScroll.WheelSpringOmega, out vel144, out _);
        }

        Assert.InRange(Math.Abs(pos60.Y - pos144.Y), 0.0, 0.5);
        Assert.InRange(Math.Abs(vel60.Y - vel144.Y), 0.0, 2.0);
    }

    [Fact]
    public void ComputeSpringStep_MidFlightTargetUpdatePreservesVelocityContinuity()
    {
        var pos = Vector.Zero;
        var vel = Vector.Zero;
        var target1 = new Vector(0, SmoothScroll.WheelStepPx);

        for (var i = 0; i < 5; i++)
        {
            pos = SmoothScroll.ComputeSpringStep(
                pos, vel, target1, 1.0 / 60.0, SmoothScroll.WheelSpringOmega, out vel, out _);
        }

        Assert.True(vel.Y > 100.0, "Mid-flight spring should carry continuous velocity");

        var target2 = target1 + new Vector(0, SmoothScroll.WheelStepPx);
        var nextPos = SmoothScroll.ComputeSpringStep(
            pos, vel, target2, 1.0 / 60.0, SmoothScroll.WheelSpringOmega, out var nextVel, out var snapped);

        Assert.False(snapped);
        Assert.True(nextPos.Y > pos.Y);
        Assert.True(nextVel.Y >= vel.Y * 0.9, "Adding target mid-flight should smoothly accelerate without dropping velocity to zero");
    }

    [Fact]
    public void ComputeWheelStep_DistinguishesPrecisionTrackpadAndBurstAcceleration()
    {
        var precision = SmoothScroll.ComputeWheelStep(new Vector(0, -0.3), 16, new Vector(0, -0.3), out var precisionOmega);
        Assert.Equal(SmoothScroll.PrecisionSpringOmega, precisionOmega);
        Assert.Equal(0.3 * SmoothScroll.WheelStepPx, precision.Y, 3);

        var singleWheel = SmoothScroll.ComputeWheelStep(new Vector(0, -1.0), 300, Vector.Zero, out var wheelOmega);
        Assert.Equal(SmoothScroll.WheelSpringOmega, wheelOmega);
        Assert.Equal(SmoothScroll.WheelStepPx, singleWheel.Y, 3);

        var burstWheel = SmoothScroll.ComputeWheelStep(new Vector(0, -1.0), 40, new Vector(0, -1.0), out var burstOmega);
        Assert.Equal(SmoothScroll.WheelSpringOmega, burstOmega);
        Assert.True(burstWheel.Y > SmoothScroll.WheelStepPx);
        Assert.True(burstWheel.Y <= SmoothScroll.WheelStepPx * SmoothScroll.MaxBurstMultiplier);
    }

    [Fact]
    public void ComputeSpringStep_AlreadyWithinThreshold_SnapsImmediately()
    {
        var target = new Vector(0, 120);
        var current = new Vector(0, 119.85);

        var next = SmoothScroll.ComputeSpringStep(current, Vector.Zero, target, 1.0 / 60.0, out var nextVel, out var snapped);

        Assert.True(snapped);
        Assert.Equal(target, next);
        Assert.Equal(Vector.Zero, nextVel);
    }

    [AvaloniaFact]
    public async Task AnimateTo_ScrollBy_And_CancelAnimation_WorkAcrossModes()
    {
        var sv = new ScrollViewer
        {
            Height = 150,
            Content = new Border { Width = 200, Height = 1200 }
        };
        var window = new Window
        {
            Width = 260,
            Height = 160,
            Content = sv
        };

        try
        {
            SmoothScroll.EnsureRegistered();
            window.Show();
            Dispatcher.UIThread.RunJobs();

            // 减动效开启时：AnimateTo 直接落至目标位置，不启动插值动画
            Motion.SetEnabled(false);
            SmoothScroll.AnimateTo(sv, new Vector(0, 240));
            Assert.False(SmoothScroll.IsAnimating(sv));
            Assert.Equal(240.0, sv.Offset.Y, 1);

            // 开启动效时：AnimateTo / ScrollBy 平滑推进，CancelAnimation 立即停住
            Motion.SetEnabled(true);
            SmoothScroll.AnimateTo(sv, new Vector(0, 0), TimeSpan.FromMilliseconds(160));
            Assert.True(SmoothScroll.IsAnimating(sv));

            await Task.Delay(30);
            Dispatcher.UIThread.RunJobs();
            SmoothScroll.CancelAnimation(sv);
            Assert.False(SmoothScroll.IsAnimating(sv));

            SmoothScroll.ScrollBy(sv, new Vector(0, 180), TimeSpan.FromMilliseconds(120));
            Assert.True(SmoothScroll.IsAnimating(sv));
        }
        finally
        {
            SmoothScroll.CancelAnimation(sv);
            Motion.SetEnabled(true);
            window.Close();
        }
    }

    [AvaloniaFact]
    public void CanScrollInDirection_RespectsBoundariesAndNestedScrollViewer()
    {
        var inner = new ScrollViewer
        {
            Height = 120,
            Content = new Border { Width = 200, Height = 500 }
        };
        var outer = new ScrollViewer
        {
            Height = 200,
            Content = new StackPanel
            {
                Children =
                {
                    new Border { Height = 100 },
                    inner,
                    new Border { Height = 400 }
                }
            }
        };
        var window = new Window
        {
            Width = 300,
            Height = 220,
            Content = outer
        };

        try
        {
            SmoothScroll.EnsureRegistered();
            window.Show();
            Dispatcher.UIThread.RunJobs();

            // 顶部位置：只能向下滚（delta.Y < 0），不能继续向上滚（delta.Y > 0）
            Assert.True(SmoothScroll.CanScrollInDirection(outer, new Vector(0, -1)));
            Assert.False(SmoothScroll.CanScrollInDirection(outer, new Vector(0, 1)));
            Assert.True(SmoothScroll.CanScrollInDirection(inner, new Vector(0, -1)));
            Assert.False(SmoothScroll.CanScrollInDirection(inner, new Vector(0, 1)));

            // 触发滚轮向下滚动内层 ScrollViewer，再将外层滚下、内层回到顶部后测试边界穿透判断
            var centerInInner = inner.TranslatePoint(new Point(60, 40), window);
            Assert.NotNull(centerInInner);
            window.MouseWheel(centerInInner!.Value, new Vector(0, -1));
            Dispatcher.UIThread.RunJobs();

            // 将外层滚动到底部、内层归零后：向上的滚轮无法由内层消化，外层应能继续向上滚
            outer.Offset = new Vector(0, 100);
            inner.Offset = Vector.Zero;
            SmoothScroll.CancelAnimation(inner);
            SmoothScroll.CancelAnimation(outer);

            Assert.False(SmoothScroll.CanScrollInDirection(inner, new Vector(0, 1)));
            Assert.True(SmoothScroll.CanScrollInDirection(outer, new Vector(0, 1)));
        }
        finally
        {
            Motion.SetEnabled(true);
            window.Close();
        }
    }

    [AvaloniaFact]
    public void RepeatedWheelAtPendingBoundary_DoesNotJumpOrLeakToParent()
    {
        var inner = new ScrollViewer { Height = 120, Content = new Border { Height = 180 } };
        var outer = new ScrollViewer
        {
            Content = new StackPanel { Children = { inner, new Border { Height = 500 } } }
        };
        var window = new Window { Width = 320, Height = 240, Content = outer };
        try
        {
            SmoothScroll.EnsureRegistered();
            Motion.SetEnabled(true);
            window.Show();
            Dispatcher.UIThread.RunJobs();
            var point = new Point(50, 50);
            window.MouseWheel(point, new Vector(0, -1));
            window.MouseWheel(point, new Vector(0, -1));
            Assert.True(SmoothScroll.IsAnimating(inner));
            Assert.False(SmoothScroll.IsAnimating(outer));
            Assert.InRange(inner.Offset.Y, 0, 30);

            window.MouseWheel(point, new Vector(0, 1));
            Assert.False(SmoothScroll.IsAnimating(outer));
            SmoothScroll.CancelAnimation(inner);
            inner.ScrollToEnd();
            window.MouseWheel(point, new Vector(0, -1));
            Assert.True(SmoothScroll.IsAnimating(outer));
        }
        finally
        {
            SmoothScroll.CancelAnimation(inner);
            SmoothScroll.CancelAnimation(outer);
            window.Close();
        }
    }

    [AvaloniaFact]
    public void MotionDisabled_DoesNotInterceptWheelAndUsesDefaultJump()
    {
        var sv = new ScrollViewer
        {
            Height = 150,
            Content = new Border { Width = 200, Height = 600 }
        };
        var window = new Window
        {
            Width = 260,
            Height = 160,
            Content = sv
        };

        try
        {
            SmoothScroll.EnsureRegistered();
            Motion.SetEnabled(false);
            window.Show();
            Dispatcher.UIThread.RunJobs();

            window.MouseWheel(new Point(50, 50), new Vector(0, -1));
            Dispatcher.UIThread.RunJobs();

            // 减动效关闭平滑插值后应由默认滚轮逻辑直接完成滚动
            Assert.True(sv.Offset.Y > 0);
        }
        finally
        {
            Motion.SetEnabled(true);
            window.Close();
        }
    }

    [AvaloniaFact]
    public void MotionEnabled_MouseWheelStartsSpringAnimation()
    {
        var sv = new ScrollViewer
        {
            Height = 150,
            Content = new Border { Width = 200, Height = 1200 }
        };
        var window = new Window
        {
            Width = 260,
            Height = 160,
            Content = sv
        };

        try
        {
            SmoothScroll.EnsureRegistered();
            Motion.SetEnabled(true);
            window.Show();
            Dispatcher.UIThread.RunJobs();

            window.MouseWheel(new Point(50, 50), new Vector(0, -1));
            Assert.True(SmoothScroll.IsAnimating(sv));
        }
        finally
        {
            SmoothScroll.CancelAnimation(sv);
            Motion.SetEnabled(true);
            window.Close();
        }
    }
}
