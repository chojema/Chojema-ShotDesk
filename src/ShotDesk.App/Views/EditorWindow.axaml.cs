using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using SkiaSharp;
using ShotDesk.App.Controls;
using ShotDesk.Core.Editor;
using ShotDesk.Core.Localization;
using ShotDesk.Core.Platform;
using ShotDesk.Core.Settings;

namespace ShotDesk.App.Views;

public partial class EditorWindow : Window
{
    private const double CanvasMargin = 28;
    private const double PanMargin = 96;

    private readonly AppSettings _settings;
    private readonly IClipboardService? _clipboard;
    private readonly IOcrService? _ocrService;
    private readonly Func<Task>? _onNewCapture;
    private readonly Action? _onOpenSettings;
    private readonly SkiaEditorCanvas _canvas;
    private readonly TextBlock _statusText;
    private readonly Popup _fileCopyFeedback;
    private readonly TextBlock _fileCopyFeedbackText;
    private IDisposable? _fileCopyFeedbackTimer;
    private readonly TextBlock _dimensionsText;
    private readonly Button _btnEraseTransparent;
    private readonly Button _btnFillColor;
    private readonly Button _btnSmartFill;
    private readonly StackPanel _cursorActions;
    private readonly Button _btnDeleteCursor;
    private readonly StackPanel _cropActions;
    private readonly Button _btnApplyCrop;
    private readonly Button _btnCancelCrop;
    private readonly StackPanel _magicWandOptions;
    private readonly StackPanel _cursorStampOptions;
    private readonly List<Button> _cursorKindButtons = new();
    private readonly TextBlock _wandToleranceLabel;
    private readonly Slider _wandToleranceSlider;
    private readonly TextBlock _wandToleranceValue;
    private readonly CheckBox _wandContiguousCheck;
    private readonly Border _historyBar;
    private readonly StackPanel _historyPanel;
    private readonly ScrollViewer _canvasScroll;
    private readonly Border _canvasFrame;
    private readonly TextBlock _zoomText;
    private readonly Button _btnZoomFit;
    private readonly Button _btnZoomActual;
    private readonly List<(byte[] PngBytes, string Label, string? FilePath)> _history = new();
    private readonly List<Button> _toolButtons = new();
    private string? _imageFilePath;
    private string? _saveTargetPath;
    private bool _fitToWindow;
    private bool _allowCloseImmediately;
    private bool _isPromptingSave;
    private bool _isClosed;
    private bool _isSpaceDown;
    private bool _isPanning;
    private Point _panStartPointer;
    private Vector _panStartOffset;

    public EditorWindow() : this(new AppSettings(), null, () => Task.CompletedTask)
    {
    }

