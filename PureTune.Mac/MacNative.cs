using System.Runtime.InteropServices;
using CloudLitePlayer.Services;

namespace PureTune.Mac;

/// <summary>
/// P/Invoke bridge to libPureTuneNative.dylib (Now Playing, media keys, global hotkeys, Dock reopen).
/// All entry points fail soft if the bridge or a macOS permission is unavailable.
/// </summary>
internal static class MacNative
{
    private const string Lib = "PureTuneNative";

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void IntCallback(int value);

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private delegate void VoidCallback();

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern void pt_media_init(IntCallback? callback);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern void pt_media_update(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string? title,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string? artist,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string? album,
        double duration, double elapsed, int playing,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string? artworkPath);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern void pt_observe_activate(VoidCallback? callback);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern void pt_set_dock_icon([MarshalAs(UnmanagedType.LPUTF8Str)] string? path);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern int pt_hotkeys_register(int count, uint[] keyCodes, uint[] modifiers, uint[] ids, IntCallback? callback);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern void pt_hotkeys_clear();

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern int pt_media_has_info();

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern void pt_hide_app();

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern void pt_show_app();

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern void pt_set_click_through(IntPtr handle, int enabled);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern int pt_describe_platform_handle(IntPtr handle);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern int pt_install_dock_menu(IntCallback? callback);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern int pt_dock_menu_item_count();

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern int pt_audio_hog_acquire([MarshalAs(UnmanagedType.LPUTF8Str)] string? deviceName, int pid, IntPtr message, int messageLength);

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern void pt_audio_hog_release();

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern int pt_audio_hog_active();

    [DllImport(Lib, CallingConvention = CallingConvention.Cdecl)]
    private static extern int pt_audio_hog_device_name(IntPtr buffer, int length);

    private static readonly IntCallback MediaCb = OnMediaCommand;
    private static readonly IntCallback HotkeyCb = OnHotkey;
    private static readonly IntCallback DockMenuCb = OnDockMenuAction;
    private static readonly VoidCallback ActivateCb = OnActivated;
    private static bool _initialized;
    private static bool _available;
    private static readonly object InitLock = new();

    public static event Action<int>? MediaCommand;
    public static event Action<int>? HotkeyAction;
    public static event Action<int>? DockMenuAction;
    public static event Action? Activated;

    public static void EnsureInitialized()
    {
        if (_initialized) return;
        lock (InitLock)
        {
            if (_initialized) return;
            _initialized = true;
            try
            {
                pt_media_init(MediaCb);
                pt_observe_activate(ActivateCb);
                _available = true;
            }
            catch (Exception ex)
            {
                DiagnosticLogger.Warn("MacNative", $"Native bridge unavailable: {ex.GetType().Name} {ex.Message}");
                _available = false;
            }
        }
    }

    private static void OnMediaCommand(int command)
    {
        try { MediaCommand?.Invoke(command); }
        catch (Exception ex) { DiagnosticLogger.Warn("MacNative", ex.Message); }
    }

    private static void OnHotkey(int id)
    {
        try { HotkeyAction?.Invoke(id); }
        catch (Exception ex) { DiagnosticLogger.Warn("MacNative", ex.Message); }
    }

    private static void OnDockMenuAction(int action)
    {
        try { DockMenuAction?.Invoke(action); }
        catch (Exception ex) { DiagnosticLogger.Warn("MacNative", ex.Message); }
    }

    public static bool InstallDockMenu()
    {
        if (!_available) return false;
        try { return pt_install_dock_menu(DockMenuCb) == 1; }
        catch (Exception ex) { DiagnosticLogger.Warn("DockMenu", ex.Message); return false; }
    }

    public static int DockMenuItemCount()
    {
        if (!_available) return 0;
        try { return pt_dock_menu_item_count(); } catch { return 0; }
    }

    private static void OnActivated()
    {
        try { Activated?.Invoke(); }
        catch (Exception ex) { DiagnosticLogger.Warn("MacNative", ex.Message); }
    }

    public static void UpdateNowPlaying(string? title, string? artist, string? album, double duration, double elapsed, bool playing, string? artworkPath)
    {
        if (!_available) return;
        try { pt_media_update(title ?? string.Empty, artist ?? string.Empty, album ?? string.Empty, duration, elapsed, playing ? 1 : 0, artworkPath); }
        catch (Exception ex) { DiagnosticLogger.Warn("MacNative", ex.Message); }
    }

    public static void SetDockIcon(string path)
    {
        if (!_available) return;
        try { pt_set_dock_icon(path); } catch { }
    }

    public static bool HasNowPlayingInfo()
    {
        if (!_available) return false;
        try { return pt_media_has_info() != 0; } catch { return false; }
    }

    public static void HideApp()
    {
        if (!_available) return;
        try { pt_hide_app(); } catch { }
    }

    public static void ShowApp()
    {
        if (!_available) return;
        try { pt_show_app(); } catch { }
    }

    public static void SetClickThrough(IntPtr handle, bool enabled)
    {
        if (!_available || handle == IntPtr.Zero) return;
        try { pt_set_click_through(handle, enabled ? 1 : 0); } catch { }
    }

    public static int DescribePlatformHandle(IntPtr handle)
    {
        if (!_available || handle == IntPtr.Zero) return 0;
        try { return pt_describe_platform_handle(handle); } catch { return 0; }
    }

