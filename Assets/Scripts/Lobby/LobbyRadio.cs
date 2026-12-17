using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Radio trên bàn làm việc trong xe tải.
///  - Nhạc: thả file vào Assets/Resources/Audio/Radio (mp3 / ogg / wav), phát theo thứ tự tên file, hết bài tự sang bài sau.
///    Thư mục trống thì phát giai điệu tổng hợp.
///  - Nhìn vào thân radio + [E]: tạm dừng / phát tiếp (giữ nguyên chỗ đang nghe).
///  - Nhìn vào radio (thân hoặc 2 nút) + [Q]: bài sau.
///  - 2 nút trên nóc: ◀◀ bài trước, ▶▶ bài sau (mỗi nút là một Interactable riêng, dựng lúc chạy).
/// File nhạc không qua SfxProcessor (giữ nguyên chất lượng, stereo, dài bao nhiêu cũng được).
/// </summary>
public class LobbyRadio : Interactable
{
    /// <summary>Radio của xe tải đang mở (NetWorld gửi / nhận trạng thái).</summary>
    public static LobbyRadio Instance { get; private set; }

    // Online: HOST giữ trạng thái gốc (bài nào, đang ở giây thứ mấy, tạm dừng không) và phát cho mọi client khi đổi
    // + định kỳ (để không lệch). Client bấm nút -> nhờ host; client không tự sang bài.
    private float syncTimer;
    private bool waitingForHost;
    private static bool ClientSide => NetWorld.IsClient;

    public const string Folder = "Audio/Radio";

    [Header("Điều khiển")]
    [Tooltip("Phím chuyển bài sau khi đang nhìn vào radio")]
    [SerializeField] private Key skipKey = Key.Q;

    private AudioSource source;
    private readonly List<AudioClip> tracks = new List<AudioClip>();
    private int index;
    private bool paused;
    private int lastLookFrame = -10; // frame gần nhất người chơi nhìn vào radio (hoặc nút của nó)

    private void Awake() => Instance = this;

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        source = gameObject.AddComponent<AudioSource>();
        source.loop = false;
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.maxDistance = 9f;
        source.volume = 0.35f;

        AudioClip[] found = Resources.LoadAll<AudioClip>(Folder);
        System.Array.Sort(found, (a, b) => string.CompareOrdinal(a.name, b.name));
        tracks.AddRange(found);
        if (tracks.Count == 0)
        {
            tracks.Add(Tune());
            source.loop = true; // chỉ có giai điệu tổng hợp: lặp
        }
        index = tracks.Count > 1 ? Random.Range(0, tracks.Count) : 0; // mỗi lần lên xe nghe bài khác

