using System.Runtime.InteropServices;

// Resolve every P/Invoke in this assembly from System32 only, never from the app folder or PATH.
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace WinMemCleaner.App.Interop;

/// <summary>
/// user32 calls needed only by the UI layer (hotkeys, icon handles). Memory-cleaning Win32/NT calls
/// stay in Core's NativeMemoryApi.
/// </summary>
internal static class NativeMethods
{
    public const int WM_HOTKEY = 0x0312;

    /// <summary>Parent handle that makes a window message-only (HWND_MESSAGE).</summary>
    public static readonly IntPtr HWND_MESSAGE = new(-3);

    /// <summary>Do not auto-repeat while the keys are held down.</summary>
    public const uint MOD_NOREPEAT = 0x4000;

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool DestroyIcon(IntPtr hIcon);
}
