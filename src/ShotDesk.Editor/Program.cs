using Avalonia;

namespace ShotDesk.Editor;

internal static class Program
{
    public static string? InitialFilePath { get; private set; }

    [STAThread]
    public static void Main(string[] args)
    {
        if (args.Length > 0 && File.Exists(args[0]))
            InitialFilePath = args[0];

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<EditorApp>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