    public EditorWindow(
        AppSettings settings,
        IClipboardService? clipboard,
        Func<Task>? onNewCapture,
        Action? onOpenSettings = null,
        IOcrService? ocrService = null)
    {
        _settings = settings;
        _clipboard = clipboard;
        _onNewCapture = onNewCapture;
        _onOpenSettings = onOpenSettings;
        _ocrService = ocrService;

        InitializeComponent();

        try
        {
            var asmName = typeof(EditorWindow).Assembly.GetName().Name;
            using var iconStream = Avalonia.Platform.AssetLoader.Open(new Uri($"avares://{asmName}/Assets/shotdesk.png"));
            Icon = new WindowIcon(iconStream);
        }
        catch { }

        var newCapBtn = this.FindControl<Button>("BtnNewCapture")!;
        if (_onNewCapture is null)
            newCapBtn.IsVisible = false;

        AddHandler(DragDrop.DropEvent, OnDrop);

        _canvas = this.FindControl<SkiaEditorCanvas>("EditorCanvas")!;
        _statusText = this.FindControl<TextBlock>("StatusText")!;
        _fileCopyFeedback = this.FindControl<Popup>("FileCopyFeedback")!;
        _fileCopyFeedbackText = this.FindControl<TextBlock>("FileCopyFeedbackText")!;
        _dimensionsText = this.FindControl<TextBlock>("DimensionsText")!;
        _btnEraseTransparent = this.FindControl<Button>("BtnEraseTransparent")!;
        _btnFillColor = this.FindControl<Button>("BtnFillColor")!;
        _btnSmartFill = this.FindControl<Button>("BtnSmartFill")!;
        _cursorActions = this.FindControl<StackPanel>("CursorActions")!;
        _btnDeleteCursor = this.FindControl<Button>("BtnDeleteCursor")!;
        _cropActions = this.FindControl<StackPanel>("CropActions")!;
        _btnApplyCrop = this.FindControl<Button>("BtnApplyCrop")!;
        _btnCancelCrop = this.FindControl<Button>("BtnCancelCrop")!;
        _magicWandOptions = this.FindControl<StackPanel>("MagicWandOptions")!;
        _cursorStampOptions = this.FindControl<StackPanel>("CursorStampOptions")!;
        _wandToleranceLabel = this.FindControl<TextBlock>("WandToleranceLabel")!;
        _wandToleranceSlider = this.FindControl<Slider>("WandToleranceSlider")!;
        _wandToleranceValue = this.FindControl<TextBlock>("WandToleranceValue")!;
        _wandContiguousCheck = this.FindControl<CheckBox>("WandContiguousCheck")!;
        _historyBar = this.FindControl<Border>("HistoryBar")!;
        _historyPanel = this.FindControl<StackPanel>("HistoryPanel")!;
        _canvasScroll = this.FindControl<ScrollViewer>("CanvasScrollViewer")!;
        _canvasFrame = this.FindControl<Border>("CanvasFrame")!;
        _zoomText = this.FindControl<TextBlock>("ZoomText")!;
        _btnZoomFit = this.FindControl<Button>("BtnZoomFit")!;
        _btnZoomActual = this.FindControl<Button>("BtnZoomActual")!;

        _canvas.RequestTextAsync = async () =>
        {
            var prompt = new TextPromptWindow();
            return await prompt.ShowDialog<string?>(this);
        };
        _canvas.DocumentChanged += (_, _) =>
        {
            UpdateCanvasLayout();
            UpdateCursorActions();
            UpdateStatus();
        };
        _canvas.ZoomChanged += (_, z) =>
        {
            _zoomText.Text = $"{Math.Round(z * 100)}%";
            UpdateCanvasMargin();
        };
        _canvasScroll.SizeChanged += (_, _) => UpdateCanvasLayout();
        _canvasScroll.AddHandler(PointerWheelChangedEvent, OnCanvasPointerWheelChanged, RoutingStrategies.Tunnel);
        _canvasScroll.AddHandler(PointerPressedEvent, OnCanvasScrollPointerPressed, RoutingStrategies.Tunnel);
        _canvasScroll.AddHandler(PointerMovedEvent, OnCanvasScrollPointerMoved, RoutingStrategies.Tunnel);
        _canvasScroll.AddHandler(PointerReleasedEvent, OnCanvasScrollPointerReleased, RoutingStrategies.Tunnel);
        _canvas.SelectionChanged += (_, _) => UpdateSelectionButtons();
        _canvas.CropModeChanged += (_, _) => UpdateCropUi();
        _canvas.ColorPicked += (_, c) =>
            _statusText.Text = $"{LocalizedStrings.Current.StatusColorPicked} #{c.Red:X2}{c.Green:X2}{c.Blue:X2}";

        ApplyLocalization();
        SetImageFilePath(null);
        LoadPlaceholderIfEmpty();
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void ApplyLocalization()
    {
        var L = LocalizedStrings.Current;
        Title = L.EditorTitle;
        this.FindControl<Button>("BtnNewCapture")!.Content = L.ActionNewCapture;
        this.FindControl<Button>("BtnOpen")!.Content = L.ActionOpenFile;
        this.FindControl<Button>("BtnPaste")!.Content = L.ActionPaste;
        this.FindControl<Button>("BtnOcr")!.Content = L.ActionOcr;
        this.FindControl<TextBlock>("HistoryLabel")!.Text = L.HistoryLabel;
        this.FindControl<Button>("BtnCopy")!.Content = L.ActionCopy;
        this.FindControl<Button>("BtnCopyFileName")!.Content = L.ActionCopyFileName;
        this.FindControl<Button>("BtnCopyFilePath")!.Content = L.ActionCopyFilePath;
        this.FindControl<Button>("BtnSave")!.Content = L.ActionSave;
        this.FindControl<TextBlock>("EmptyTitle")!.Text = L.EmptyTitle;
        this.FindControl<TextBlock>("EmptyHint")!.Text = L.EmptyHint(OperatingSystem.IsMacOS() ? "Cmd" : "Ctrl");

        // Image effects share one menu so the action row never wraps.
        var imageMenu = this.FindControl<Button>("BtnImageMenu")!;
        imageMenu.Content = L.MenuImage + "  ▾";
        imageMenu.Flyout = BuildMenu(
            (L.ActionAutoTrim, OnAutoTrimClick),
            (L.ActionExactCrop, OnExactCropClick),
            (L.ActionCutout, OnCutoutClick),
            (L.ActionResize, OnResizeClick),
            (null, null),
            (L.ActionBorder, OnBorderClick),
            (L.ActionTornEdge, OnTornEdgeClick),
            (L.ActionBeautify, OnBeautifyClick));
        this.FindControl<Button>("BtnMoreMenu")!.Flyout = BuildMenu(
            (L.ActionSaveAs, OnSaveAsClick),
            (null, null),
            (L.TraySettings, OnSettingsClick));

        SetToolButton("ToolSelect", L.TipSelect);
        SetToolButton("ToolMagicWand", L.TipMagicWand);
        SetToolButton("ToolPan", L.TipPan);
        SetToolButton("ToolArrow", L.ToolArrow);
        SetToolButton("ToolRectangle", L.ToolRectangle);
        SetToolButton("ToolEllipse", L.ToolEllipse);
        SetToolButton("ToolLine", L.ToolLine);
        SetToolButton("ToolFreehand", L.ToolFreehand);
        SetToolButton("ToolHighlight", L.ToolHighlight);
        SetToolButton("ToolBlur", L.ToolBlur);
        SetToolButton("ToolStep", L.ToolStep);
        SetToolButton("ToolText", L.ToolText);
        SetToolButton("ToolCursorStamp", L.ToolCursorStamp);
        SetToolButton("ToolCrop", L.TipCrop);
        SetToolButton("ToolEyedropper", L.ToolEyedropper);

        SetCursorKindButton("CurPointer", L.CursorPointer);
        SetCursorKindButton("CurHand", L.CursorHand);
        SetCursorKindButton("CurMove", L.CursorMove);
        SetCursorKindButton("CurIBeam", L.CursorIBeam);
        SetCursorKindButton("CurCrosshair", L.CursorCrosshair);
        SetCursorKindButton("CurClickRing", L.CursorClickRing);
        SetCursorKindButton("CurLeftClick", L.CursorLeftClick);
        SetCursorKindButton("CurDoubleClick", L.CursorDoubleClick);
        SetCursorKindButton("CurRightClick", L.CursorRightClick);
        SetCursorKindButton("CurWheelScroll", L.CursorWheelScroll);

        _btnEraseTransparent.Content = L.ActionEraseTransparent;
        _btnFillColor.Content = L.ActionFillColor;
        _btnSmartFill.Content = L.ActionSmartFill;
        _btnDeleteCursor.Content = L.ActionDeleteCursor;
        _btnApplyCrop.Content = L.ActionApplyCrop;
        _btnCancelCrop.Content = L.ActionCancelCrop;
        _wandToleranceLabel.Text = L.MagicWandToleranceLabel;
        _wandContiguousCheck.Content = L.MagicWandContiguousLabel;
        _btnZoomFit.Content = L.ActionZoomFit;
        _btnZoomActual.Content = L.ActionZoomActual;

        ApplyToolTips(L);
    }

    private static MenuFlyout BuildMenu(params (string? Label, EventHandler<RoutedEventArgs>? Click)[] items)
    {
        var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
        foreach (var (label, click) in items)
        {
            if (label is null) { flyout.Items.Add(new Separator()); continue; }
            var item = new MenuItem { Header = label };
            item.Click += click;
            flyout.Items.Add(item);
        }
        return flyout;
    }

    private void ApplyToolTips(LocalizedStrings L)
    {
        string mod = OperatingSystem.IsMacOS() ? "Cmd" : "Ctrl";
        void Tip(string name, string text)
        {
            if (this.FindControl<Button>(name) is not { } b) return;
            ToolTip.SetTip(b, text);
            AutomationProperties.SetName(b, text);
        }

        Tip("BtnOpen", $"{L.ActionOpenFile} ({mod}+O)");
        Tip("BtnPaste", $"{L.ActionPaste} ({mod}+V)");
        Tip("BtnUndo", $"{L.ActionUndo} ({mod}+Z)");
        Tip("BtnRedo", $"{L.ActionRedo} ({mod}+Y)");
        Tip("BtnCopy", $"{L.ActionCopy} ({mod}+C)");
        Tip("BtnSave", $"{L.ActionSave} ({mod}+S)");
        Tip("BtnMoreMenu", L.MenuMore);
        Tip("BtnZoomOut", $"{L.ActionZoomOut} ({mod}+-)");
        Tip("BtnZoomIn", $"{L.ActionZoomIn} ({mod}++)");
        Tip("BtnZoomActual", $"{L.ActionZoomActual} ({mod}+0)");
        Tip("BtnZoomFit", L.ActionZoomFit);

        // Stroke and colour buttons carry no text a user can read aloud; name them by Tag.
        foreach (var b in PropsButtons())
        {
            string? tag = b.Tag as string;
            string? tip = tag switch
            {
                "2" => L.TipStrokeThin,
                "3.5" => L.TipStrokeMedium,
                "7" => L.TipStrokeThick,
                ['#', ..] => L.ColorName(tag),
                _ => null,
            };
            if (tip is null) continue;
            ToolTip.SetTip(b, tip);
            AutomationProperties.SetName(b, tip);
        }
    }

    private IEnumerable<Button> PropsButtons() =>
        this.FindControl<StackPanel>("PropsBar")!.Children.OfType<Button>();

    private void UpdateSelectionButtons()
    {
        this.FindControl<StackPanel>("SelectionActions")!.IsVisible = _canvas.HasSelection;
        UpdateCursorActions();
        if (_canvas.SelectionMask is { IsEmpty: false } mask)
            _statusText.Text = LocalizedStrings.Current.StatusMagicWandSelected(mask.SelectedPixelCount);
    }

    private void UpdateCursorActions() =>
        _cursorActions.IsVisible = _canvas.HasCursorAnnotation;

    private void OnDeleteCursorClick(object? sender, RoutedEventArgs e)
    {
        if (_canvas.RemoveCursorAnnotation())
            _statusText.Text = LocalizedStrings.Current.StatusCursorDeleted;
    }

    private void UpdateCropUi()
    {
        bool active = _canvas.IsCropActive;
        _cropActions.IsVisible = active;
        _btnApplyCrop.IsEnabled = _canvas.HasPendingCropChanges;
        SyncToolButtonStates();
        UpdateStatus();
        if (active && string.IsNullOrWhiteSpace(_statusText.Text))
            _statusText.Text = LocalizedStrings.Current.StatusCropHint;
    }

    private void SyncToolButtonStates()
    {
        string activeTag = _canvas.ActiveTool.ToString();
        foreach (var b in _toolButtons)
            b.Classes.Set("active", string.Equals(b.Tag as string, activeTag, StringComparison.Ordinal));
        _magicWandOptions.IsVisible = _canvas.ActiveTool == AnnotationTool.MagicWand;
        _cursorStampOptions.IsVisible = _canvas.ActiveTool == AnnotationTool.CursorStamp;
    }

    private void SetCursorKindButton(string name, string label)
    {
        var btn = this.FindControl<Button>(name);
        if (btn is null) return;
        ToolTip.SetTip(btn, label);
        AutomationProperties.SetName(btn, label);
        _cursorKindButtons.Add(btn);
    }

    private void OnCursorKindClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;
        if (!Enum.TryParse<CursorKind>(tag, out var kind)) return;
        _canvas.ActiveCursorKind = kind;
        foreach (var b in _cursorKindButtons)
            b.Classes.Set("active", ReferenceEquals(b, btn));
    }