    public static (bool Ok, string Message) AcquireExclusiveAudio(string? deviceName)
    {
        EnsureInitialized();
        if (!_available) return (false, "原生音频桥接不可用");
        IntPtr buffer = Marshal.AllocHGlobal(512);
        try
        {
            int result = pt_audio_hog_acquire(string.IsNullOrWhiteSpace(deviceName) ? null : deviceName, Environment.ProcessId, buffer, 512);
            string message = Marshal.PtrToStringUTF8(buffer) ?? string.Empty;
            return (result == 1, message);
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("MacNative", ex.Message);
            return (false, ex.Message);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public static void ReleaseExclusiveAudio()
    {
        if (!_available) return;
        try { pt_audio_hog_release(); } catch { }
    }

    public static bool IsExclusiveAudioActive()
    {
        if (!_available) return false;
        try { return pt_audio_hog_active() == 1; } catch { return false; }
    }

    public static string ExclusiveAudioDeviceName()
    {
        if (!_available) return string.Empty;
        IntPtr buffer = Marshal.AllocHGlobal(512);
        try
        {
            int result = pt_audio_hog_device_name(buffer, 512);
            return result == 1 ? Marshal.PtrToStringUTF8(buffer) ?? string.Empty : string.Empty;
        }
        catch { return string.Empty; }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public static void ClearHotkeys()
    {
        if (!_available) return;
        try { pt_hotkeys_clear(); } catch { }
    }

    /// <summary>Registers global hotkeys. Action IDs match MainWindow.HotkeyKind (0..4). Returns registered count.</summary>
    public static int RegisterHotkeys(IReadOnlyList<(int Id, string Combo)> hotkeys, out List<int> failedIds)
    {
        failedIds = new List<int>();
        if (!_available)
        {
            failedIds.AddRange(hotkeys.Select(h => h.Id));
            return 0;
        }
        var codes = new List<uint>();
        var mods = new List<uint>();
        var ids = new List<uint>();
        foreach (var (id, combo) in hotkeys)
        {
            if (TryParseHotkey(combo, out uint code, out uint mod))
            {
                codes.Add(code); mods.Add(mod); ids.Add((uint)id);
            }
            else failedIds.Add(id);
        }
        if (codes.Count == 0) { ClearHotkeys(); return 0; }
        try
        {
            int count = pt_hotkeys_register(codes.Count, codes.ToArray(), mods.ToArray(), ids.ToArray(), HotkeyCb);
            // If Carbon rejects a combination, report all candidates; callers simply show a soft warning.
            if (count < codes.Count)
                failedIds.AddRange(ids.Skip(count).Select(x => (int)x));
            return count;
        }
        catch (Exception ex)
        {
            DiagnosticLogger.Warn("MacNative", ex.Message);
            failedIds.AddRange(ids.Select(x => (int)x));
            return 0;
        }
    }

    private static readonly Dictionary<string, uint> KeyCodes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["A"] = 0x00, ["S"] = 0x01, ["D"] = 0x02, ["F"] = 0x03, ["H"] = 0x04, ["G"] = 0x05, ["Z"] = 0x06,
        ["X"] = 0x07, ["C"] = 0x08, ["V"] = 0x09, ["B"] = 0x0B, ["Q"] = 0x0C, ["W"] = 0x0D, ["E"] = 0x0E,
        ["R"] = 0x0F, ["Y"] = 0x10, ["T"] = 0x11, ["1"] = 0x12, ["2"] = 0x13, ["3"] = 0x14, ["4"] = 0x15,
        ["6"] = 0x16, ["5"] = 0x17, ["="] = 0x18, ["9"] = 0x19, ["7"] = 0x1A, ["-"] = 0x1B, ["8"] = 0x1C,
        ["0"] = 0x1D, ["]"] = 0x1E, ["O"] = 0x1F, ["U"] = 0x20, ["["] = 0x21, ["I"] = 0x22, ["P"] = 0x23,
        ["Return"] = 0x24, ["Enter"] = 0x24, ["L"] = 0x25, ["J"] = 0x26, ["'"] = 0x27, ["K"] = 0x28, [";"] = 0x29,
        ["\\"] = 0x2A, [","] = 0x2B, ["/"] = 0x2C, ["N"] = 0x2D, ["M"] = 0x2E, ["."] = 0x2F, ["Tab"] = 0x30,
        ["Space"] = 0x31, ["Back"] = 0x33, ["Escape"] = 0x35, ["F1"] = 0x7A, ["F2"] = 0x78, ["F3"] = 0x63,
        ["F4"] = 0x76, ["F5"] = 0x60, ["F6"] = 0x61, ["F7"] = 0x62, ["F8"] = 0x64, ["F9"] = 0x65,
        ["F10"] = 0x6D, ["F11"] = 0x67, ["F12"] = 0x6F, ["Home"] = 0x73, ["PageUp"] = 0x74, ["End"] = 0x77,
        ["PageDown"] = 0x79, ["Left"] = 0x7B, ["Right"] = 0x7C, ["Down"] = 0x7D, ["Up"] = 0x7E
    };

    public static bool TryParseHotkey(string? combo, out uint keyCode, out uint carbonModifiers)
    {
        keyCode = 0; carbonModifiers = 0;
        if (string.IsNullOrWhiteSpace(combo)) return false;
        var parts = combo.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        string? keyName = null;
        foreach (var part in parts)
        {
            switch (part.ToLowerInvariant())
            {
                case "cmd":
                case "command":
                case "meta":
                case "super":
                case "⌘": carbonModifiers |= 0x0100; break;
                case "shift":
                case "⇧": carbonModifiers |= 0x0200; break;
                case "alt":
                case "option":
                case "opt":
                case "⌥": carbonModifiers |= 0x0800; break;
                case "ctrl":
                case "control":
                case "⌃": carbonModifiers |= 0x1000; break;
                default: keyName = part; break;
            }
        }
        if (keyName == null) return false;
        if (KeyCodes.TryGetValue(keyName, out keyCode)) return true;
        // Arrow / special aliases already covered; single character keys are case-insensitive.
        return false;
    }
}
