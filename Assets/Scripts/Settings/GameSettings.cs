using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

public enum SettingId
{
    // Gameplay
    MouseSensitivity,
    InvertY,
    HeadBob,
    FieldOfView,
    // Graphics
    Quality,
    Resolution,
    Fullscreen,
    VSync,
    // Audio
    MasterVolume,
    VoiceVolume, // giọng người chơi khác (proximity voice)
    MicVolume,   // mic của mình
    VoiceEffect, // hiệu ứng méo giọng: 0 tắt, 1 radio, 2 broken
    InputDevice,  // micro dùng cho voice chat (lưu theo TÊN thiết bị, 0 = mặc định hệ thống)
    OutputDevice, // loa / tai nghe phát voice chat
}

/// <summary>
/// Cài đặt của người chơi, lưu bằng PlayerPrefs. Giá trị được cache trong static field
/// nên đọc mỗi frame (PlayerLook, HeadBob) không tốn gì.
/// Bool lưu dạng 0/1, lựa chọn (Quality, Resolution) lưu dạng index.
/// </summary>
public static class GameSettings
{
    private const string Prefix = "settings.";
    private const string BindingsKey = Prefix + "bindings";
    private const string ResWidthKey = Prefix + "resWidth";
    private const string ResHeightKey = Prefix + "resHeight";

    /// <summary>Gọi mỗi khi có cài đặt thay đổi.</summary>
    public static event Action<SettingId> Changed;

    // ---------------- Truy cập nhanh ----------------
    public static float MouseSensitivity => Get(SettingId.MouseSensitivity);
    public static bool InvertY => Get(SettingId.InvertY) > 0.5f;
    public static bool HeadBob => Get(SettingId.HeadBob) > 0.5f;
    public static float FieldOfView => Get(SettingId.FieldOfView);
    public static float MasterVolume => Get(SettingId.MasterVolume);
    public static float VoiceVolume => Get(SettingId.VoiceVolume);
    public static float MicVolume => Get(SettingId.MicVolume);
    public static int VoiceEffect => Mathf.RoundToInt(Get(SettingId.VoiceEffect));
    private static readonly string[] VoiceEffects = { "OFF", "RADIO", "BROKEN" };

    /// <summary>Hệ số âm lượng 0..2 -> thang Vivox -50..50 (xấp xỉ dB, 0 = giữ nguyên, 0 = tắt hẳn).</summary>
    public static int ToVivoxVolume(float v) => v <= 0.001f ? -50 : Mathf.Clamp(Mathf.RoundToInt(20f * Mathf.Log10(v)), -50, 50);

    private static readonly int Count = Enum.GetValues(typeof(SettingId)).Length;
    private static float[] values;
    private static Resolution[] resolutions;

    // ---------------- Khởi tạo ----------------

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Init()
    {
        values = null; // reset khi tắt Domain Reload trong Editor
        EnsureLoaded();
        ApplyGraphics();
        ApplyAudio();
    }

    private static void EnsureLoaded()
    {
        if (values != null) return;

        values = new float[Count];
        for (int i = 0; i < Count; i++)
        {
            var id = (SettingId)i;
            values[i] = id == SettingId.Resolution
                ? FindCurrentResolutionIndex()
                : PlayerPrefs.GetFloat(Prefix + id, GetDefault(id));
        }
    }

    public static float GetDefault(SettingId id)
    {
        switch (id)
        {
            case SettingId.MouseSensitivity: return 1f;
            case SettingId.InvertY: return 0f;
            case SettingId.HeadBob: return 1f;
            case SettingId.FieldOfView: return 70f;
            case SettingId.Quality: return QualitySettings.GetQualityLevel();
            case SettingId.Fullscreen: return Screen.fullScreen ? 1f : 0f;
            case SettingId.VSync: return 1f;
            case SettingId.MasterVolume: return 0.8f;
            case SettingId.VoiceVolume: return 1f;
            case SettingId.MicVolume: return 1f;
            case SettingId.VoiceEffect: return 1f;
            default: return 0f;
        }
    }

    // ---------------- Đọc / ghi ----------------

    public static float Get(SettingId id)
    {
        EnsureLoaded();
        if (IsDevice(id)) return DeviceIndex(id);
        return values[(int)id];
    }