        BuildButtons();
        if (ClientSide) { waitingForHost = true; return; } // client: chờ host báo bài + vị trí rồi mới phát
        PlayTrack(index, announce: false);
    }

    private void Update()
    {
        // Nhấn Q khi đang nhìn vào radio -> bài sau.
        // OnLook() được gọi mỗi frame người chơi ngắm vào radio, nên dùng nó để biết "đang nhìn".
        // Cho phép lệch 1 frame vì thứ tự Update giữa các script không cố định.
        if (Keyboard.current != null && !ChatSystem.Typing
            && Keyboard.current[skipKey].wasPressedThisFrame
            && Time.frameCount - lastLookFrame <= 1)
            Skip(1);

        // Host: nhắc trạng thái mỗi 5 giây (client lệch > 0.35 s thì tua lại cho khớp)
        if (NetWorld.IsHost && (syncTimer -= Time.unscaledDeltaTime) <= 0f) { syncTimer = 5f; BroadcastState(); }
        if (ClientSide) return; // client không tự sang bài: host báo

        // Hết bài -> sang bài sau (không tính lúc đang tạm dừng)
        if (!paused && source != null && !source.loop && !source.isPlaying && source.clip != null
            && source.clip.loadState == AudioDataLoadState.Loaded)
            PlayTrack(index + 1, announce: false);
    }

    private string TrackName => tracks.Count > 0 && tracks[index] != null ? tracks[index].name : "Static";

    public override string OnLook()
    {
        NotifyLooked();
        return (paused ? "[E] Play radio" : "[E] Pause radio") + "  [Q] Next track"
             + $"\n<size=80%>Track {index + 1}/{tracks.Count}: {TrackName}</size>";
    }

    /// <summary>RadioButton gọi hàm này để phím Q cũng hoạt động khi đang nhìn vào nút.</summary>
    public void NotifyLooked() => lastLookFrame = Time.frameCount;

    protected override void Interact()
    {
        Click();
        if (ClientSide) { NetWorld.RequestRadio(0); return; }
        SetPaused(!paused);
    }

    // ================================================================ Điều khiển

    public void SetPaused(bool value)
    {
        paused = value;
        if (source == null) return;
        if (paused) source.Pause();
        else source.UnPause();
        if (!paused && !source.isPlaying) source.Play();
        BroadcastState();
    }

    public void Skip(int dir)
    {
        Click();
        if (ClientSide) { NetWorld.RequestRadio(dir); return; }
        PlayTrack(index + dir, announce: true);
    }

    // ================================================================ Online

    /// <summary>Host: client vừa bấm radio (0 = phát / tạm dừng, &gt;0 bài sau, &lt;0 bài trước).</summary>
    public void HostAction(int action)
    {
        if (action == 0) SetPaused(!paused);
        else PlayTrack(index + (action > 0 ? 1 : -1), announce: true);
    }

    private void BroadcastState()
    {
        if (source != null && NetWorld.IsHost) NetWorld.SendRadioState(index, paused, source.time);
    }

    /// <summary>Host: người mới vào xe tải nhận ngay bài đang phát.</summary>
    public void SendStateTo(ulong client)
    {
        if (source != null) NetWorld.SendRadioState(index, paused, source.time, client);
    }

    /// <summary>Client: áp trạng thái host gửi (đổi bài, tạm dừng, tua cho khớp vị trí).</summary>
    public void ApplyNet(int newIndex, bool newPaused, float time)
    {
        if (source == null || tracks.Count == 0) return;
        newIndex = ((newIndex % tracks.Count) + tracks.Count) % tracks.Count;
        bool changed = newIndex != index || source.clip != tracks[newIndex];
        if (changed)
        {
            index = newIndex;
            source.clip = tracks[index];
            if (!waitingForHost && ScreenOverlay.Instance != null) ScreenOverlay.Instance.Toast($"Radio: {TrackName}", 2f);
        }
        waitingForHost = false;
        paused = newPaused;
        float len = source.clip != null ? source.clip.length : 0f;
        float t = len > 0f ? Mathf.Repeat(time, len) : 0f;
        if (changed || Mathf.Abs(source.time - t) > 0.35f) source.time = t;
        if (paused) { if (source.isPlaying) source.Pause(); }
        else if (!source.isPlaying) source.Play();
    }

    private void PlayTrack(int i, bool announce)
    {
        if (tracks.Count == 0 || source == null) return;
        index = ((i % tracks.Count) + tracks.Count) % tracks.Count;
        source.clip = tracks[index];
        paused = false;
        source.Play();
        if (announce && ScreenOverlay.Instance != null) ScreenOverlay.Instance.Toast($"Radio: {TrackName}", 2f);
        BroadcastState();
    }

    private void Click() => NetSfx.Player(PlayerSfx.LightSwitch, transform.position, 0.6f, 6f);

    // ================================================================ Nút trên nóc

    private void BuildButtons()
    {
        Material mat = null;
        Transform dial = transform.Find("Dial");
        if (dial != null && dial.TryGetComponent(out Renderer dr)) mat = dr.sharedMaterial;
        MakeButton("Btn_Prev", new Vector3(0.03f, 0.215f, -0.02f), -1, mat);
        MakeButton("Btn_Next", new Vector3(0.12f, 0.215f, -0.02f), 1, mat);
    }

    private void MakeButton(string name, Vector3 localPos, int dir, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.layer = gameObject.layer;
        go.transform.SetParent(transform, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = new Vector3(0.06f, 0.03f, 0.05f);
        if (mat != null) go.GetComponent<Renderer>().sharedMaterial = mat;
        // Collider to hơn nút một chút cho dễ nhắm
        var col = go.GetComponent<BoxCollider>();
        col.size = new Vector3(1.3f, 2.2f, 1.4f);
        col.center = new Vector3(0f, 0.6f, 0f);
        go.AddComponent<RadioButton>().Init(this, dir);
    }

    /// <summary>Giai điệu lo-fi đơn giản lặp 8 giây (khi chưa có file nhạc).</summary>
    private static AudioClip Tune()
    {
        const int rate = 22050;
        int n = rate * 8;
        var data = new float[n];
        float[] chords = { 220f, 174.6f, 196f, 164.8f }; // A - F - G - E
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            int bar = (int)(t / 2f) % 4;
            float root = chords[bar];
            float beat = t % 0.5f;
            float env = Mathf.Exp(-beat * 6f);
            int step = (int)(t / 0.25f) % 4;
            float note = root * (step == 0 ? 1f : step == 1 ? 1.26f : step == 2 ? 1.5f : 2f);
            float s = Mathf.Sin(2f * Mathf.PI * note * t) * 0.18f * env
                    + Mathf.Sin(2f * Mathf.PI * root * 0.5f * t) * 0.12f
                    + (Mathf.PerlinNoise(t * 900f, 0f) - 0.5f) * 0.02f; // tiếng rè radio
            data[i] = s;
        }
        AudioClip clip = AudioClip.Create("Radio Static Tune", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}

/// <summary>Nút ◀◀ / ▶▶ trên nóc radio.</summary>
public class RadioButton : Interactable
{
    private LobbyRadio radio;
    private int dir;

    public void Init(LobbyRadio r, int direction)
    {
        radio = r;
        dir = direction;
    }

    public override string OnLook()
    {
        if (radio != null) radio.NotifyLooked(); // nhìn vào nút thì phím Q cũng có tác dụng
        return dir < 0 ? "[E] Previous track" : "[E] Next track";
    }

    protected override void Interact() => radio?.Skip(dir);
}
