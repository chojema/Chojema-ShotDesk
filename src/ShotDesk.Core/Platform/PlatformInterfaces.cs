using SkiaSharp;

namespace ShotDesk.Core.Platform;

using ShotDesk.Core.Capture;

public interface IScreenCaptureBackend
{
    IReadOnlyList<DisplayInfo> GetDisplays();
    IReadOnlyList<PixelRect> GetSmartCaptureTargets() => Array.Empty<PixelRect>();
    Task<CaptureResult?> CaptureFullScreenAsync(CancellationToken ct = default);
    Task<CaptureResult?> CaptureActiveWindowAsync(bool roundedCorners = true, bool includeShadow = false, CancellationToken ct = default);
    Task<CaptureResult?> CaptureRegionAsync(PixelRect region, CancellationToken ct = default);
    /// <summary>Returns false (after guiding the user) when the OS has not granted screen capture.</summary>
    bool EnsureCaptureAccess() => true;
}

public sealed class HotkeyTriggeredEventArgs : EventArgs
{
    public HotkeyTriggeredEventArgs(string actionId)
    {
        ActionId = actionId;
    }

    public string ActionId { get; }
}

public interface IGlobalHotkeyService : IDisposable
{
    event EventHandler<HotkeyTriggeredEventArgs>? HotkeyPressed;
    bool RegisterHotkey(string actionId, string gesture);
    void UnregisterAll();
}

public interface IClipboardService
{
    Task<bool> CopyImageAsync(SKBitmap bitmap, CancellationToken ct = default);
    Task<SKBitmap?> GetImageAsync(CancellationToken ct = default);
    Task<bool> CopyTextAsync(string text, CancellationToken ct = default);
}

public interface IOcrService
{
    Task<string> RecognizeTextAsync(SKBitmap bitmap, CancellationToken ct = default);
}

public interface IScrollCaptureService
{
    Task<CaptureResult?> CaptureScrollingRegionAsync(PixelRect region, int maxFrames = 10, CancellationToken ct = default);
}

public interface IStartupService
{
    void SetEnabled(bool enabled);
}

public interface ISingleInstanceGuard : IDisposable
{
    bool IsPrimaryInstance { get; }
    event EventHandler<string>? ActivationRequested;
    void StartListening();
    Task<bool> SignalPrimaryAsync(string command, CancellationToken ct = default);
}