    public static void Set(SettingId id, float value)
    {
        EnsureLoaded();
        if (IsDevice(id))
        {
            string[] opts = GetOptions(id);
            int i = Mathf.Clamp(Mathf.RoundToInt(value), 0, opts.Length - 1);
            string name = i == 0 ? "" : opts[i];
            if (PlayerPrefs.GetString(DeviceKey(id), "") == name) return;
            PlayerPrefs.SetString(DeviceKey(id), name);
            Changed?.Invoke(id);
            return;
        }
        value = Clamp(id, value);
        if (Mathf.Approximately(values[(int)id], value)) return;

        values[(int)id] = value;

        if (id == SettingId.Resolution)
        {
            Resolution r = GetResolutions()[(int)value];
            PlayerPrefs.SetInt(ResWidthKey, r.width);
            PlayerPrefs.SetInt(ResHeightKey, r.height);
        }
        else
        {
            PlayerPrefs.SetFloat(Prefix + id, value);
        }

        switch (id)
        {
            case SettingId.Quality:
            case SettingId.Resolution:
            case SettingId.Fullscreen:
            case SettingId.VSync:
                ApplyGraphics();
                break;
            case SettingId.MasterVolume:
                ApplyAudio();
                break;
        }

        Changed?.Invoke(id);
    }

    /// <summary>Ghi PlayerPrefs xuống ổ đĩa. Gọi khi rời menu Settings.</summary>
    public static void Save() => PlayerPrefs.Save();

    // ---------------- Thông tin cho UI ----------------

    /// <summary>Khoảng giá trị cho slider.</summary>
    public static Vector2 GetRange(SettingId id)
    {
        switch (id)
        {
            case SettingId.MouseSensitivity: return new Vector2(0.1f, 3f);
            case SettingId.FieldOfView: return new Vector2(60f, 100f);
            case SettingId.MasterVolume: return new Vector2(0f, 1f);
            case SettingId.VoiceVolume: return new Vector2(0f, 2f);
            case SettingId.MicVolume: return new Vector2(0f, 2f);
            default:
                string[] options = GetOptions(id);
                return new Vector2(0f, options != null ? options.Length - 1 : 1f);
        }
    }

    /// <summary>Danh sách lựa chọn cho stepper. Null = setting dạng số (slider).</summary>
    public static string[] GetOptions(SettingId id)
    {
        switch (id)
        {
            case SettingId.InvertY:
            case SettingId.HeadBob:
            case SettingId.Fullscreen:
            case SettingId.VSync:
                return OffOn;

            case SettingId.VoiceEffect:
                return VoiceEffects;

            case SettingId.InputDevice:
                return DeviceList(InputDeviceProvider != null ? InputDeviceProvider() : MicrophoneNames());

            case SettingId.OutputDevice:
                return DeviceList(OutputDeviceProvider != null ? OutputDeviceProvider() : null);

            case SettingId.Quality:
                string[] names = QualitySettings.names;
                var upper = new string[names.Length];
                for (int i = 0; i < names.Length; i++) upper[i] = names[i].ToUpperInvariant();
                return upper;

            case SettingId.Resolution:
                Resolution[] res = GetResolutions();
                var labels = new string[res.Length];
                for (int i = 0; i < res.Length; i++) labels[i] = $"{res[i].width} x {res[i].height}";
                return labels;

            default:
                return null;
        }
    }

    /// <summary>Text hiển thị cho giá trị số.</summary>
    public static string Format(SettingId id, float value)
    {
        switch (id)
        {
            case SettingId.MouseSensitivity: return value.ToString("0.00") + "x";
            case SettingId.FieldOfView: return Mathf.RoundToInt(value).ToString();
            case SettingId.MasterVolume: return Mathf.RoundToInt(value * 100f) + "%";
            case SettingId.VoiceVolume:
            case SettingId.MicVolume: return value <= 0.001f ? "MUTE" : Mathf.RoundToInt(value * 100f) + "%";
            default: return value.ToString("0.##");
        }
    }

    private static readonly string[] OffOn = { "OFF", "ON" };

    // ---------------- Thiết bị âm thanh (voice chat) ----------------

    public const string DefaultDevice = "SYSTEM DEFAULT";

    /// <summary>
    /// Danh sách thiết bị thật (ProximityVoice gán khi Vivox sẵn sàng). Chưa có (chơi offline / ở menu):
    /// micro lấy từ Microphone.devices của Unity, loa chỉ có "mặc định hệ thống".
    /// </summary>
    public static Func<string[]> InputDeviceProvider, OutputDeviceProvider;

