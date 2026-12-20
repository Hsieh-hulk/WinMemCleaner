using System.ComponentModel;
using WinMemCleaner.App.Interop;
using WinMemCleaner.Core.Presentation;

namespace WinMemCleaner.App.Hotkeys;

/// <summary>Message-only window that owns the global hotkey registration and receives WM_HOTKEY in WndProc.</summary>
internal sealed class HotkeyWindow : NativeWindow, IDisposable
{
    private const int HotkeyId = 0x4D43; // arbitrary app-private id
    private bool _registered;

    public HotkeyWindow()
    {
        CreateHandle(new CreateParams { Parent = NativeMethods.HWND_MESSAGE });
    }

    public event Action? HotkeyPressed;

    public bool IsRegistered => _registered;

    /// <summary>Replaces any existing registration. On failure returns false with the Win32 error message (e.g. combination in use).</summary>
    public bool Register(Hotkey hotkey, out string? error)
    {
        Unregister();
        var flags = (uint)hotkey.Modifiers | NativeMethods.MOD_NOREPEAT;
        if (NativeMethods.RegisterHotKey(Handle, HotkeyId, flags, (uint)hotkey.VirtualKey))
        {
            _registered = true;
            error = null;
            return true;
        }

        error = new Win32Exception(System.Runtime.InteropServices.Marshal.GetLastWin32Error()).Message;
        return false;
    }

    public void Unregister()
    {
        if (_registered)
        {
            NativeMethods.UnregisterHotKey(Handle, HotkeyId);
            _registered = false;
        }
    }

    public void Dispose()
    {
        Unregister();
        if (Handle != IntPtr.Zero)
        {
            DestroyHandle();
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == NativeMethods.WM_HOTKEY && m.WParam == HotkeyId)
        {
            try
            {
                HotkeyPressed?.Invoke();
            }
            catch (Exception)
            {
                // Never let a handler exception escape the window procedure.
            }

            return;
        }

        base.WndProc(ref m);
    }
}
