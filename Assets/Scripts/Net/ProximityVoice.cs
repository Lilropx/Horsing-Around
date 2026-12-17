using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Services.Vivox;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Proximity voice chat bằng Vivox (kênh 3D / positional): càng xa càng nhỏ, quá audibleDistance thì không nghe.
/// Thứ tự bắt buộc: UGS Core -> đăng nhập (NetSession đã làm) -> Vivox InitializeAsync -> LoginAsync -> JoinPositionalChannelAsync.
/// Mỗi khung hình (giới hạn ~10 lần/giây) báo vị trí camera của mình cho kênh (Set3DPosition) - vừa là "miệng" vừa là "tai".
/// [V] bật / tắt mic. Vivox lỗi (chưa bật dịch vụ...) thì game vẫn chạy bình thường, chỉ không có voice.
/// </summary>
public class ProximityVoice : MonoBehaviour
{
    [Header("Khoảng cách (m)")]
    [Tooltip("Xa hơn khoảng này thì không nghe thấy")]
    [SerializeField] private int audibleDistance = 28;
    [Tooltip("Gần hơn khoảng này thì nghe to nhất")]
    [SerializeField] private int conversationalDistance = 3;
    [SerializeField] private float fadeIntensity = 1f;
    [SerializeField] private Key muteKey = Key.V;

    public static ProximityVoice Instance { get; private set; }

    /// <summary>Đã vào kênh voice.</summary>
    public static bool Connected => Instance != null && Instance.channel != null && Instance.joined;
    public static bool MicMuted => Instance != null && Instance.muted;
    public static string StatusText { get; private set; }

