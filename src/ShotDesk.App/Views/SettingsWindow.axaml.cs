using System.Diagnostics;
using System.Reflection;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using ShotDesk.Core.Localization;
using ShotDesk.Core.Settings;
using ShotDesk.Core.Updates;

namespace ShotDesk.App.Views;

public partial class SettingsWindow : Window
{
    private const string GithubRepoUrl = "https://github.com/chojema/Chojema-ShotDesk";
    private const string AppParkUrl = "https://cantips.com/apppark";

    private readonly AppSettings _settings;
    private readonly ComboBox _langCombo;
    private readonly TextBox _folderBox;
    private readonly ComboBox _formatCombo;
    private readonly CheckBox _copyCheck;
    private readonly CheckBox _openEditorCheck;
    private readonly CheckBox _startupCheck;
    private readonly CheckBox _roundedCheck;
    private readonly CheckBox _shadowCheck;
    private readonly CheckBox _includeCursorCheck;
    private readonly ComboBox _delayCombo;
    private readonly CheckBox _widgetCheck;
    private readonly ComboBox _widgetShapeCombo;
    private readonly CheckBox _widgetTopmostCheck;
    private readonly CheckBox _fullscreenHideCheck;
    private readonly TextBox _hkRegionBox;
    private readonly TextBox _hkFullBox;
    private readonly TextBox _hkWindowBox;
    private readonly TextBox _hkOcrBox;
    private readonly Button[] _navButtons;
    private readonly StackPanel[] _panels;
    private readonly TextBlock _updateStatusText;
    private readonly Button _checkUpdateBtn;
    private readonly Button _installUpdateBtn;
    private readonly CancellationTokenSource _updateCancellation = new();
    private readonly Version _currentVersion = Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 1, 1);
    private UpdateRelease? _availableUpdate;

    public bool WasSaved { get; private set; }

    public SettingsWindow() : this(new AppSettings(), 0)
    {
    }

    public SettingsWindow(AppSettings settings, int initialTab = 0)
    {
        _settings = settings;
        InitializeComponent();

        bool ko = LocalizedStrings.Current.IsKorean;
        var L = LocalizedStrings.Current;
        Title = L.TraySettings;

        _navButtons = new[]
        {
            this.FindControl<Button>("NavGeneral")!,
            this.FindControl<Button>("NavCapture")!,
            this.FindControl<Button>("NavHotkeys")!,
            this.FindControl<Button>("NavAbout")!
        };
        _panels = new[]
        {
            this.FindControl<StackPanel>("PanelGeneral")!,
            this.FindControl<StackPanel>("PanelCapture")!,
            this.FindControl<StackPanel>("PanelHotkeys")!,
            this.FindControl<StackPanel>("PanelAbout")!
        };

        _navButtons[0].Content = L.SettingsTabGeneral;
        _navButtons[1].Content = L.SettingsTabCapture;
        _navButtons[2].Content = L.SettingsTabHotkeys;
        _navButtons[3].Content = L.SettingsTabAbout;

        this.FindControl<TextBlock>("GeneralTitle")!.Text = L.SettingsTabGeneral;
        this.FindControl<TextBlock>("CaptureTitle")!.Text = L.SettingsTabCapture;
        this.FindControl<TextBlock>("HotkeysTitle")!.Text = L.SettingsTabHotkeys;
        this.FindControl<TextBlock>("AboutTitle")!.Text = L.SettingsTabAbout;

        this.FindControl<TextBlock>("LangLabel")!.Text = ko ? "표시 언어 (재시작 후 전체 적용)" : "Display Language (full apply on restart)";
        this.FindControl<TextBlock>("FolderLabel")!.Text = ko ? "기본 저장 폴더" : "Default Save Folder";
        this.FindControl<TextBlock>("FormatLabel")!.Text = ko ? "기본 이미지 형식" : "Default Image Format";

        _langCombo = this.FindControl<ComboBox>("LangCombo")!;
        _folderBox = this.FindControl<TextBox>("FolderBox")!;
        _formatCombo = this.FindControl<ComboBox>("FormatCombo")!;
        _copyCheck = this.FindControl<CheckBox>("CopyCheck")!;
        _openEditorCheck = this.FindControl<CheckBox>("OpenEditorCheck")!;
        _startupCheck = this.FindControl<CheckBox>("StartupCheck")!;
        _roundedCheck = this.FindControl<CheckBox>("RoundedCornersCheck")!;
        _shadowCheck = this.FindControl<CheckBox>("ShadowCheck")!;
        _includeCursorCheck = this.FindControl<CheckBox>("IncludeCursorCheck")!;
        _delayCombo = this.FindControl<ComboBox>("DelayCombo")!;
        this.FindControl<TextBlock>("DelayLabel")!.Text = L.TrayCaptureDelay;
        if (_delayCombo.Items[0] is ComboBoxItem d0) d0.Content = L.DelayNone;
        if (_delayCombo.Items[1] is ComboBoxItem d1) d1.Content = L.DelaySeconds(3);
        if (_delayCombo.Items[2] is ComboBoxItem d2) d2.Content = L.DelaySeconds(5);
        if (_delayCombo.Items[3] is ComboBoxItem d3) d3.Content = L.DelaySeconds(10);
        _widgetCheck = this.FindControl<CheckBox>("FloatingWidgetCheck")!;
        _widgetShapeCombo = this.FindControl<ComboBox>("WidgetShapeCombo")!;
        this.FindControl<TextBlock>("WidgetShapeLabel")!.Text = L.WidgetShapeLabel;
        if (_widgetShapeCombo.Items[0] is ComboBoxItem ws0) ws0.Content = L.WidgetShapeHorizontal;
        if (_widgetShapeCombo.Items[1] is ComboBoxItem ws1) ws1.Content = L.WidgetShapeVertical;
        if (_widgetShapeCombo.Items[2] is ComboBoxItem ws2) ws2.Content = L.WidgetShapeSquare;
        _widgetTopmostCheck = this.FindControl<CheckBox>("WidgetTopmostCheck")!;
        _fullscreenHideCheck = this.FindControl<CheckBox>("FullscreenHideCheck")!;
        _hkRegionBox = this.FindControl<TextBox>("HkRegionBox")!;
        _hkFullBox = this.FindControl<TextBox>("HkFullBox")!;
        _hkWindowBox = this.FindControl<TextBox>("HkWindowBox")!;
        _hkOcrBox = this.FindControl<TextBox>("HkOcrBox")!;

        this.FindControl<TextBlock>("HkRegionLabel")!.Text = L.TrayCaptureRegion;
        this.FindControl<TextBlock>("HkFullLabel")!.Text = L.TrayCaptureFullScreen;
        this.FindControl<TextBlock>("HkWindowLabel")!.Text = L.TrayCaptureActiveWindow;
        this.FindControl<TextBlock>("HkOcrLabel")!.Text = L.TrayCaptureOcr;

        _copyCheck.Content = ko ? "캡처 후 클립보드에 자동 복사" : "Copy to clipboard after capture";
        _openEditorCheck.Content = ko ? "캡처 후 편집기 자동 열기" : "Open editor after capture";
        _startupCheck.Content = ko ? "시스템 로그인 시 자동 시작" : "Launch automatically at login";
        _roundedCheck.Content = ko ? "활성 창 둥근 모서리 투명 처리" : "Mask rounded active window corners";
        _shadowCheck.Content = ko ? "활성 창 그림자 포함" : "Include window shadow";
        _includeCursorCheck.Content = L.SettingIncludeCursor;
        _widgetCheck.Content = ko ? "플로팅 캡처 위젯 표시" : "Show floating capture widget";
        _widgetTopmostCheck.Content = ko ? "플로팅 위젯을 항상 위에 표시" : "Keep floating widget always on top";
        _fullscreenHideCheck.Content = ko ? "전체 화면 앱 실행 시 위젯 자동 숨김" : "Auto-hide widget in fullscreen apps";

        // Show only the options that apply to this platform.
        _shadowCheck.IsVisible = OperatingSystem.IsMacOS();
        if (!OperatingSystem.IsWindows() && _widgetCheck.Parent?.Parent is Control widgetCard)
            widgetCard.IsVisible = false;

        foreach (var box in new[] { _hkRegionBox, _hkFullBox, _hkWindowBox, _hkOcrBox })
        {
            box.IsReadOnly = true;
            box.Watermark = ko ? "바꾸려면 단축키를 누르세요" : "Press a shortcut to change";
            box.AddHandler(KeyDownEvent, OnHotkeyKey, RoutingStrategies.Tunnel);
            box.AddHandler(KeyUpEvent, OnHotkeyKey, RoutingStrategies.Tunnel);
        }

        this.FindControl<TextBlock>("VersionText")!.Text = $"v{_currentVersion.ToString(3)}";

        _updateStatusText = this.FindControl<TextBlock>("UpdateStatusText")!;
        _checkUpdateBtn = this.FindControl<Button>("CheckUpdateBtn")!;
        _installUpdateBtn = this.FindControl<Button>("InstallUpdateBtn")!;
        _updateStatusText.Text = L.UpdateIdle;
        _checkUpdateBtn.Content = L.ActionCheckUpdate;

        this.FindControl<Button>("GithubLinkBtn")!.Content = $"GitHub  —  {GithubRepoUrl}";
        this.FindControl<Button>("AppParkLinkBtn")!.Content = $"Chojema App Park  —  {AppParkUrl}";

        this.FindControl<Button>("BrowseFolderBtn")!.Content = L.ActionBrowse;
        this.FindControl<Button>("SaveBtn")!.Content = L.ActionSave;
        this.FindControl<Button>("CancelBtn")!.Content = L.TextPromptCancel;

        _langCombo.SelectedIndex = string.Equals(_settings.Language, "en", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        _folderBox.Text = _settings.DefaultSaveDirectory;
        _formatCombo.SelectedIndex = _settings.DefaultFormat switch
        {
            ExportImageFormat.Jpeg => 1,
            ExportImageFormat.WebP => 2,
            _ => 0
        };
        _copyCheck.IsChecked = _settings.CopyToClipboardAfterCapture;
        _openEditorCheck.IsChecked = _settings.OpenEditorAfterCapture;
        _startupCheck.IsChecked = _settings.LaunchAtStartup;
        _roundedCheck.IsChecked = _settings.CaptureWindowRoundedCorners;
        _shadowCheck.IsChecked = _settings.CaptureWindowIncludeShadow;
        _includeCursorCheck.IsChecked = _settings.IncludeCursorInCapture;
        _delayCombo.SelectedIndex = _settings.CaptureDelaySeconds switch
        {
            3 => 1,
            5 => 2,
            10 => 3,
            _ => 0
        };
        _widgetCheck.IsChecked = _settings.EnableFloatingWidget;
        _widgetShapeCombo.SelectedIndex = _settings.WidgetShape switch
        {
            FloatingWidgetShape.Vertical => 1,
            FloatingWidgetShape.Square => 2,
            _ => 0
        };
        _widgetTopmostCheck.IsChecked = _settings.FloatingWidgetTopmost;
        _fullscreenHideCheck.IsChecked = _settings.AutoHideFloatingWidgetInFullscreen;
        _hkRegionBox.Text = _settings.RegionHotkey;
        _hkFullBox.Text = _settings.FullScreenHotkey;
        _hkWindowBox.Text = _settings.ActiveWindowHotkey;
        _hkOcrBox.Text = _settings.OcrHotkey;

        SelectTab(Math.Clamp(initialTab, 0, _panels.Length - 1));
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }

    private void OnNavClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is string s && int.TryParse(s, out int idx))
            SelectTab(idx);
    }

    private void SelectTab(int index)
    {
        for (int i = 0; i < _panels.Length; i++)
        {
            _panels[i].IsVisible = i == index;
            _navButtons[i].Classes.Set("active", i == index);
        }
    }

    private async void OnBrowseFolderClick(object? sender, RoutedEventArgs e)
    {
        IStorageFolder? startLocation = null;
        if (!string.IsNullOrWhiteSpace(_folderBox.Text) && Directory.Exists(_folderBox.Text))
            startLocation = await StorageProvider.TryGetFolderFromPathAsync(_folderBox.Text);

        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = LocalizedStrings.Current.IsKorean ? "기본 저장 폴더 선택" : "Select Default Save Folder",
            AllowMultiple = false,
            SuggestedStartLocation = startLocation
        });

        if (folders.Count > 0)
            _folderBox.Text = folders[0].Path.LocalPath;
    }

    private void OnOpenGithubClick(object? sender, RoutedEventArgs e) => OpenUrl(GithubRepoUrl);
    private void OnOpenAppParkClick(object? sender, RoutedEventArgs e) => OpenUrl(AppParkUrl);

    private async void OnCheckUpdateClick(object? sender, RoutedEventArgs e)
    {
        var L = LocalizedStrings.Current;
        _checkUpdateBtn.IsEnabled = false;
        _installUpdateBtn.IsVisible = false;
        _updateStatusText.Text = L.UpdateChecking;
        try
        {
            _availableUpdate = await UpdateService.CheckAsync(_currentVersion, _updateCancellation.Token);
            string version = _availableUpdate?.Version.ToString() ?? string.Empty;
            _updateStatusText.Text = _availableUpdate switch
            {
                null => L.UpdateLatest,
                { Asset: null } => L.UpdateNoPackage(version),
                _ => L.UpdateAvailable(version)
            };
            _installUpdateBtn.Content = L.ActionInstallUpdate(version);
            _installUpdateBtn.IsVisible = _availableUpdate?.Asset is not null;
        }
        catch
        {
            _updateStatusText.Text = L.UpdateCheckFailed;
        }
        finally
        {
            _checkUpdateBtn.IsEnabled = true;
        }
    }

    private async void OnInstallUpdateClick(object? sender, RoutedEventArgs e)
    {
        if (_availableUpdate?.Asset is not { } asset) return;
        var L = LocalizedStrings.Current;
        _checkUpdateBtn.IsEnabled = false;
        _installUpdateBtn.IsEnabled = false;
        _updateStatusText.Text = L.UpdateDownloading(0);
        try
        {
            var progress = new Progress<int>(percent =>
            {
                if (!_installUpdateBtn.IsEnabled) _updateStatusText.Text = L.UpdateDownloading(percent);
            });
            string path = await UpdateService.DownloadAsync(asset, progress, _updateCancellation.Token);
            _updateCancellation.Token.ThrowIfCancellationRequested();
            using var process = Process.Start(new ProcessStartInfo { FileName = path, UseShellExecute = true });
            _updateStatusText.Text = OperatingSystem.IsMacOS() ? L.UpdateOpenedMac : L.UpdateOpenedWindows;
        }
        catch
        {
            _updateStatusText.Text = L.UpdateInstallFailed;
        }
        finally
        {
            _checkUpdateBtn.IsEnabled = true;
            _installUpdateBtn.IsEnabled = true;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _updateCancellation.Cancel();
        base.OnClosed(e);
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        }
        catch
        {
            // Ignore browser launch errors
        }
    }

    private void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        _settings.Language = _langCombo.SelectedIndex == 1 ? "en" : "ko";
        if (!string.IsNullOrWhiteSpace(_folderBox.Text))
            _settings.DefaultSaveDirectory = _folderBox.Text.Trim();
        _settings.DefaultFormat = _formatCombo.SelectedIndex switch
        {
            1 => ExportImageFormat.Jpeg,
            2 => ExportImageFormat.WebP,
            _ => ExportImageFormat.Png
        };
        _settings.CopyToClipboardAfterCapture = _copyCheck.IsChecked == true;
        _settings.OpenEditorAfterCapture = _openEditorCheck.IsChecked == true;
        _settings.LaunchAtStartup = _startupCheck.IsChecked == true;
        _settings.CaptureWindowRoundedCorners = _roundedCheck.IsChecked == true;
        _settings.CaptureWindowIncludeShadow = _shadowCheck.IsChecked == true;
        _settings.IncludeCursorInCapture = _includeCursorCheck.IsChecked == true;
        _settings.CaptureDelaySeconds = _delayCombo.SelectedIndex switch
        {
            1 => 3,
            2 => 5,
            3 => 10,
            _ => 0
        };
        _settings.EnableFloatingWidget = _widgetCheck.IsChecked == true;
        _settings.WidgetShape = _widgetShapeCombo.SelectedIndex switch
        {
            1 => FloatingWidgetShape.Vertical,
            2 => FloatingWidgetShape.Square,
            _ => FloatingWidgetShape.Horizontal
        };
        _settings.FloatingWidgetTopmost = _widgetTopmostCheck.IsChecked == true;
        _settings.AutoHideFloatingWidgetInFullscreen = _fullscreenHideCheck.IsChecked == true;
        if (!string.IsNullOrWhiteSpace(_hkRegionBox.Text)) _settings.RegionHotkey = _hkRegionBox.Text.Trim();
        if (!string.IsNullOrWhiteSpace(_hkFullBox.Text)) _settings.FullScreenHotkey = _hkFullBox.Text.Trim();
        if (!string.IsNullOrWhiteSpace(_hkWindowBox.Text)) _settings.ActiveWindowHotkey = _hkWindowBox.Text.Trim();
        if (!string.IsNullOrWhiteSpace(_hkOcrBox.Text)) _settings.OcrHotkey = _hkOcrBox.Text.Trim();

        _settings.Save();
        LocalizedStrings.SetLanguage(_settings.Language);
        WasSaved = true;
        Close(true);
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        WasSaved = false;
        Close(false);
    }

    // Records a gesture in the format the hotkey services parse: Ctrl/Alt/Shift/Win(Cmd) + letter, digit or PrintScreen.
    private static void OnHotkeyKey(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox box || e.Key is Key.Tab or Key.Escape or Key.Enter) return;
        e.Handled = true;
        // Windows reports PrintScreen only on key-up; every other key is taken on key-down.
        bool isPrint = e.Key is Key.PrintScreen;
        if (e.RoutedEvent == KeyUpEvent && !isPrint) return;

        string? key = e.Key switch
        {
            >= Key.A and <= Key.Z => e.Key.ToString(),
            >= Key.D0 and <= Key.D9 => ((int)(e.Key - Key.D0)).ToString(),
            >= Key.NumPad0 and <= Key.NumPad9 => ((int)(e.Key - Key.NumPad0)).ToString(),
            Key.PrintScreen => "PrintScreen",
            _ => null,
        };
        if (key is null) return;

        var parts = new List<string>();
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control)) parts.Add("Ctrl");
        if (e.KeyModifiers.HasFlag(KeyModifiers.Alt)) parts.Add("Alt");
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) parts.Add("Shift");
        if (e.KeyModifiers.HasFlag(KeyModifiers.Meta)) parts.Add(OperatingSystem.IsMacOS() ? "Cmd" : "Win");
        // A bare letter or digit would fire while typing anywhere; require a modifier except for PrintScreen.
        if (parts.Count == 0 && !isPrint) return;
        parts.Add(key);
        box.Text = string.Join("+", parts);
    }
}
