namespace WinMemCleaner.Core.Presentation;

/// <summary>Values match the Win32 MOD_* flags used by RegisterHotKey.</summary>
[Flags]
public enum HotkeyModifiers
{
    None = 0,
    Alt = 1,
    Control = 2,
    Shift = 4,
    Win = 8,
}

public sealed record Hotkey(HotkeyModifiers Modifiers, int VirtualKey)
{
    public static readonly Hotkey Default = new(HotkeyModifiers.Control | HotkeyModifiers.Alt, 'M');

    /// <summary>Canonical text, e.g. "Ctrl+Alt+M".</summary>
    public override string ToString()
    {
        var parts = new List<string>();
        if (Modifiers.HasFlag(HotkeyModifiers.Control))
        {
            parts.Add("Ctrl");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Alt))
        {
            parts.Add("Alt");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Shift))
        {
            parts.Add("Shift");
        }

        if (Modifiers.HasFlag(HotkeyModifiers.Win))
        {
            parts.Add("Win");
        }

        parts.Add(HotkeyParser.KeyName(VirtualKey) ?? $"0x{VirtualKey:X}");
        return string.Join('+', parts);
    }
}

public static class HotkeyParser
{
    private const int FirstFunctionKey = 0x70; // VK_F1
    private const int FunctionKeyCount = 24;

    /// <summary>Accepts A-Z, 0-9 and F1-F24 plus at least one modifier. Virtual-key codes equal System.Windows.Forms.Keys values.</summary>
    public static bool TryCreate(HotkeyModifiers modifiers, int virtualKey, out Hotkey hotkey)
    {
        hotkey = Hotkey.Default;
        if (modifiers == HotkeyModifiers.None || KeyName(virtualKey) is null)
        {
            return false;
        }

        hotkey = new Hotkey(modifiers, virtualKey);
        return true;
    }

    public static bool TryParse(string? text, out Hotkey hotkey)
    {
        hotkey = Hotkey.Default;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var modifiers = HotkeyModifiers.None;
        int? key = null;
        foreach (var raw in text.Split('+'))
        {
            var token = raw.Trim();
            if (token.Length == 0)
            {
                return false;
            }

            var modifier = ParseModifier(token);
            if (modifier != HotkeyModifiers.None)
            {
                if (modifiers.HasFlag(modifier))
                {
                    return false;
                }

                modifiers |= modifier;
                continue;
            }

            if (key is not null || ParseKey(token) is not { } vk)
            {
                return false;
            }

            key = vk;
        }

        return key is { } k && TryCreate(modifiers, k, out hotkey);
    }

    public static string? KeyName(int virtualKey)
    {
        if (virtualKey is >= 'A' and <= 'Z' or >= '0' and <= '9')
        {
            return ((char)virtualKey).ToString();
        }

        if (virtualKey is >= FirstFunctionKey and < FirstFunctionKey + FunctionKeyCount)
        {
            return $"F{virtualKey - FirstFunctionKey + 1}";
        }

        return null;
    }

    private static HotkeyModifiers ParseModifier(string token) => token.ToUpperInvariant() switch
    {
        "CTRL" or "CONTROL" => HotkeyModifiers.Control,
        "ALT" => HotkeyModifiers.Alt,
        "SHIFT" => HotkeyModifiers.Shift,
        "WIN" or "WINDOWS" => HotkeyModifiers.Win,
        _ => HotkeyModifiers.None,
    };

    private static int? ParseKey(string token)
    {
        var upper = token.ToUpperInvariant();
        if (upper.Length == 1 && (upper[0] is >= 'A' and <= 'Z' or >= '0' and <= '9'))
        {
            return upper[0];
        }

        if (upper[0] == 'F' && int.TryParse(upper.AsSpan(1), out var n) && n is >= 1 and <= FunctionKeyCount)
        {
            return FirstFunctionKey + n - 1;
        }

        return null;
    }
}
