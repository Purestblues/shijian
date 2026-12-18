using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows.Input;
using ShiJian.Client.Librarys.Image;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ShiJian.Client.Foundation;
using ShiJian.Client.Foundation.Rx;
using ShiJian.Client.Librarys;

namespace ShiJian.Client.Controls.Base;

public class IconSelect : TemplatedControl
{
    public static readonly DirectProperty<IconSelect, List<string>> IconsProperty =
        AvaloniaProperty.RegisterDirect<IconSelect, List<string>>(
            nameof(Icons),
            o => o.Icons,
            (o, v) => o.Icons = v);

    public static readonly DirectProperty<IconSelect, string> URLProperty =
        AvaloniaProperty.RegisterDirect<IconSelect, string>(
            nameof(URL),
            o => o.URL,
            (o, v) => o.URL = v);

    public static readonly DirectProperty<IconSelect, bool> IsOpenProperty =
        AvaloniaProperty.RegisterDirect<IconSelect, bool>(
            nameof(IsOpen),
            o => o.IsOpen,
            (o, v) => o.IsOpen = v);

    public static readonly StyledProperty<string?> TintColorProperty =
        AvaloniaProperty.Register<IconSelect, string?>(nameof(TintColor));

    public static readonly DirectProperty<IconSelect, IBrush?> EffectiveIconBrushProperty =
        AvaloniaProperty.RegisterDirect<IconSelect, IBrush?>(
            nameof(EffectiveIconBrush),
            o => o.EffectiveIconBrush);

    private List<string> _icons = new();
    private bool _isOpen;
    private string _url = string.Empty;
    private IBrush? _effectiveIconBrush;
    private Popup? _popup;
    private Avalonia.Controls.Window? _attachedWindow;
    private IDisposable? _isOpenSubscription;

    public IconSelect()
    {
        Focusable = true;
        URL = CategoryIconCatalog.DefaultIconKey;
        ShowSelectCommand = AsyncRelayCommand.Create(OnToggleSelect);
        FileSelectCommand = AsyncRelayCommand.CreateFromTask(OnFileSelect);
        LoadIcons();
        UpdateEffectiveIconBrush();
    }

    public List<string> Icons
    {
        get => _icons;
        set => SetAndRaise(IconsProperty, ref _icons, value);
    }

    public string URL
    {
        get => _url;
        set => SetAndRaise(URLProperty, ref _url, value);
    }

    public bool IsOpen
    {
        get => _isOpen;
        set => SetAndRaise(IsOpenProperty, ref _isOpen, value);
    }

    public string? TintColor
    {
        get => GetValue(TintColorProperty);
        set => SetValue(TintColorProperty, value);
    }

    public IBrush? EffectiveIconBrush
    {
        get => _effectiveIconBrush;
        private set => SetAndRaise(EffectiveIconBrushProperty, ref _effectiveIconBrush, value);
    }

    protected override Type StyleKeyOverride => typeof(IconSelect);

    public ICommand ShowSelectCommand { get; private set; }
    public ICommand FileSelectCommand { get; private set; }

    private void LoadIcons()
    {
        Icons = new List<string>(CategoryIconCatalog.AllKeys);
    }

    private void OnToggleSelect()
    {
        IsOpen = !IsOpen;
    }

    private async Task OnFileSelect()
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel?.StorageProvider is not { } storage)
            return;

        var result = await storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Images")
                {
                    Patterns = ["*.png", "*.jpg", "*.jpeg"]
                }
            ]
        });

        if (result is { Count: > 0 } && result[0].TryGetLocalPath() is { } path)
        {
            URL = path;
            IsOpen = false;
        }
    }

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);

        DetachPopupEvents();
        _popup = e.NameScope.Find<Popup>("Popup");
        AttachPopupEvents();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _isOpenSubscription?.Dispose();
        _isOpenSubscription = this.GetObservable(IsOpenProperty).Subscribe(OnIsOpenChanged);
        ChartColorHelper.ThemeChanged += OnThemeChanged;
        UpdateEffectiveIconBrush();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ChartColorHelper.ThemeChanged -= OnThemeChanged;
        _isOpenSubscription?.Dispose();
        _isOpenSubscription = null;
        DetachPopupEvents();
        DetachTopLevelEvents();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TintColorProperty)
            UpdateEffectiveIconBrush();
    }

    private void OnThemeChanged()
    {
        if (Dispatcher.UIThread.CheckAccess())
            UpdateEffectiveIconBrush();
        else
            Dispatcher.UIThread.Post(UpdateEffectiveIconBrush);
    }

    private void UpdateEffectiveIconBrush()
    {
        if (!string.IsNullOrWhiteSpace(TintColor) && Color.TryParse(TintColor, out _))
        {
            var resolved = ChartColorHelper.Resolve(TintColor, isSystem: false);
            if (Color.TryParse(resolved, out var parsed))
            {
                EffectiveIconBrush = new SolidColorBrush(parsed);
                return;
            }
        }

        EffectiveIconBrush = Application.Current?.FindResource("DefaultTextBrush") as IBrush ?? Brushes.Gray;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape && IsOpen)
        {
            IsOpen = false;
            e.Handled = true;
        }

        base.OnKeyDown(e);
    }

    private void AttachPopupEvents()
    {
        if (_popup == null) return;
        _popup.Closed += OnPopupClosed;
    }

    private void DetachPopupEvents()
    {
        if (_popup == null) return;
        _popup.Closed -= OnPopupClosed;
    }

    private void OnPopupClosed(object? sender, EventArgs e)
    {
        IsOpen = false;
    }

    private void OnIsOpenChanged(bool isOpen)
    {
        if (isOpen)
            AttachTopLevelEvents();
        else
            DetachTopLevelEvents();
    }

    private void AttachTopLevelEvents()
    {
        DetachTopLevelEvents();

        _attachedWindow = TopLevel.GetTopLevel(this) as Avalonia.Controls.Window;
        if (_attachedWindow == null) return;

        _attachedWindow.AddHandler(
            InputElement.PointerPressedEvent,
            OnTopLevelPointerPressed,
            RoutingStrategies.Tunnel);
    }

    private void DetachTopLevelEvents()
    {
        if (_attachedWindow == null) return;

        _attachedWindow.RemoveHandler(
            InputElement.PointerPressedEvent,
            OnTopLevelPointerPressed);
        _attachedWindow = null;
    }

    private void OnTopLevelPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var source = e.Source as Visual;
        if (source == null) return;

        if (IsDescendantOf(source, _popup?.Child))
            return;

        if (IsDescendantOf(source, this))
            return;

        IsOpen = false;
    }

    private static bool IsDescendantOf(Visual? node, Visual? ancestor)
    {
        if (node == null || ancestor == null) return false;
        if (node == ancestor) return true;

        var current = node.GetVisualParent();
        while (current != null)
        {
            if (current == ancestor)
                return true;
            current = current.GetVisualParent();
        }

        return false;
    }
}
