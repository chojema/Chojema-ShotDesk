using Avalonia;
using ShotDesk.Core.Platform;

namespace ShotDesk.App;

internal static class Program
{
    public static ISingleInstanceGuard? InstanceGuard { get; private set; }

    [STAThread]
    public static void Main(string[] args)
    {
        var guard = new NamedPipeSingleInstanceGuard();
        if (!guard.IsPrimaryInstance)
        {
            string cmd = args.Length > 0 ? args[0] : "open-editor";
            guard.SignalPrimaryAsync(cmd).GetAwaiter().GetResult();
            guard.Dispose();
            return;
        }

        InstanceGuard = guard;
        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        finally
        {
            guard.Dispose();
        }
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