    private static bool vivoxInitialized;
    private string channel;
    private bool joined;
    private bool muted;
    private float posTimer;
    private bool subscribed;
    private readonly Dictionary<string, VivoxParticipant> participants = new Dictionary<string, VivoxParticipant>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        vivoxInitialized = false;
        Instance = null;
        StatusText = null;
    }

    private void Awake()
    {
        Instance = this;
        GameSettings.Changed += OnSettingChanged;
    }

    private void OnDestroy()
    {
        GameSettings.Changed -= OnSettingChanged;
        Unsubscribe();
        if (vivoxInitialized)
        {
            try
            {
                VivoxService.Instance.AvailableInputDevicesChanged -= OnAvailableDevicesChanged;
                VivoxService.Instance.AvailableOutputDevicesChanged -= OnAvailableDevicesChanged;
            }
            catch { }
            GameSettings.InputDeviceProvider = GameSettings.OutputDeviceProvider = null;
        }
        if (Instance == this) Instance = null;
    }

    /// <summary>Người chơi có id đăng nhập này đang nói (để hiện chấm sáng trên capsule).</summary>
    public static bool IsSpeaking(string playerId)
    {
        if (Instance == null || string.IsNullOrEmpty(playerId)) return false;
        return Instance.participants.TryGetValue(playerId, out VivoxParticipant p) && p != null && p.SpeechDetected && !p.IsMuted;
    }

    /// <summary>Độ to giọng người này lúc này (0..1) - model ngựa há miệng theo. Lấy từ tín hiệu thật đi qua tap, không có tap thì dùng AudioEnergy của Vivox.</summary>
    public static float Level(string playerId)
    {
        if (Instance == null || string.IsNullOrEmpty(playerId)) return 0f;
        if (!Instance.participants.TryGetValue(playerId, out VivoxParticipant p) || p == null || p.IsMuted) return 0f;
        if (Instance.taps.TryGetValue(playerId, out var t) && t.fx != null && t.src != null && t.src.isPlaying) return Mathf.Clamp01(t.fx.Level);
        return p.SpeechDetected ? Mathf.Clamp01((float)p.AudioEnergy * 1.4f) : 0f;
    }

    // ================================================================ Âm lượng (Cài đặt > VOICE)

    private const string PlayerVolumePrefix = "voice.player.";

    private void OnSettingChanged(SettingId id)
    {
        if (id == SettingId.VoiceVolume || id == SettingId.MicVolume) ApplyDeviceVolumes();
        if (id == SettingId.VoiceVolume || id == SettingId.VoiceEffect) RefreshTaps();
        if (id == SettingId.InputDevice || id == SettingId.OutputDevice) _ = ApplyAudioDevicesAsync();
    }

    // ================================================================ Thiết bị (Cài đặt > AUDIO > DEVICES)

    private static readonly string[] VivoxDefaultNames = { "Default System Device", "Default Communication Device", "No Device" };

    private static bool IsVivoxSpecial(string name)
    {
        foreach (string s in VivoxDefaultNames) if (string.Equals(name, s, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>Vivox sẵn sàng: danh sách thiết bị trong Cài đặt lấy từ Vivox (đúng tên Vivox dùng để chọn).</summary>
    private void HookDeviceLists()
    {
        GameSettings.InputDeviceProvider = () =>
        {
            var list = new List<string>();
            foreach (VivoxInputDevice d in VivoxService.Instance.AvailableInputDevices) if (!IsVivoxSpecial(d.DeviceName)) list.Add(d.DeviceName);
            return list.ToArray();
        };
        GameSettings.OutputDeviceProvider = () =>
        {
            var list = new List<string>();
            foreach (VivoxOutputDevice d in VivoxService.Instance.AvailableOutputDevices) if (!IsVivoxSpecial(d.DeviceName)) list.Add(d.DeviceName);
            return list.ToArray();
        };
    }

    /// <summary>Chọn micro / loa theo cài đặt (tên rỗng hoặc thiết bị đã rút ra = mặc định hệ thống).</summary>
    private async Task ApplyAudioDevicesAsync()
    {
        if (!vivoxInitialized) return;
        try
        {
            VivoxInputDevice inDev = null, inDefault = null;
            foreach (VivoxInputDevice d in VivoxService.Instance.AvailableInputDevices)
            {
                if (d.DeviceName == GameSettings.InputDeviceName) inDev = d;
                if (inDefault == null && string.Equals(d.DeviceName, VivoxDefaultNames[0], StringComparison.OrdinalIgnoreCase)) inDefault = d;
            }
            VivoxInputDevice wantIn = inDev ?? inDefault;
            if (wantIn != null && VivoxService.Instance.ActiveInputDevice?.DeviceID != wantIn.DeviceID)
                await VivoxService.Instance.SetActiveInputDeviceAsync(wantIn);

            VivoxOutputDevice outDev = null, outDefault = null;
            foreach (VivoxOutputDevice d in VivoxService.Instance.AvailableOutputDevices)
            {
                if (d.DeviceName == GameSettings.OutputDeviceName) outDev = d;
                if (outDefault == null && string.Equals(d.DeviceName, VivoxDefaultNames[0], StringComparison.OrdinalIgnoreCase)) outDefault = d;
            }
            VivoxOutputDevice wantOut = outDev ?? outDefault;
            if (wantOut != null && VivoxService.Instance.ActiveOutputDevice?.DeviceID != wantOut.DeviceID)
                await VivoxService.Instance.SetActiveOutputDeviceAsync(wantOut);
        }
        catch (Exception e) { Debug.LogWarning("[ProximityVoice] Device: " + e.Message); }
    }

    // Cắm / rút thiết bị khi đang chơi: áp lại lựa chọn (thiết bị đã chọn cắm lại thì tự dùng lại)
    private void OnAvailableDevicesChanged() => _ = ApplyAudioDevicesAsync();

    private async Task InitVivoxAsync()
    {
        if (vivoxInitialized) return;
        await VivoxService.Instance.InitializeAsync();
        vivoxInitialized = true;
        HookDeviceLists();
        VivoxService.Instance.AvailableInputDevicesChanged += OnAvailableDevicesChanged;
        VivoxService.Instance.AvailableOutputDevicesChanged += OnAvailableDevicesChanged;
    }

    /// <summary>Khởi động Vivox (chưa vào kênh nào) để trang Cài đặt > DEVICES liệt kê được micro / loa thật.</summary>
    public async Task InitDevicesAsync()
    {
        await InitVivoxAsync();
        await ApplyAudioDevicesAsync();
    }

    /// <summary>Âm lượng giọng người khác (loa) + mic của mình theo cài đặt.</summary>
    private void ApplyDeviceVolumes()
    {
        if (!vivoxInitialized) return;
        try
        {
            // Có tap: âm lượng áp ở VoiceFx (tránh nhân đôi); không có tap: áp lên bản trộn chung của Vivox
            VivoxService.Instance.SetOutputDeviceVolume(taps.Count > 0 ? 0 : GameSettings.ToVivoxVolume(GameSettings.VoiceVolume));
            VivoxService.Instance.SetInputDeviceVolume(GameSettings.ToVivoxVolume(GameSettings.MicVolume));
        }
        catch (Exception e) { Debug.LogWarning("[ProximityVoice] Volume: " + e.Message); }
    }

    /// <summary>Âm lượng riêng từng người (0..2, mặc định 1), lưu theo tài khoản người đó.</summary>
    public static float GetPlayerVolume(string playerId) =>
        string.IsNullOrEmpty(playerId) ? 1f : PlayerPrefs.GetFloat(PlayerVolumePrefix + playerId, 1f);

    public static void SetPlayerVolume(string playerId, float v)
    {
        if (string.IsNullOrEmpty(playerId)) return;
        PlayerPrefs.SetFloat(PlayerVolumePrefix + playerId, Mathf.Clamp(v, 0f, 2f));
        Instance?.RefreshTaps();
        if (Instance != null && Instance.participants.TryGetValue(playerId, out VivoxParticipant p) && p != null)
        {
            try { p.SetLocalVolume(GameSettings.ToVivoxVolume(v)); }
            catch (Exception e) { Debug.LogWarning("[ProximityVoice] Player volume: " + e.Message); }
        }
    }

    /// <summary>Người này đang có trong kênh voice (để hiện thanh chỉnh).</summary>
    public static bool HasParticipant(string playerId) =>
        Instance != null && !string.IsNullOrEmpty(playerId) && Instance.participants.ContainsKey(playerId);

    // ================================================================ Vào / rời kênh

    public async Task StartAsync(string channelName)
    {
        if (channel != null) await StopAsync();
        channel = channelName;
        joined = false;
        StatusText = "Voice: connecting...";
        try
        {
            await InitVivoxAsync();
            Subscribe(); // đăng ký sự kiện TRƯỚC khi login / join
            if (!VivoxService.Instance.IsLoggedIn)
                await VivoxService.Instance.LoginAsync(new LoginOptions { DisplayName = "Player" });
            await ApplyAudioDevicesAsync(); // micro / loa đã chọn trong Cài đặt
            if (channel != channelName) return; // đã rời trong lúc chờ

            var props = new Channel3DProperties(audibleDistance, conversationalDistance, fadeIntensity, AudioFadeModel.InverseByDistance);
            await VivoxService.Instance.JoinPositionalChannelAsync(channelName, ChatCapability.AudioOnly, props);
            // Hoàn tất khi sự kiện ChannelJoined tới
        }
        catch (Exception e)
        {
            Debug.LogWarning("[ProximityVoice] Không vào được voice: " + e.Message);
            StatusText = "Voice unavailable";
            channel = null;
        }
    }

    public async Task StopAsync()
    {
        string ch = channel;
        channel = null;
        joined = false;
        foreach (string id in new List<string>(taps.Keys)) DestroyTap(id);
        participants.Clear();
        StatusText = null;
        if (ch == null || !vivoxInitialized) return;
        try
        {
            if (VivoxService.Instance.IsLoggedIn)
            {
                await VivoxService.Instance.LeaveAllChannelsAsync();
                await VivoxService.Instance.LogoutAsync();
            }
        }
        catch (Exception e) { Debug.LogWarning("[ProximityVoice] Leave: " + e.Message); }
        if (muted)
        {
            muted = false;
            try { VivoxService.Instance.UnmuteInputDevice(); } catch { }
        }
    }

    private void Subscribe()
    {
        if (subscribed) return;
        VivoxService.Instance.ChannelJoined += OnChannelJoined;
        VivoxService.Instance.ChannelLeft += OnChannelLeft;
        VivoxService.Instance.ParticipantAddedToChannel += OnParticipantAdded;
        VivoxService.Instance.ParticipantRemovedFromChannel += OnParticipantRemoved;
        subscribed = true;
    }

    private void Unsubscribe()
    {
        if (!subscribed || !vivoxInitialized) return;
        VivoxService.Instance.ChannelJoined -= OnChannelJoined;
        VivoxService.Instance.ChannelLeft -= OnChannelLeft;
        VivoxService.Instance.ParticipantAddedToChannel -= OnParticipantAdded;
        VivoxService.Instance.ParticipantRemovedFromChannel -= OnParticipantRemoved;
        subscribed = false;
    }

    private void OnChannelJoined(string name)
    {
        if (name != channel) return;
        joined = true;
        StatusText = null;
        posTimer = 0f;
        ApplyDeviceVolumes();
    }

    private void OnChannelLeft(string name)
    {
        if (name != channel) return;
        joined = false;
    }

    private void OnParticipantAdded(VivoxParticipant p)
    {
        if (p.ChannelName != channel || p.IsSelf || string.IsNullOrEmpty(p.PlayerId)) return;
        participants[p.PlayerId] = p;
        CreateTap(p); // giọng người này qua AudioSource riêng: 3D theo capsule + cân âm lượng + méo tiếng
        float v = GetPlayerVolume(p.PlayerId);
        if (Mathf.Abs(v - 1f) > 0.001f)
        {
            try { p.SetLocalVolume(GameSettings.ToVivoxVolume(v)); } catch { }
        }
    }

    private void OnParticipantRemoved(VivoxParticipant p)
    {
        if (string.IsNullOrEmpty(p.PlayerId)) return;
        if (participants.TryGetValue(p.PlayerId, out VivoxParticipant cur) && cur == p) participants.Remove(p.PlayerId);
        DestroyTap(p.PlayerId);
    }

    // ================================================================ Participant tap (giọng từng người -> AudioSource Unity)

    private readonly Dictionary<string, (GameObject go, AudioSource src, VoiceFx fx)> taps = new Dictionary<string, (GameObject, AudioSource, VoiceFx)>();

    /// <summary>
    /// Tách giọng 1 người ra AudioSource riêng (Vivox im tiếng người đó trong bản trộn chung): đặt ở đầu capsule của họ (3D,
    /// cùng tầm nghe với kênh), qua VoiceFx (tự cân âm lượng + méo). Lỗi thì giữ cách nghe cũ (bản trộn chung của Vivox).
    /// </summary>
    private void CreateTap(VivoxParticipant p)
    {
        if (taps.ContainsKey(p.PlayerId)) return;
        GameObject go = null;
        try { go = p.CreateVivoxParticipantTap("Voice_" + p.PlayerId, true); }
        catch (Exception e) { Debug.LogWarning("[ProximityVoice] Tap: " + e.Message); }
        if (go == null) return;
        DontDestroyOnLoad(go); // đổi scene (xe tải <-> nhà) không mất giọng
        AudioSource src = go.GetComponent<AudioSource>();
        if (src != null)
        {
            src.spatialBlend = 1f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = conversationalDistance;
            src.maxDistance = audibleDistance;
            src.dopplerLevel = 0f;
            src.spread = 60f;
        }
        VoiceFx fx = go.AddComponent<VoiceFx>(); // thêm SAU tap -> xử lý âm thanh tap vừa đổ vào
        taps[p.PlayerId] = (go, src, fx);
        RefreshTaps();
        ApplyDeviceVolumes();
    }

    private void DestroyTap(string playerId)
    {
        if (!taps.TryGetValue(playerId, out var t)) return;
        taps.Remove(playerId);
        if (participants.TryGetValue(playerId, out VivoxParticipant p) && p != null)
        {
            try { p.DestroyVivoxParticipantTap(); } catch { }
        }
        if (t.go != null) Destroy(t.go);
    }

    /// <summary>Âm lượng (voice chat x riêng từng người) + kiểu méo theo cài đặt.</summary>
    private void RefreshTaps()
    {
        foreach (var kv in taps)
        {
            if (kv.Value.fx == null) continue;
            kv.Value.fx.gain = GameSettings.VoiceVolume * GetPlayerVolume(kv.Key);
            kv.Value.fx.mode = GameSettings.VoiceEffect;
        }
    }

    /// <summary>Đặt nguồn giọng vào đầu capsule người đó (người chết: ở xác / cái bánh).</summary>
    private void MoveTaps()
    {
        foreach (var kv in taps)
        {
            if (kv.Value.go == null) continue;
            foreach (NetPlayerAvatar a in NetPlayerAvatar.AllAvatars)
            {
                if (a == null || a.AuthId != kv.Key) continue;
                Transform corpse = a.IsDead ? a.CorpseTransform : null;
                kv.Value.go.transform.position = corpse != null ? corpse.position + Vector3.up * 0.3f : a.EyePosition;
                break;
            }
        }
    }

    // ================================================================ Mỗi frame

    private void Update()
    {
        if (!joined || channel == null) return;
        MoveTaps();

        Keyboard kb = Keyboard.current;
        if (kb != null && kb[muteKey].wasPressedThisFrame && !RebindRow.IsRebinding && CursorLockManager.IsLocked && !ChatSystem.Typing)
            SetMuted(!muted);

        // Vị trí "miệng + tai" = camera người chơi (góc nhìn thứ nhất)
        posTimer -= Time.unscaledDeltaTime;
        if (posTimer > 0f) return;
        posTimer = 0.1f;
        Camera cam = Camera.main;
        if (cam == null) return;
        try { VivoxService.Instance.Set3DPosition(cam.gameObject, channel); }
        catch (Exception e)
        {
            Debug.LogWarning("[ProximityVoice] Set3DPosition: " + e.Message);
            posTimer = 2f;
        }
    }

    public void SetMuted(bool value)
    {
        muted = value;
        try
        {
            if (muted) VivoxService.Instance.MuteInputDevice();
            else VivoxService.Instance.UnmuteInputDevice();
        }
        catch (Exception e) { Debug.LogWarning("[ProximityVoice] Mute: " + e.Message); }
    }
}
