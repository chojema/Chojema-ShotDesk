using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using ShotDesk.App.Views;
using ShotDesk.Core.Localization;
using ShotDesk.Core.Platform;
using ShotDesk.Core.Settings;
using ShotDesk.Platform.MacOS;
#if WINDOWS
using ShotDesk.Platform.Windows;
#endif

namespace ShotDesk.Editor;

public partial class EditorApp : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;

            var settings = AppSettings.Load();
            LocalizedStrings.SetLanguage(settings.Language);

            IClipboardService? clipboard = null;
            IOcrService? ocr = null;
#if WINDOWS
            if (OperatingSystem.IsWindows())
            {
                clipboard = new WindowsClipboardService();
                ocr = new WindowsOcrService();
            }
#endif
            if (OperatingSystem.IsMacOS())
            {
                clipboard = new MacClipboardService();
                ocr = new MacOcrService();
            }

            EditorWindow? mainWin = null;
            mainWin = new EditorWindow(
                settings,
                clipboard,
                onNewCapture: null,
                onOpenSettings: () =>
                {
                    if (mainWin is not null)
                        _ = new SettingsWindow(settings).ShowDialog<bool>(mainWin);
                },
                ocrService: ocr);

            if (!string.IsNullOrWhiteSpace(Program.InitialFilePath))
                _ = mainWin.LoadFromFileAsync(Program.InitialFilePath);

            desktop.MainWindow = mainWin;
        }

        base.OnFrameworkInitializationCompleted();
    }
}
