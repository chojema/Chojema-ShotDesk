using System.Text.Json;
using System.Text.Json.Serialization;

namespace ShotDesk.Core.Settings;

public enum ExportImageFormat
{
    Png,
    Jpeg,
    WebP
}

public enum FloatingWidgetShape
{
    Horizontal,
    Vertical,
    Square
}

public sealed class AppSettings
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    public string Language { get; set; } = "ko";
    public string DefaultSaveDirectory { get; set; } = GetDefaultPicturesFolder();
    public ExportImageFormat DefaultFormat { get; set; } = ExportImageFormat.Png;
    public int JpegQuality { get; set; } = 92;
    public bool CopyToClipboardAfterCapture { get; set; } = true;
    public bool OpenEditorAfterCapture { get; set; } = true;
    public bool ShowNotificationAfterCapture { get; set; } = true;
    public bool LaunchAtStartup { get; set; } = false;
    public bool CaptureWindowRoundedCorners { get; set; } = true;
    public bool CaptureWindowIncludeShadow { get; set; } = false;
    public bool IncludeCursorInCapture { get; set; } = false;
    public int CaptureDelaySeconds { get; set; } = 0;
    public bool EnableFloatingWidget { get; set; } = false;
    public FloatingWidgetShape WidgetShape { get; set; } = FloatingWidgetShape.Horizontal;
    public bool FloatingWidgetTopmost { get; set; } = false;
    public bool AutoHideFloatingWidgetInFullscreen { get; set; } = true;
    public int? FloatingWidgetX { get; set; }
    public int? FloatingWidgetY { get; set; }
    public string RegionHotkey { get; set; } = OperatingSystem.IsMacOS() ? "Cmd+Shift+4" : "PrintScreen";
    public string FullScreenHotkey { get; set; } = OperatingSystem.IsMacOS() ? "Cmd+Shift+3" : "Ctrl+PrintScreen";
    public string ActiveWindowHotkey { get; set; } = OperatingSystem.IsMacOS() ? "Cmd+Shift+5" : "Alt+PrintScreen";
    public string OcrHotkey { get; set; } = OperatingSystem.IsMacOS() ? "Cmd+Shift+O" : "Ctrl+Shift+O";

    public static string GetSettingsPath()
    {
        var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(baseDir, "ChojemaShotDesk", "settings.json");
    }

    public static string GetDefaultPicturesFolder()
    {
        var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
        return Path.Combine(string.IsNullOrWhiteSpace(pictures) ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) : pictures, "Chojema ShotDesk");
    }

    public static AppSettings Load()
    {
        var path = GetSettingsPath();
        if (!File.Exists(path))
            return new AppSettings();

        try
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
        }
        catch
        {
            return new AppSettings();
        }
    }

    public void Save()
    {
        var path = GetSettingsPath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var json = JsonSerializer.Serialize(this, JsonOptions);
        File.WriteAllText(path, json);
    }
}
