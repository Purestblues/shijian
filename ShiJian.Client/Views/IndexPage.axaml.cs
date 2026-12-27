using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using ShiJian.Client.Librarys;
using ShiJian.Client.ViewModels;

namespace ShiJian.Client.Views;

public partial class IndexPage : UserControl
{
    /// <summary>总览卡错峰进场（比整页动得轻一点）。整页淡入由 PageContainer 统一播放</summary>
    private static readonly Animation CardAnimation = CreateFade((int)MotionTokens.M.TotalMilliseconds);

    private bool _entered;

    private IndexPageViewModel? _viewModel;
    private Control? _pressedStatCard;

    public IndexPage()
    {
        InitializeComponent();
        DataContext = ServiceLocator.GetRequiredService<IndexPageViewModel>();

        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        SizeChanged += OnPageSizeChanged;
    }

    private async void OnLoaded(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_viewModel == null && DataContext is IndexPageViewModel vm)
        {
            _viewModel = vm;
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        }

        SyncHeroSummaryLayout();
        SyncStructureChartsLayout();

        if (_entered) return;
        _entered = true;

        // 首帧直接用最终状态，别在页面进场时再叠一层展开动画
        if (CustomRangeHost != null)
            ExpandMotion.ApplyFinal(CustomRangeHost, _viewModel?.IsCustomRange == true);

