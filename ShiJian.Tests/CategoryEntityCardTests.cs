using System.Linq;
using Avalonia;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Headless.XUnit;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ShiJian.Client.Controls.Category;
using ShiJian.Client.Librarys;
using ShiJian.Client.Models;
using Xunit;

namespace ShiJian.Tests;

public class CategoryEntityCardTests
{
    [AvaloniaFact]
    public void TagOptionButton_PointerOverChangesBackgroundUnderSimpleTheme()
    {
        var hoverBrush = new SolidColorBrush(Color.Parse("#22FFFFFF"));
        var button = new Button
        {
            Classes = { "tagOption" },
            Content = new TextBlock { Text = "开发" }
        };

        var normalStyle = new Style(x => x.OfType<Button>().Class("tagOption"));
        normalStyle.Setters.Add(new Setter(Button.BackgroundProperty, Brushes.Transparent));
        normalStyle.Setters.Add(new Setter(Button.TemplateProperty, new Avalonia.Controls.Templates.FuncControlTemplate<Button>((ctrl, scope) =>
            new Border
            {
                [!Border.BackgroundProperty] = ctrl[!Button.BackgroundProperty],
                Child = new ContentPresenter
                {
                    [!ContentPresenter.ContentProperty] = ctrl[!Button.ContentProperty]
                }
            })));

        var hoverStyle = new Style(x => x.OfType<Button>().Class("tagOption").Class(":pointerover"));
        hoverStyle.Setters.Add(new Setter(Button.BackgroundProperty, hoverBrush));

        var window = new Window
        {
            Width = 300,
            Height = 200,
            Content = button
        };
        window.Styles.Add(normalStyle);
        window.Styles.Add(hoverStyle);

        window.Show();
        Dispatcher.UIThread.RunJobs();

        try
        {
            Assert.Same(Brushes.Transparent, button.Background);

            ((IPseudoClasses)button.Classes).Set(":pointerover", true);
            Dispatcher.UIThread.RunJobs();

            Assert.Same(hoverBrush, button.Background);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void EntityCardPanel_VirtualizesRowsAndRebindsAfterScrollingAndFiltering()
    {
        var items = Enumerable.Range(0, 1000).Select(index => new CategoryEntityRow { PrimaryId = index }).ToArray();
        var list = new ListBox
        {
            ItemsSource = items,
            ItemsPanel = new FuncTemplate<Panel?>(() => new EntityCardPanel())
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(list, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
        var window = new Window { Width = 700, Height = 400, Content = list };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        try
        {
            var panel = list.FindDescendantOfType<EntityCardPanel>()!;
            var viewer = list.FindDescendantOfType<ScrollViewer>()!;
            Assert.InRange(panel.Children.Count, 3, 15);
            var first = list.ContainerFromIndex(0)!;
            var second = list.ContainerFromIndex(1)!;
            var third = list.ContainerFromIndex(2)!;
            Assert.Equal(first.Bounds.Y, second.Bounds.Y);
            Assert.Equal(first.Bounds.Y, third.Bounds.Y);
            Assert.True(second.Bounds.X > first.Bounds.X);
            Assert.True(third.Bounds.X > second.Bounds.X);
            Assert.Null(list.ContainerFromIndex(999));

            var detached = 0;
            foreach (var card in panel.Children)
                card.DetachedFromVisualTree += (_, _) => detached++;

            viewer.Offset = new Vector(0, 164);
            window.UpdateLayout();
            Assert.Same(first, list.ContainerFromIndex(0));
            viewer.Offset = new Vector(0, 164 + 60);
            window.UpdateLayout();
            Assert.Null(list.ContainerFromIndex(0));
            Assert.Same(second, list.ContainerFromIndex(1));
            for (var index = 3; index < 12; index++)
                Assert.True(list.ContainerFromIndex(index)?.IsVisible);

            viewer.ScrollToEnd();
            window.UpdateLayout();
            Assert.Equal(0, detached);
            Assert.Null(list.ContainerFromIndex(0));
            Assert.True(list.ContainerFromIndex(999)?.IsVisible);
            Assert.Same(items[999], list.ContainerFromIndex(999)?.DataContext);
            Assert.InRange(panel.Children.Count, 1, 15);

            list.ScrollIntoView(42);
            window.UpdateLayout();
            Assert.Same(items[42], list.ContainerFromIndex(42)?.DataContext);
            list.ItemsSource = new[] { items[99], items[20] };
            window.UpdateLayout();
            Assert.Equal(2, panel.Children.Count);
            Assert.Same(items[99], list.ContainerFromIndex(0)?.DataContext);
            Assert.Same(items[20], list.ContainerFromIndex(1)?.DataContext);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void EntityCardLayout_DoesNotClipDurationRowWithin156Height()
    {
        var todayText = new TextBlock { Text = "今日 1h29m", FontSize = 11 };
        var statsGrid = new Grid
        {
            Margin = new Thickness(0, 6, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Children = { todayText }
        };
        Grid.SetRow(statsGrid, 2);

        var header = new Border { Height = 32 };
        Grid.SetRow(header, 0);

        var titleStack = new StackPanel
        {
            Margin = new Thickness(0, 6, 0, 0),
            Spacing = 2,
            Children =
            {
                new TextBlock { Text = "Antigravity", FontSize = 13 },
                new TextBlock { Text = "Antigravity", FontSize = 11 }
            }
        };
        Grid.SetRow(titleStack, 1);

        var tagPill = new Button
        {
            Margin = new Thickness(0, 8, 0, 0),
            Height = 28,
            VerticalAlignment = VerticalAlignment.Bottom,
            Content = new TextBlock { Text = "AI", FontSize = 11 }
        };
        Grid.SetRow(tagPill, 3);

        var rootGrid = new Grid
        {
            RowDefinitions = RowDefinitions.Parse("Auto,Auto,Auto,*"),
            Children = { header, titleStack, statsGrid, tagPill }
        };

        var card = new Border
        {
            Width = 198,
            Height = 156,
            Padding = new Thickness(12, 10),
            BorderThickness = new Thickness(1),
            Child = rootGrid
        };

        var window = new Window { Width = 300, Height = 260, Content = card };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        try
        {
            Assert.True(statsGrid.Bounds.Height >= todayText.DesiredSize.Height);
            Assert.True(statsGrid.Bounds.Bottom <= tagPill.Bounds.Y);
            Assert.True(tagPill.Bounds.Bottom <= rootGrid.Bounds.Height + 0.5);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async System.Threading.Tasks.Task SlideMotion_AnimateYAndOpacityAsync_AppliesTargetState()
    {
        var banner = new Border
        {
            Width = 220,
            Height = 40,
            Opacity = 0,
            RenderTransform = new TranslateTransform { Y = -44 }
        };

        await SlideMotion.AnimateYAndOpacityAsync(
            banner,
            fromY: -44,
            toY: 0,
            fromOpacity: 0,
            toOpacity: 1,
            duration: TimeSpan.Zero,
            easing: new CubicEaseOut(),
            resetTransformOnComplete: false);

        Assert.Equal(1d, banner.Opacity);
        Assert.Equal(0d, SlideMotion.GetTranslateY(banner));

        await SlideMotion.AnimateYAndOpacityAsync(
            banner,
            fromY: 0,
            toY: -32,
            fromOpacity: 1,
            toOpacity: 0,
            duration: TimeSpan.Zero,
            easing: new CubicEaseIn(),
            resetTransformOnComplete: false);

        Assert.Equal(0d, banner.Opacity);
        Assert.Equal(-32d, SlideMotion.GetTranslateY(banner));
    }
}
