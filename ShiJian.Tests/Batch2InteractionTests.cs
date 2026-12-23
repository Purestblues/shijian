using System;
using System.Collections.Generic;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ShiJian.Client.Controls.Apps;
using ShiJian.Client.Controls.Button;
using ShiJian.Client.Controls.Select;
using ShiJian.Client.Models;
using ShiJian.Client.Servicers;
using ShiJian.Client.Views;
using Xunit;

namespace ShiJian.Tests;

public class Batch2InteractionTests
{
    private static Select CreateSelectWithOptions(out List<SelectItemModel> options)
    {
        options =
        [
            new SelectItemModel { Name = "近期活跃", Data = "recent" },
            new SelectItemModel { Name = "累计时长", Data = "total" },
            new SelectItemModel { Name = "名称排序", Data = "name" }
        ];

        return new Select
        {
            Width = 140,
            Options = options,
            SelectedItem = options[0]
        };
    }

    private static (Visual Root, Point RootPoint) ResolveRootPoint(Visual target, Point localPoint)
    {
        var root = (TopLevel.GetTopLevel(target) as Visual) ?? target;
        if (!ReferenceEquals(root, target) && target.TranslatePoint(localPoint, root) is { } translated)
            return (root, translated);
        return (root, localPoint);
    }

    private static PointerPressedEventArgs CreateLeftPressed(IInputElement target, Point point)
    {
        var pointer = new Avalonia.Input.Pointer(Avalonia.Input.Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true);
        var props = new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed);
        var (root, rootPoint) = ResolveRootPoint((Visual)target, point);
        return new PointerPressedEventArgs(target, pointer, root, rootPoint, 0, props, KeyModifiers.None);
    }

    private static PointerReleasedEventArgs CreateLeftReleased(IInputElement target, Point point)
    {
        var pointer = new Avalonia.Input.Pointer(Avalonia.Input.Pointer.GetNextFreeId(), PointerType.Mouse, isPrimary: true);
        var props = new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased);
        var (root, rootPoint) = ResolveRootPoint((Visual)target, point);
        return new PointerReleasedEventArgs(target, pointer, root, rootPoint, 0, props, KeyModifiers.None, MouseButton.Left);
    }

    private static void SetControlSizeForTest(Control control, double width, double height)
    {
        if (control.Bounds.Width <= 0 || control.Bounds.Height <= 0)
        {
            control.Measure(new Size(width, height));
            control.Arrange(new Rect(0, 0, width, height));
        }
    }

    private static T? GetPrivateField<T>(object instance, string fieldName) where T : class
    {
        var field = instance.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        return field?.GetValue(instance) as T;
    }

    private static void InvokePrivate(object instance, string methodName, params object?[] args)
    {
        var method = instance.GetType().GetMethod(methodName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.NotNull(method);
        method!.Invoke(instance, args);
    }

    [AvaloniaFact]
    public void Select_OptionPressDoesNotCommitOrClose_ReleaseCommitsAndMarksHandled()
    {
        var select = CreateSelectWithOptions(out var options);
        var changedCount = 0;
        select.OnSelectedItemChanged += (_, _) => changedCount++;

        var window = new Window { Width = 400, Height = 300, Content = select };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        try
        {
            select.IsOpen = true;
            Dispatcher.UIThread.RunJobs();

            var container = GetPrivateField<StackPanel>(select, "_optionsContainer");
            Assert.NotNull(container);
            Assert.Equal(3, container!.Children.Count);

            var secondOption = Assert.IsType<Option>(container.Children[1]);
            Assert.False(secondOption.AutoToggleOnPress);
            TopLevel.GetTopLevel(secondOption)?.UpdateLayout();
            SetControlSizeForTest(secondOption, 120, 32);

            // Press alone must NOT close popup or change selection
            var insidePoint = new Point(
                Math.Max(1, secondOption.Bounds.Width / 2),
                Math.Max(1, secondOption.Bounds.Height / 2));
            var pressArgs = CreateLeftPressed(secondOption, insidePoint);
            secondOption.RaiseEvent(pressArgs);
            Assert.True(pressArgs.Handled);
            Assert.True(select.IsOpen);
            Assert.Equal(options[0].Name, select.SelectedItem.Name);
            Assert.Equal(0, changedCount);

            // Release on same option within bounds commits selection and closes popup
            var releaseArgs = CreateLeftReleased(secondOption, insidePoint);
            secondOption.RaiseEvent(releaseArgs);
            Assert.True(releaseArgs.Handled);
            Assert.False(select.IsOpen);
            Assert.Equal(options[1].Name, select.SelectedItem.Name);
            Assert.Equal(1, changedCount);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Select_OptionDragOutRelease_DoesNotCommitSelection()
    {
        var select = CreateSelectWithOptions(out var options);
        var changedCount = 0;
        select.OnSelectedItemChanged += (_, _) => changedCount++;

        var window = new Window { Width = 400, Height = 300, Content = select };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        try
        {
            select.IsOpen = true;
            Dispatcher.UIThread.RunJobs();

            var container = GetPrivateField<StackPanel>(select, "_optionsContainer")!;
            var secondOption = Assert.IsType<Option>(container.Children[1]);
            TopLevel.GetTopLevel(secondOption)?.UpdateLayout();
            SetControlSizeForTest(secondOption, 120, 32);

            secondOption.RaiseEvent(CreateLeftPressed(secondOption, new Point(10, 10)));
            var outsideRelease = CreateLeftReleased(secondOption, new Point(-50, -50));
            secondOption.RaiseEvent(outsideRelease);

            Assert.True(outsideRelease.Handled);
            Assert.Equal(options[0].Name, select.SelectedItem.Name);
            Assert.Equal(0, changedCount);
            Assert.True(select.IsOpen);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Select_PopupBorderBlankArea_BlocksPressAndRelease()
    {
        var select = CreateSelectWithOptions(out _);
        var window = new Window { Width = 400, Height = 300, Content = select };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        try
        {
            select.IsOpen = true;
            Dispatcher.UIThread.RunJobs();

            var popupBorder = GetPrivateField<Border>(select, "_popupBorder");
            Assert.NotNull(popupBorder);

            var pressArgs = CreateLeftPressed(popupBorder!, new Point(2, 2));
            popupBorder!.RaiseEvent(pressArgs);
            Assert.True(pressArgs.Handled);

            var releaseArgs = CreateLeftReleased(popupBorder, new Point(2, 2));
            popupBorder.RaiseEvent(releaseArgs);
            Assert.True(releaseArgs.Handled);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Select_KeyboardNavigation_SupportsDownEnterAndEscape()
    {
        var select = CreateSelectWithOptions(out var options);
        var changedCount = 0;
        select.OnSelectedItemChanged += (_, _) => changedCount++;

        var window = new Window { Width = 400, Height = 300, Content = select };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        try
        {
            select.Focus();

            // Down opens popup
            select.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Down });
            Assert.True(select.IsOpen);

            // Down moves highlight to index 1, Enter commits
            select.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Down });
            select.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            Assert.False(select.IsOpen);
            Assert.Equal(options[1].Name, select.SelectedItem.Name);
            Assert.Equal(1, changedCount);

            // Open again, move down, press Escape -> keeps previous selection
            select.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            Assert.True(select.IsOpen);
            select.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Down });
            select.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape });
            Assert.False(select.IsOpen);
            Assert.Equal(options[1].Name, select.SelectedItem.Name);
            Assert.Equal(1, changedCount);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void AppsPage_CardReleaseWithoutMatchingPress_DoesNotOpenDetail()
    {
        var item = new AppsLibraryItem { Key = "app:1", PrimaryId = 1, Name = "TestApp" };
        var card = new AppsLibraryCard
        {
            Width = 300,
            Height = 156,
            DataContext = item
        };
        var window = new Window { Width = 400, Height = 300, Content = card };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        try
        {
            // Verify guard via reflection on AppsPage methods without needing full DI
            var page = (AppsPage)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(AppsPage));
            var executed = 0;
            var vmType = typeof(ShiJian.Client.ViewModels.AppsPageViewModel);
            var vm = (ShiJian.Client.ViewModels.AppsPageViewModel)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(vmType);
            var cmdField = vmType.GetField("<OpenDetailCommand>k__BackingField", BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.NotNull(cmdField);
            var command = new TestRelayCommand(_ => executed++);
            cmdField!.SetValue(vm, command);

            var vmField = typeof(AppsPage).GetField("_vm", BindingFlags.Instance | BindingFlags.NonPublic)!;
            vmField.SetValue(page, vm);

            // Release without preceding press (simulating Popup light-dismiss mouse-up)
            InvokePrivate(page, "OnCardPointerReleased", card, CreateLeftReleased(card, new Point(20, 20)));
            Assert.Equal(0, executed);

            // Full press + release on same card opens detail
            var pressPoint = new Point(20, 20);
            var pressedArgs = CreateLeftPressed(card, pressPoint);
            InvokePrivate(page, "OnCardPointerPressed", card, pressedArgs);
            Assert.Same(card, GetPrivateField<Control>(page, "_pressedCard"));
            var releaseArgs = CreateLeftReleased(card, pressPoint);
            InvokePrivate(page, "OnCardPointerReleased", card, releaseArgs);
            Assert.Equal(1, executed);

            // Press on card + release outside card does not open detail
            InvokePrivate(page, "OnCardPointerPressed", card, CreateLeftPressed(card, new Point(20, 20)));
            InvokePrivate(page, "OnCardPointerReleased", card, CreateLeftReleased(card, new Point(-10, -10)));
            Assert.Equal(1, executed);
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public void Themes_ContainSamePolarityHoverTokensAcrossDarkLightAndAzure()
    {
        var app = Application.Current!;
        var variants = new[]
        {
            ThemeVariant.Dark,
            ThemeVariant.Light,
            ThemeServicer.Azure
        };

        var requiredKeys = new[]
        {
            "Surface3HoverBrush",
            "HoverBackgroundBrush",
            "HoverBackgroundTransparentBrush",
            "DangerTransparentBrush",
            "ThemeHoverBrush",
            "ThemePressedBrush",
            "DangerHoverBrush",
            "DangerPressedBrush",
            "TabOptionTextBrush"
        };

        foreach (var variant in variants)
        {
            foreach (var key in requiredKeys)
            {
                Assert.True(app.TryGetResource(key, variant, out var resource),
                    $"Missing resource '{key}' in theme '{variant}'.");
                Assert.IsAssignableFrom<ISolidColorBrush>(resource);
            }

            app.TryGetResource("HoverBackgroundBrush", variant, out var hoverObj);
            app.TryGetResource("HoverBackgroundTransparentBrush", variant, out var hoverTransObj);
            var hover = Assert.IsAssignableFrom<ISolidColorBrush>(hoverObj).Color;
            var hoverTrans = Assert.IsAssignableFrom<ISolidColorBrush>(hoverTransObj).Color;

            Assert.Equal(0, hoverTrans.A);
            Assert.Equal(hover.R, hoverTrans.R);
            Assert.Equal(hover.G, hoverTrans.G);
            Assert.Equal(hover.B, hoverTrans.B);

            app.TryGetResource("DangerBrush", variant, out var dangerObj);
            app.TryGetResource("DangerTransparentBrush", variant, out var dangerTransObj);
            var danger = Assert.IsAssignableFrom<ISolidColorBrush>(dangerObj).Color;
            var dangerTrans = Assert.IsAssignableFrom<ISolidColorBrush>(dangerTransObj).Color;

            Assert.Equal(0, dangerTrans.A);
            Assert.Equal(danger.R, dangerTrans.R);
            Assert.Equal(danger.G, dangerTrans.G);
            Assert.Equal(danger.B, dangerTrans.B);
        }
    }

    [AvaloniaFact]
    public void Controls_UseNonTransparentOrSamePolarityHoverBrushes()
    {
        var app = Application.Current!;
        var select = CreateSelectWithOptions(out _);
        var button = new ShiJian.Client.Controls.Button.Button { Content = "OK", Classes = { "primary" } };
        var ghost = new ShiJian.Client.Controls.Button.Button { Content = "Ghost", Classes = { "ghost" } };
        var closeBtn = new IconButton { Classes = { "window-close" } };

        var panel = new StackPanel { Children = { select, button, ghost, closeBtn } };
        var window = new Window { Width = 400, Height = 300, Content = panel };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        try
        {
            var variant = app.ActualThemeVariant;
            app.TryGetResource("Surface3HoverBrush", variant, out var s3Hover);
            app.TryGetResource("ThemeHoverBrush", variant, out var themeHover);
            app.TryGetResource("HoverBackgroundTransparentBrush", variant, out var hoverTrans);
            app.TryGetResource("DangerTransparentBrush", variant, out var dangerTrans);

            Assert.Same(hoverTrans, ghost.Background);
            Assert.Same(dangerTrans, closeBtn.Background);

            ((IPseudoClasses)select.Classes).Set(":pointerover", true);
            ((IPseudoClasses)button.Classes).Set(":pointerover", true);
            Dispatcher.UIThread.RunJobs();

            Assert.Same(s3Hover, select.Background);
            Assert.Same(themeHover, button.Background);
        }
        finally
        {
            window.Close();
        }
    }

    private sealed class TestRelayCommand(Action<object?> execute) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => execute(parameter);
    }
}
