using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using ShotDesk.Core.Platform;

namespace ShotDesk.Platform.Windows;

public sealed class WindowsGlobalHotkeyService : IGlobalHotkeyService
{
    private readonly ConcurrentDictionary<int, string> _idToAction = new();
    private readonly ConcurrentQueue<(string ActionId, string Gesture)> _pendingRegistrations = new();
    private readonly ManualResetEventSlim _ready = new(false);
    private readonly Thread _messageThread;
    private IntPtr _hwnd;
    private uint _threadId;
    private int _nextId = 1;
    private bool _disposed;

    public WindowsGlobalHotkeyService()
    {
        _messageThread = new Thread(MessageLoop)
        {
            IsBackground = true,
            Name = "ShotDesk.WindowsHotkeyLoop"
        };
        _messageThread.Start();
        _ready.Wait(TimeSpan.FromSeconds(2));
    }

    public event EventHandler<HotkeyTriggeredEventArgs>? HotkeyPressed;

    public bool RegisterHotkey(string actionId, string gesture)
    {
        if (_disposed || _hwnd == IntPtr.Zero) return false;
        _pendingRegistrations.Enqueue((actionId, gesture));
        PostMessage(_hwnd, WM_APP_REGISTER, IntPtr.Zero, IntPtr.Zero);
        return true;
    }

    public void UnregisterAll()
    {
        if (_disposed || _hwnd == IntPtr.Zero) return;
        PostMessage(_hwnd, WM_APP_UNREGISTER_ALL, IntPtr.Zero, IntPtr.Zero);
    }

    private void MessageLoop()
    {
        _threadId = GetCurrentThreadId();
        var cls = new WNDCLASS
        {
            lpfnWndProc = WndProc,
            lpszClassName = $"ShotDeskHotkeyMsgWnd_{Guid.NewGuid():N}"
        };
        RegisterClass(ref cls);
        _hwnd = CreateWindowEx(0, cls.lpszClassName, "ShotDeskHotkeySink", 0, 0, 0, 0, 0, HWND_MESSAGE, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        _ready.Set();

        while (GetMessage(out MSG msg, IntPtr.Zero, 0, 0) > 0)
        {
            TranslateMessage(ref msg);
            DispatchMessage(ref msg);
        }

        UnregisterAllInternal();
        if (_hwnd != IntPtr.Zero)
            DestroyWindow(_hwnd);
        UnregisterClass(cls.lpszClassName, IntPtr.Zero);
    }

    private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WM_HOTKEY)
        {
            int id = wParam.ToInt32();
            if (_idToAction.TryGetValue(id, out var actionId))
                HotkeyPressed?.Invoke(this, new HotkeyTriggeredEventArgs(actionId));
            return IntPtr.Zero;
        }

        if (msg == WM_APP_REGISTER)
        {
            while (_pendingRegistrations.TryDequeue(out var item))
            {
                if (TryParseGesture(item.Gesture, out uint mods, out uint vk))
                {
                    int id = Interlocked.Increment(ref _nextId);
                    if (RegisterHotKey(_hwnd, id, mods | MOD_NOREPEAT, vk))
                        _idToAction[id] = item.ActionId;
                }
            }
            return IntPtr.Zero;
        }

        if (msg == WM_APP_UNREGISTER_ALL)
        {
            UnregisterAllInternal();
            return IntPtr.Zero;
        }

        return DefWindowProc(hWnd, msg, wParam, lParam);
    }

    private void UnregisterAllInternal()
    {
        foreach (var id in _idToAction.Keys)
            UnregisterHotKey(_hwnd, id);
        _idToAction.Clear();
    }

    private static bool TryParseGesture(string gesture, out uint modifiers, out uint vk)
    {
        modifiers = 0;
        vk = 0;
        var parts = gesture.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var part in parts)
        {
            switch (part.ToUpperInvariant())
            {
                case "CTRL":
                case "CONTROL":
                    modifiers |= MOD_CONTROL;
                    break;
                case "ALT":
                    modifiers |= MOD_ALT;
                    break;
                case "SHIFT":
                    modifiers |= MOD_SHIFT;
                    break;
                case "WIN":
                case "META":
                    modifiers |= MOD_WIN;
                    break;
                case "PRINTSCREEN":
                case "PRTSC":
                    vk = VK_SNAPSHOT;
                    break;
                default:
                    if (part.Length == 1 && char.IsLetterOrDigit(part[0]))
                        vk = char.ToUpperInvariant(part[0]);
                    break;
            }
        }
        return vk != 0;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_threadId != 0)
            PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        _messageThread.Join(1000);
        _ready.Dispose();
    }

    private const uint WM_HOTKEY = 0x0312;
    private const uint WM_QUIT = 0x0012;
    private const uint WM_APP_REGISTER = 0x8001;
    private const uint WM_APP_UNREGISTER_ALL = 0x8002;
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT = 0x0004;
    private const uint MOD_WIN = 0x0008;
    private const uint MOD_NOREPEAT = 0x4000;
    private const uint VK_SNAPSHOT = 0x2C;
    private static readonly IntPtr HWND_MESSAGE = new(-3);

    private delegate IntPtr WndProcDelegate(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
    private struct WNDCLASS
    {
        public uint style;
        public WndProcDelegate lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int ptX;
        public int ptY;
    }

    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();
    [DllImport("user32.dll", CharSet = CharSet.Auto)] private static extern ushort RegisterClass(ref WNDCLASS lpWndClass);
    [DllImport("user32.dll", CharSet = CharSet.Auto)] private static extern bool UnregisterClass(string lpClassName, IntPtr hInstance);
    [DllImport("user32.dll", CharSet = CharSet.Auto)] private static extern IntPtr CreateWindowEx(uint exStyle, string className, string windowName, uint style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr hWnd);
    [DllImport("user32.dll")] private static extern int GetMessage(out MSG lpMsg, IntPtr hWnd, uint min, uint max);
    [DllImport("user32.dll")] private static extern bool TranslateMessage(ref MSG lpMsg);
    [DllImport("user32.dll")] private static extern IntPtr DispatchMessage(ref MSG lpMsg);
    [DllImport("user32.dll")] private static extern IntPtr DefWindowProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll")] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}