    /// <summary>Tên thiết bị đã chọn ("" = mặc định hệ thống).</summary>
    public static string InputDeviceName => PlayerPrefs.GetString(DeviceKey(SettingId.InputDevice), "");
    public static string OutputDeviceName => PlayerPrefs.GetString(DeviceKey(SettingId.OutputDevice), "");

    private static bool IsDevice(SettingId id) => id == SettingId.InputDevice || id == SettingId.OutputDevice;
    private static string DeviceKey(SettingId id) => Prefix + id + ".name";

    private static int DeviceIndex(SettingId id)
    {
        string name = id == SettingId.InputDevice ? InputDeviceName : OutputDeviceName;
        if (string.IsNullOrEmpty(name)) return 0;
        string[] opts = GetOptions(id);
        int i = Array.IndexOf(opts, name);
        return i < 0 ? 0 : i; // thiết bị đã rút ra -> hiện "mặc định"
    }

    private static string[] MicrophoneNames()
    {
        try { return Microphone.devices; } catch { return null; }
    }

    private static string[] DeviceList(string[] devices)
    {
        var list = new List<string> { DefaultDevice };
        if (devices != null)
            foreach (string d in devices)
                if (!string.IsNullOrEmpty(d) && !list.Contains(d)) list.Add(d);
        return list.ToArray();
    }

    private static float Clamp(SettingId id, float value)
    {
        Vector2 range = GetRange(id);
        value = Mathf.Clamp(value, range.x, range.y);
        return GetOptions(id) != null ? Mathf.Round(value) : value;
    }

    // ---------------- Áp dụng ----------------

    private static void ApplyGraphics()
    {
        int quality = (int)Get(SettingId.Quality);
        if (quality != QualitySettings.GetQualityLevel())
            QualitySettings.SetQualityLevel(quality, true);

        // Đặt sau Quality vì đổi Quality Level sẽ ghi đè vSyncCount
        QualitySettings.vSyncCount = Get(SettingId.VSync) > 0.5f ? 1 : 0;

        FullScreenMode mode = Get(SettingId.Fullscreen) > 0.5f
            ? FullScreenMode.FullScreenWindow
            : FullScreenMode.Windowed;

        Resolution[] res = GetResolutions();
        if (res.Length > 0)
        {
            Resolution r = res[Mathf.Clamp((int)Get(SettingId.Resolution), 0, res.Length - 1)];
            if (r.width != Screen.width || r.height != Screen.height || Screen.fullScreenMode != mode)
                Screen.SetResolution(r.width, r.height, mode);
        }
    }

    private static void ApplyAudio() => AudioListener.volume = MasterVolume;

    // Danh sách độ phân giải không trùng (bỏ qua tần số quét)
    private static Resolution[] GetResolutions()
    {
        if (resolutions != null) return resolutions;

        var list = new List<Resolution>();
        foreach (Resolution r in Screen.resolutions)
        {
            if (!list.Exists(x => x.width == r.width && x.height == r.height))
                list.Add(r);
        }
        if (list.Count == 0) list.Add(Screen.currentResolution);

        resolutions = list.ToArray();
        return resolutions;
    }

    private static int FindCurrentResolutionIndex()
    {
        Resolution[] res = GetResolutions();
        int w = PlayerPrefs.GetInt(ResWidthKey, Screen.width);
        int h = PlayerPrefs.GetInt(ResHeightKey, Screen.height);

        for (int i = 0; i < res.Length; i++)
        {
            if (res[i].width == w && res[i].height == h) return i;
        }
        return res.Length - 1; // không khớp -> lấy độ phân giải lớn nhất
    }

    // ---------------- Phím (Controls) ----------------

    public static void ApplyBindingOverrides(InputActionAsset asset)
    {
        string json = PlayerPrefs.GetString(BindingsKey, string.Empty);
        if (asset != null && !string.IsNullOrEmpty(json))
            asset.LoadBindingOverridesFromJson(json);
    }

    public static void SaveBindingOverrides(InputActionAsset asset)
    {
        if (asset == null) return;
        PlayerPrefs.SetString(BindingsKey, asset.SaveBindingOverridesAsJson());
        PlayerPrefs.Save();
    }
}