        await StaggerHeroStripAsync();
    }

    private void OnUnloaded(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        if (_viewModel == null) return;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel = null;
    }

    private void OnPageSizeChanged(object? sender, SizeChangedEventArgs e)
    {
        SyncHeroSummaryLayout();
        SyncStructureChartsLayout();
    }

    /// <summary>「自定义」范围面板：切换周期时按参考项目的方式做高度展开 / 收起</summary>
    private void OnViewModelPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(IndexPageViewModel.IsSingleDayPeriod))
        {
            SyncStructureChartsLayout();
            return;
        }

        if (e.PropertyName is nameof(IndexPageViewModel.HasTopEntitySummary)
            or nameof(IndexPageViewModel.HasTopCategorySummary))
        {
            SyncHeroSummaryLayout();
            return;
        }

        if (e.PropertyName != nameof(IndexPageViewModel.IsCustomRange) || CustomRangeHost == null) return;
        _ = ExpandMotion.SetExpandedAsync(CustomRangeHost, _viewModel?.IsCustomRange == true);
    }

    private void OnClickableStatCardPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control card && e.GetCurrentPoint(card).Properties.IsLeftButtonPressed)
            _pressedStatCard = card;
        else
            _pressedStatCard = null;
    }

    private void OnClickableStatCardPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var pressed = _pressedStatCard;
        _pressedStatCard = null;
        if (e.InitialPressMouseButton != MouseButton.Left) return;
        if (!ReferenceEquals(pressed, sender)) return;
        if (sender is Control { Tag: string filter } card &&
            new Rect(card.Bounds.Size).Contains(e.GetPosition(card)) &&
            DataContext is IndexPageViewModel vm)
            vm.OpenRankingCommand.Execute(filter);
    }

    /// <summary>
    /// 摘要条响应式排布：宽窗单行展示（中间摘要自动约束宽度并省略），窄窗换至第二行，
    /// 避免右侧「查看趋势与习惯」按钮溢出裁切。
    /// </summary>
    private void SyncHeroSummaryLayout()
    {
        if (HeroHighlightsGrid == null) return;

        var hasHighlights = _viewModel == null ||
                            _viewModel.HasTopEntitySummary ||
                            _viewModel.HasTopCategorySummary;
        HeroHighlightsGrid.IsVisible = hasHighlights;
        if (!hasHighlights) return;

        var width = Bounds.Width > 0 ? Bounds.Width : 1000;
        if (width >= 960)
        {
            Grid.SetRow(HeroHighlightsGrid, 0);
            Grid.SetColumn(HeroHighlightsGrid, 1);
            Grid.SetColumnSpan(HeroHighlightsGrid, 1);
            HeroHighlightsGrid.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right;
            HeroHighlightsGrid.Margin = new Thickness(0);
            if (TopEntityHighlightBorder != null)
            {
                TopEntityHighlightBorder.BorderThickness = new Thickness(1, 0, 0, 0);
                TopEntityHighlightBorder.Padding = new Thickness(16, 2, 0, 2);
            }
        }
        else
        {
            Grid.SetRow(HeroHighlightsGrid, 1);
            Grid.SetColumn(HeroHighlightsGrid, 0);
            Grid.SetColumnSpan(HeroHighlightsGrid, 3);
            HeroHighlightsGrid.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
            HeroHighlightsGrid.Margin = new Thickness(0, 6, 0, 0);
            if (TopEntityHighlightBorder != null)
            {
                TopEntityHighlightBorder.BorderThickness = new Thickness(0);
                TopEntityHighlightBorder.Padding = new Thickness(0, 2, 0, 2);
            }
        }
    }

    /// <summary>
    /// 概览 Row 1 自适应排布：
    /// - 多日模式：隐藏 24h 时钟环，两栏平分（时段柱图 + 分类占比）
    /// - 单日宽窗（>= 900）：三栏并排（24h 时钟环 | 24h 时段分布 | 分类占比）
    /// - 单日窄窗（&lt; 900）：两行排布（上排时钟环 + 分类占比，下排时段柱图全宽）
    /// </summary>
    private void SyncStructureChartsLayout()
    {
        if (StructureChartsGrid == null || ClockCard == null || HourlyBarCard == null || CategoryDonutCard == null)
            return;

        var isSingleDay = _viewModel?.IsSingleDayPeriod ?? true;
        var width = Bounds.Width > 0 ? Bounds.Width : 1000;

        if (!isSingleDay)
        {
            StructureChartsGrid.RowDefinitions = RowDefinitions.Parse("228");
            StructureChartsGrid.ColumnDefinitions = ColumnDefinitions.Parse("10*,12,9*");
            Grid.SetRow(HourlyBarCard, 0);
            Grid.SetColumn(HourlyBarCard, 0);
            Grid.SetColumnSpan(HourlyBarCard, 1);
            Grid.SetRow(CategoryDonutCard, 0);
            Grid.SetColumn(CategoryDonutCard, 2);
            return;
        }

        if (width >= 900)
        {
            StructureChartsGrid.RowDefinitions = RowDefinitions.Parse("232");
            StructureChartsGrid.ColumnDefinitions = ColumnDefinitions.Parse("252,12,13*,12,10*");
            Grid.SetRow(ClockCard, 0);
            Grid.SetColumn(ClockCard, 0);
            Grid.SetRow(HourlyBarCard, 0);
            Grid.SetColumn(HourlyBarCard, 2);
            Grid.SetColumnSpan(HourlyBarCard, 1);
            Grid.SetRow(CategoryDonutCard, 0);
            Grid.SetColumn(CategoryDonutCard, 4);
        }
        else
        {
            StructureChartsGrid.RowDefinitions = RowDefinitions.Parse("228,12,212");
            StructureChartsGrid.ColumnDefinitions = ColumnDefinitions.Parse("260,12,*");
            Grid.SetRow(ClockCard, 0);
            Grid.SetColumn(ClockCard, 0);
            Grid.SetRow(CategoryDonutCard, 0);
            Grid.SetColumn(CategoryDonutCard, 2);
            Grid.SetRow(HourlyBarCard, 2);
            Grid.SetColumn(HourlyBarCard, 0);
            Grid.SetColumnSpan(HourlyBarCard, 3);
        }
    }

    private async Task StaggerHeroStripAsync()
    {
        var strip = HeroSummaryStrip;
        if (strip == null) return;

        if (!Motion.IsEnabled)
        {
            strip.Opacity = 1;
            return;
        }

        strip.Opacity = 0;
        await AnimateCardAsync(strip, TimeSpan.Zero);
    }

    private static async Task AnimateCardAsync(Control card, TimeSpan delay)
    {
        if (delay > TimeSpan.Zero) await Task.Delay(delay);

        try
        {
            await CardAnimation.RunAsync(card);
        }
        catch
        {
            card.Opacity = 1;
        }
    }

    private static Animation CreateFade(int durationMs)
    {
        return new Animation
        {
            Duration = TimeSpan.FromMilliseconds(durationMs),
            Easing = MotionTokens.Enter(),
            FillMode = FillMode.Forward,
            Children =
            {
                new KeyFrame
                {
                    Cue = new Cue(0d),
                    Setters =
                    {
                        new Setter(OpacityProperty, 0d)
                    }
                },
                new KeyFrame
                {
                    Cue = new Cue(1d),
                    Setters =
                    {
                        new Setter(OpacityProperty, 1d)
                    }
                }
            }
        };
    }
}