    private void OnMagicWandOptionChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (_wandToleranceValue is null || _wandContiguousCheck is null || _canvas is null) return;
        int tol = (int)Math.Round(e.NewValue);
        _wandToleranceValue.Text = tol.ToString();
        _canvas.SetMagicWandOptions(tol, _wandContiguousCheck.IsChecked == true);
    }

    private void OnMagicWandContiguousChanged(object? sender, RoutedEventArgs e)
    {
        if (_wandToleranceSlider is null || _wandContiguousCheck is null || _canvas is null) return;
        int tol = (int)Math.Round(_wandToleranceSlider.Value);
        _canvas.SetMagicWandOptions(tol, _wandContiguousCheck.IsChecked == true);
    }

    private void SetToolButton(string name, string label)
    {
        var btn = this.FindControl<Button>(name);
        if (btn is null) return;
        ToolTip.SetTip(btn, label);
        AutomationProperties.SetName(btn, label);
        _toolButtons.Add(btn);
    }

    public async Task<bool> LoadBitmapAsync(
        SKBitmap bitmap,
        bool markDirty = true,
        bool fromHistory = false,
        string? statusMessage = null,
        IEnumerable<AnnotationItem>? initialAnnotations = null,
        string? filePath = null)
    {
        EditorDocument? pending = new EditorDocument(bitmap);
        try
        {
            if (!await ConfirmDocumentChangeAsync()) return false;

            if (initialAnnotations is not null)
            {
                foreach (var annotation in initialAnnotations)
                    pending.AddAnnotation(annotation);
            }
            if (!fromHistory) AddToHistory(bitmap, filePath);
            if (markDirty) pending.MarkDirty();
            SetEmptyState(false);
            var document = pending;
            pending = null;
            _canvas.SetDocument(document);
            SetImageFilePath(filePath);
            // Opened files stay unset so the first save asks before touching the original.
            _saveTargetPath = null;
            if (!fromHistory)
            {
                _fitToWindow = true;
                _btnZoomFit.Classes.Set("active", true);
                _btnZoomActual.Classes.Set("active", false);
                ApplyFitZoom();
            }
            UpdateStatus();
            if (statusMessage is not null)
            {
                _statusText.Text = statusMessage;
                ToolTip.SetTip(_statusText, statusMessage);
            }
            return true;
        }
        finally
        {
            pending?.Dispose();
        }
    }

    private void SetEmptyState(bool empty)
    {
        this.FindControl<StackPanel>("EmptyState")!.IsVisible = empty;
        _canvasFrame.IsVisible = !empty;
        UpdateStatus();
    }

    public Task LoadFromFileAsync(string filePath) => LoadFilesAsync([filePath]);

    private async Task LoadFilesAsync(IEnumerable<string> paths)
    {
        foreach (string path in paths)
        {
            if (!File.Exists(path)) continue;
            var decoded = SKBitmap.Decode(path);
            if (decoded is null) continue;

            string fullPath = Path.GetFullPath(path);
            if (await LoadBitmapAsync(decoded, markDirty: false, filePath: fullPath))
            {
                _statusText.Text = Path.GetFileName(fullPath);
                ToolTip.SetTip(_statusText, fullPath);
            }
            return;
        }
    }

    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (e.Data.GetFiles() is { } files)
            await LoadFilesAsync(files.Select(file => file.Path.LocalPath));
    }

    private void AddToHistory(SKBitmap bitmap, string? filePath)
    {
        using var img = SKImage.FromBitmap(bitmap);
        using var data = img.Encode(SKEncodedImageFormat.Png, 90);
        if (data is null) return;

        string label = $"{DateTime.Now:HH:mm:ss} ({bitmap.Width}×{bitmap.Height})";
        _history.Insert(0, (data.ToArray(), label, filePath));
        if (_history.Count > 8)
            _history.RemoveAt(_history.Count - 1);

        RebuildHistoryBar();
    }

    private void RebuildHistoryBar()
    {
        _historyPanel.Children.Clear();
        _historyBar.IsVisible = _history.Count > 1;
        if (!_historyBar.IsVisible) return;

        foreach (var entry in _history)
        {
            var btn = new Button
            {
                Content = entry.Label,
                FontSize = 11,
                Padding = new Avalonia.Thickness(8, 3)
            };
            btn.Classes.Add("toolBtn");
            var bytes = entry.PngBytes;
            btn.Click += async (_, _) =>
            {
                var decoded = SKBitmap.Decode(bytes);
                if (decoded is not null)
                    await LoadBitmapAsync(decoded, markDirty: false, fromHistory: true, filePath: entry.FilePath);
            };
            _historyPanel.Children.Add(btn);
        }
    }

    private void LoadPlaceholderIfEmpty()
    {
        if (_canvas.Document is not null) return;
        var blank = new SKBitmap(800, 480, SKColorType.Bgra8888, SKAlphaType.Premul);
        using (var c = new SKCanvas(blank))
        {
            c.Clear(new SKColor(15, 23, 42));
        }
        _canvas.SetDocument(new EditorDocument(blank));
        SetEmptyState(true);
    }

    private void UpdateStatus()
    {
        var doc = _canvas.Document;
        if (doc is null || this.FindControl<StackPanel>("EmptyState")!.IsVisible)
        {
            _dimensionsText.Text = string.Empty;
            return;
        }
        if (_canvas.IsCropActive && _canvas.CropRect is { } cropRect)
        {
            int cw = Math.Max(1, (int)Math.Round(cropRect.Width));
            int ch = Math.Max(1, (int)Math.Round(cropRect.Height));
            _dimensionsText.Text = $"{cw} × {ch} px ({doc.Width} × {doc.Height})";
            return;
        }
        _dimensionsText.Text = $"{doc.Width} × {doc.Height} px";
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Space)
        {
            _isSpaceDown = true;
            UpdateCanvasCursor();
            return;
        }
        if (e.Key == Key.Enter && _canvas.IsCropActive)
        {
            OnApplyCropClick(null, new RoutedEventArgs());
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && _canvas.IsCropActive)
        {
            _canvas.CancelCrop();
            e.Handled = true;
            return;
        }
        if ((e.Key == Key.Delete || e.Key == Key.Back) && _canvas.HasSelectedCursor)
        {
            OnDeleteCursorClick(null, new RoutedEventArgs());
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Delete && _canvas.HasSelection)
        {
            _canvas.EraseSelectionToTransparent();
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && (_canvas.HasSelection || _canvas.HasSelectedCursor))
        {
            _canvas.ClearSelection();
            e.Handled = true;
            return;
        }

        bool ctrlOrCmd = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (!ctrlOrCmd) return;

        if (e.Key == Key.Z)
        {
            OnUndoClick(null, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (e.Key == Key.Y)
        {
            OnRedoClick(null, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (e.Key == Key.C)
        {
            OnCopyClick(null, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (e.Key == Key.S)
        {
            OnSaveClick(null, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (e.Key == Key.O)
        {
            OnOpenClick(null, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (e.Key == Key.V)
        {
            OnPasteClick(null, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (e.Key == Key.D0 || e.Key == Key.NumPad0)
        {
            OnZoomActualClick(null, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (e.Key == Key.OemPlus || e.Key == Key.Add)
        {
            OnZoomInClick(null, new RoutedEventArgs());
            e.Handled = true;
        }
        else if (e.Key == Key.OemMinus || e.Key == Key.Subtract)
        {
            OnZoomOutClick(null, new RoutedEventArgs());
            e.Handled = true;
        }
    }

    private void OnCanvasPointerWheelChanged(object? sender, PointerWheelEventArgs e)
    {
        bool ctrlOrCmd = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (!ctrlOrCmd || Math.Abs(e.Delta.Y) < 0.001) return;

        e.Handled = true;
        _fitToWindow = false;
        _btnZoomFit.Classes.Set("active", false);
        _btnZoomActual.Classes.Set("active", false);
        double factor = e.Delta.Y > 0 ? 1.15 : (1.0 / 1.15);
        _canvas.SetZoomFactor(_canvas.ZoomFactor * factor);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        base.OnKeyUp(e);
        if (e.Key == Key.Space)
        {
            _isSpaceDown = false;
            UpdateCanvasCursor();
        }
    }

    private void UpdateCanvasCursor()
    {
        if (_isPanning || _isSpaceDown || _canvas.ActiveTool == AnnotationTool.Pan)
            _canvasScroll.Cursor = new Cursor(StandardCursorType.Hand);
        else
            _canvasScroll.Cursor = Cursor.Default;
    }

    private void OnCanvasScrollPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var point = e.GetCurrentPoint(_canvasScroll);
        bool isLeft = point.Properties.IsLeftButtonPressed;
        bool isMiddle = point.Properties.IsMiddleButtonPressed;
        bool shouldPan = isMiddle || (isLeft && (_isSpaceDown || _canvas.ActiveTool == AnnotationTool.Pan));
        if (!shouldPan) return;

        _isPanning = true;
        _panStartPointer = point.Position;
        _panStartOffset = _canvasScroll.Offset;
        e.Pointer.Capture(_canvasScroll);
        UpdateCanvasCursor();
        e.Handled = true;
    }

    private void OnCanvasScrollPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isPanning) return;
        var current = e.GetPosition(_canvasScroll);
        var delta = current - _panStartPointer;
        _canvasScroll.Offset = new Vector(
            Math.Max(0, _panStartOffset.X - delta.X),
            Math.Max(0, _panStartOffset.Y - delta.Y));
        e.Handled = true;
    }

    private void OnCanvasScrollPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isPanning) return;
        _isPanning = false;
        e.Pointer.Capture(null);
        UpdateCanvasCursor();
        e.Handled = true;
    }

    private async void OnNewCaptureClick(object? sender, RoutedEventArgs e)
    {
        if (_onNewCapture is null) return;
        Hide();
        try
        {
            await _onNewCapture();
        }
        finally
        {
            if (!_isClosed && !IsVisible)
            {
                Show();
                Activate();
            }
        }
    }

    private async void OnOpenClick(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("Images") { Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp", "*.gif" } }
            }
        });
        if (files.Count > 0)
            await LoadFromFileAsync(files[0].Path.LocalPath);
    }

    private async void OnPasteClick(object? sender, RoutedEventArgs e)
    {
        if (_clipboard is null) return;
        var bmp = await _clipboard.GetImageAsync();
        if (bmp is not null)
            await LoadBitmapAsync(bmp);
    }

    private void OnUndoClick(object? sender, RoutedEventArgs e)
    {
        if (_canvas.Document?.Undo() == true)
            _canvas.RefreshCanvas();
    }

    private void OnRedoClick(object? sender, RoutedEventArgs e)
    {
        if (_canvas.Document?.Redo() == true)
            _canvas.RefreshCanvas();
    }

    private async void OnCopyClick(object? sender, RoutedEventArgs e)
    {
        if (_canvas.Document is null || _clipboard is null) return;
        using var flat = _canvas.Document.RenderFlattened();
        if (await _clipboard.CopyImageAsync(flat))
            _statusText.Text = LocalizedStrings.Current.StatusCopied;
    }

    private void SetImageFilePath(string? path)
    {
        CloseFileCopyFeedback();
        _imageFilePath = path;
        bool canCopy = _clipboard is not null && File.Exists(path);
        string? hint = canCopy ? null : LocalizedStrings.Current.HintSaveToCopyFile;
        foreach (string buttonName in new[] { "BtnCopyFileName", "BtnCopyFilePath" })
        {
            var button = this.FindControl<Button>(buttonName)!;
            button.IsEnabled = canCopy;
            ToolTip.SetTip(button, hint);
            AutomationProperties.SetHelpText(button, hint ?? string.Empty);
        }
    }

    private async void OnCopyFileNameClick(object? sender, RoutedEventArgs e) =>
        await CopyFileReferenceAsync((Button)sender!, fileNameOnly: true);

    private async void OnCopyFilePathClick(object? sender, RoutedEventArgs e) =>
        await CopyFileReferenceAsync((Button)sender!, fileNameOnly: false);

    private async Task CopyFileReferenceAsync(Button button, bool fileNameOnly)
    {
        if (_clipboard is null || _imageFilePath is not { } path) return;
        var L = LocalizedStrings.Current;
        if (!File.Exists(path))
        {
            SetImageFilePath(null);
            ShowFileCopyFeedback(button, L.StatusImageFileMissing);
            return;
        }

        string text = fileNameOnly ? Path.GetFileName(path) : path;
        bool copied;
        try
        {
            copied = await _clipboard.CopyTextAsync(text);
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception)
        {
            copied = false;
        }

        if (_isClosed || _imageFilePath != path) return;
        ShowFileCopyFeedback(button, copied ? L.StatusCopied : L.StatusCopyFailed, copied ? text : null);
    }

    private void ShowFileCopyFeedback(Button button, string status, string? copiedValue = null)
    {
        CloseFileCopyFeedback();
        _fileCopyFeedbackText.Text = copiedValue is null ? status : $"{status}\n{copiedValue}";
        _statusText.Text = copiedValue is null ? status : $"{status} {copiedValue}";
        _fileCopyFeedback.PlacementTarget = button;
        _fileCopyFeedback.IsOpen = true;
        _fileCopyFeedbackTimer = DispatcherTimer.RunOnce(CloseFileCopyFeedback, TimeSpan.FromSeconds(4));
    }

    private void CloseFileCopyFeedback()
    {
        _fileCopyFeedbackTimer?.Dispose();
        _fileCopyFeedbackTimer = null;
        _fileCopyFeedback.IsOpen = false;
        _fileCopyFeedbackText.Text = null;
    }

    private async void OnSaveClick(object? sender, RoutedEventArgs e) => await SaveAsync();

    private async void OnSaveAsClick(object? sender, RoutedEventArgs e) => await SaveWithPickerAsync();

    private async Task<bool> SaveAsync()
    {
        if (_canvas.Document is not { } document) return false;
        if (_saveTargetPath is not { } path || !File.Exists(path)) return await SaveWithPickerAsync();
        if (document.IsDirty) return TrySave(document, path);

        _statusText.Text = $"{LocalizedStrings.Current.StatusSaved} {path}";
        return true;
    }

    private async Task<bool> SaveWithPickerAsync()
    {
        if (_canvas.Document is not { } document) return false;

        string defaultExt = _settings.DefaultFormat switch
        {
            ExportImageFormat.Jpeg => "jpg",
            ExportImageFormat.WebP => "webp",
            _ => "png"
        };

        IStorageFolder? startLocation = null;
        if (!string.IsNullOrWhiteSpace(_settings.DefaultSaveDirectory))
        {
            try
            {
                Directory.CreateDirectory(_settings.DefaultSaveDirectory);
                startLocation = await StorageProvider.TryGetFolderFromPathAsync(_settings.DefaultSaveDirectory);
            }
            catch
            {
                // Fallback to OS default folder if configured directory cannot be resolved
            }
        }

        var pngType = new FilePickerFileType("PNG") { Patterns = new[] { "*.png" } };
        var jpegType = new FilePickerFileType("JPEG") { Patterns = new[] { "*.jpg", "*.jpeg" } };
        var webpType = new FilePickerFileType("WebP") { Patterns = new[] { "*.webp" } };
        var choices = _settings.DefaultFormat switch
        {
            ExportImageFormat.Jpeg => new[] { jpegType, pngType, webpType },
            ExportImageFormat.WebP => new[] { webpType, pngType, jpegType },
            _ => new[] { pngType, jpegType, webpType }
        };

        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            SuggestedStartLocation = startLocation,
            SuggestedFileName = $"ShotDesk_{DateTime.Now:yyyyMMdd_HHmmss}.{defaultExt}",
            DefaultExtension = defaultExt,
            ShowOverwritePrompt = true,
            FileTypeChoices = choices
        });

        if (file is null || !ReferenceEquals(_canvas.Document, document)) return false;
        return TrySave(document, file.Path.LocalPath);
    }

    private bool TrySave(EditorDocument document, string path)
    {
        var format = path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)
            ? SKEncodedImageFormat.Jpeg
            : path.EndsWith(".webp", StringComparison.OrdinalIgnoreCase)
                ? SKEncodedImageFormat.Webp
                : SKEncodedImageFormat.Png;

        try
        {
            string savedPath = document.SaveToFile(path, format, _settings.JpegQuality);
            SetImageFilePath(savedPath);
            _saveTargetPath = savedPath;
            _statusText.Text = $"{LocalizedStrings.Current.StatusSaved} {savedPath}";
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            _statusText.Text = $"{LocalizedStrings.Current.StatusSaveFailed} {path}";
            return false;
        }
    }

    private void OnToolClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string tag) return;
        if (!Enum.TryParse<AnnotationTool>(tag, out var tool)) return;

        _canvas.ActiveTool = tool;
        SyncToolButtonStates();
        if (tool == AnnotationTool.Crop && _canvas.IsCropActive)
            _statusText.Text = LocalizedStrings.Current.StatusCropHint;
        UpdateCanvasCursor();
    }

    private void OnApplyCropClick(object? sender, RoutedEventArgs e)
    {
        if (_canvas.ApplyCrop())
            _statusText.Text = LocalizedStrings.Current.StatusCropped;
    }

    private void OnCancelCropClick(object? sender, RoutedEventArgs e) =>
        _canvas.CancelCrop();

    private void OnColorClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string hex) return;
        if (!SKColor.TryParse(hex, out var color)) return;
        _canvas.ActiveColor = color;
        foreach (var b in PropsButtons().Where(b => b.Classes.Contains("swatch")))
            b.Classes.Set("active", ReferenceEquals(b, btn));
    }

    private void OnEraseTransparentClick(object? sender, RoutedEventArgs e) =>
        _canvas.EraseSelectionToTransparent();

    private void OnFillColorClick(object? sender, RoutedEventArgs e) =>
        _canvas.FillSelectionWithColor();

    private void OnSmartFillClick(object? sender, RoutedEventArgs e) =>
        _canvas.SmartFillSelection();

    private void OnAutoTrimClick(object? sender, RoutedEventArgs e)
    {
        if (_canvas.Document is null) return;
        if (_canvas.Document.AutoTrim())
        {
            _canvas.ClearSelection();
            _canvas.RefreshCanvas();
            _statusText.Text = LocalizedStrings.Current.StatusTrimmed;
        }
        else
        {
            _statusText.Text = LocalizedStrings.Current.StatusNoTrim;
        }
    }

    private void OnBeautifyClick(object? sender, RoutedEventArgs e)
    {
        if (_canvas.Document is null) return;
        _canvas.Document.ApplyBeautify();
        _canvas.RefreshCanvas();
        _statusText.Text = LocalizedStrings.Current.StatusBeautified;
    }

    private async void OnBorderClick(object? sender, RoutedEventArgs e)
    {
        if (_canvas.Document is null) return;
        var dlg = new BorderPromptWindow(_canvas.ActiveColor);
        var result = await dlg.ShowDialog<(int Thickness, SKColor Color)?>(this);
        if (result is { } border && _canvas.Document.AddBorder(border.Thickness, border.Color))
            _canvas.RefreshCanvas();
    }

    private async void OnTornEdgeClick(object? sender, RoutedEventArgs e)
    {
        if (_canvas.Document is null) return;
        var dlg = new TornEdgeWindow();
        var result = await dlg.ShowDialog<(TornEdgeSides Sides, int Depth)?>(this);
        if (result is { } torn && _canvas.Document.ApplyTornEdge(torn.Sides, torn.Depth))
            _canvas.RefreshCanvas();
    }

    private async void OnCutoutClick(object? sender, RoutedEventArgs e)
    {
        if (_canvas.Document is null) return;
        var dlg = new CutoutWindow(_canvas.Document.Width, _canvas.Document.Height, _canvas.SelectionRect);
        var result = await dlg.ShowDialog<(CutoutDirection Dir, int Start, int End, CutoutSeamStyle Style)?>(this);
        if (result is { } cut && _canvas.Document.CutoutStrip(cut.Dir, cut.Start, cut.End, cut.Style))
        {
            _canvas.ClearSelection();
            _canvas.RefreshCanvas();
        }
    }

    private async void OnResizeClick(object? sender, RoutedEventArgs e)
    {
        if (_canvas.Document is null) return;
        var dlg = new ResizePromptWindow(_canvas.Document.Width, _canvas.Document.Height);
        var result = await dlg.ShowDialog<(int Width, int Height)?>(this);
        if (result is { } size && _canvas.Document.Resize(size.Width, size.Height))
            _canvas.RefreshCanvas();
    }

    private async void OnExactCropClick(object? sender, RoutedEventArgs e)
    {
        if (_canvas.Document is null) return;
        var dlg = new AnchorCropWindow(_canvas.Document.Width, _canvas.Document.Height);
        var result = await dlg.ShowDialog<(int Width, int Height, CropAnchor Anchor)?>(this);
        if (result is { } spec && _canvas.Document.CropByAnchor(spec.Width, spec.Height, spec.Anchor))
        {
            _canvas.ClearSelection();
            _canvas.RefreshCanvas();
            _statusText.Text = LocalizedStrings.Current.StatusCropped;
        }
    }

    private void OnStrokeWidthClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button btn || btn.Tag is not string s ||
            !float.TryParse(s, System.Globalization.CultureInfo.InvariantCulture, out float width)) return;
        _canvas.ActiveStrokeWidth = width;
        foreach (var b in PropsButtons().Where(b => b.Classes.Contains("stroke")))
            b.Classes.Set("active", ReferenceEquals(b, btn));
    }

    private void OnSettingsClick(object? sender, RoutedEventArgs e) =>
        _onOpenSettings?.Invoke();

    private void OnZoomInClick(object? sender, RoutedEventArgs e)
    {
        _fitToWindow = false;
        _btnZoomFit.Classes.Set("active", false);
        _btnZoomActual.Classes.Set("active", false);
        _canvas.SetZoomFactor(_canvas.ZoomFactor * 1.25);
    }

    private void OnZoomOutClick(object? sender, RoutedEventArgs e)
    {
        _fitToWindow = false;
        _btnZoomFit.Classes.Set("active", false);
        _btnZoomActual.Classes.Set("active", false);
        _canvas.SetZoomFactor(_canvas.ZoomFactor / 1.25);
    }

    private void OnZoomActualClick(object? sender, RoutedEventArgs e)
    {
        _fitToWindow = false;
        _btnZoomFit.Classes.Set("active", false);
        _btnZoomActual.Classes.Set("active", true);
        _canvas.SetZoomFactor(1.0);
    }

    private void OnZoomFitClick(object? sender, RoutedEventArgs e)
    {
        _fitToWindow = true;
        _btnZoomFit.Classes.Set("active", true);
        _btnZoomActual.Classes.Set("active", false);
        ApplyFitZoom();
    }

    private void ApplyFitZoom()
    {
        var doc = _canvas.Document;
        if (doc is null || doc.Width <= 0 || doc.Height <= 0) return;

        double availW = Math.Max(100, _canvasScroll.Bounds.Width - (2 * CanvasMargin + 8));
        double availH = Math.Max(100, _canvasScroll.Bounds.Height - (2 * CanvasMargin + 8));
        double scale = Math.Min(1.0, Math.Min(availW / doc.Width, availH / doc.Height));
        _canvas.SetZoomFactor(scale);
    }

    private void UpdateCanvasLayout()
    {
        if (_fitToWindow) ApplyFitZoom();
        UpdateCanvasMargin();
    }

    private void UpdateCanvasMargin()
    {
        if (_canvas.Document is not { } doc) return;

        double zoom = _canvas.ZoomFactor;
        var viewport = _canvasScroll.Bounds.Size;
        var border = _canvasFrame.BorderThickness;
        double frameWidth = doc.Width * zoom + border.Left + border.Right;
        double frameHeight = doc.Height * zoom + border.Top + border.Bottom;
        double horizontal = frameWidth + 2 * CanvasMargin > viewport.Width ? PanMargin : CanvasMargin;
        double vertical = frameHeight + 2 * CanvasMargin > viewport.Height ? PanMargin : CanvasMargin;

        // The frame margin contributes to the scroll extent, so the gap is reachable at either end.
        _canvasFrame.Margin = new Thickness(horizontal, vertical);
    }

    private async void OnOcrClick(object? sender, RoutedEventArgs e)
    {
        if (_canvas.Document is null || _ocrService is null) return;
        using var flat = _canvas.Document.RenderFlattened();
        string text = await _ocrService.RecognizeTextAsync(flat);
        if (!string.IsNullOrWhiteSpace(text) && _clipboard is not null)
            await _clipboard.CopyTextAsync(text);

        var dlg = new OcrResultWindow(text, _clipboard);
        await dlg.ShowDialog(this);
    }

    public void ForceClose()
    {
        _allowCloseImmediately = true;
        Close();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        if (_allowCloseImmediately || _canvas.Document is not { IsDirty: true })
        {
            base.OnClosing(e);
            return;
        }

        e.Cancel = true;
        if (!_isPromptingSave) _ = TryCloseAsync();
    }

    public async Task<bool> TryCloseAsync()
    {
        if (_isClosed) return true;
        if (!await ConfirmDocumentChangeAsync()) return false;
        _allowCloseImmediately = true;
        try
        {
            Close();
            return _isClosed;
        }
        finally
        {
            _allowCloseImmediately = false;
        }
    }

    private async Task<bool> ConfirmDocumentChangeAsync()
    {
        if (_isClosed || _isPromptingSave) return false;
        if (_canvas.Document is not { IsDirty: true }) return true;

        _isPromptingSave = true;
        try
        {
            if (!IsVisible)
            {
                Show();
                Activate();
            }
            var dlg = new ConfirmSaveWindow();
            var choice = await dlg.ShowDialog<SavePromptChoice>(this);
            return !_isClosed && (choice == SavePromptChoice.DontSave ||
                (choice == SavePromptChoice.Save && await SaveAsync()));
        }
        finally
        {
            _isPromptingSave = false;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _isClosed = true;
        CloseFileCopyFeedback();
        base.OnClosed(e);
        _history.Clear();
        _historyPanel.Children.Clear();
        _canvas.SetDocument(null);
    }
}
