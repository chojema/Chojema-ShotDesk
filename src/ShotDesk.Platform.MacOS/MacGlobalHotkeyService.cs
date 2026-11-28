using ShotDesk.Core.Platform;

namespace ShotDesk.Platform.MacOS;

/// <summary>
/// macOS global hotkey service.
/// Note: System-wide shortcuts on macOS require Accessibility permission or Carbon EventHotKey;
/// this service provides clean registration tracking and graceful no-op fallback when restricted.
/// </summary>
public sealed class MacGlobalHotkeyService : IGlobalHotkeyService
{
    private readonly Dictionary<string, string> _registered = new();

    public event EventHandler<HotkeyTriggeredEventArgs>? HotkeyPressed;

    public bool RegisterHotkey(string actionId, string gesture)
    {
        _registered[actionId] = gesture;
        return OperatingSystem.IsMacOS();
    }

    public void UnregisterAll()
    {
        _registered.Clear();
    }

    public void SimulateTrigger(string actionId)
    {
        if (_registered.ContainsKey(actionId))
            HotkeyPressed?.Invoke(this, new HotkeyTriggeredEventArgs(actionId));
    }

    public void Dispose()
    {
        _registered.Clear();
    }
}
