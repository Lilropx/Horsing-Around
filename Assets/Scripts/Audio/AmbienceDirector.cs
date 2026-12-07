using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Âm thanh nền cho căn nhà ma (đặt 1 cái trong scene):
///  - Tiếng ù nền lặp (Audio/Ambience/Loops/Base) + tiếng lặp riêng theo chủ đề phòng người chơi đang đứng
///    (Audio/Ambience/Loops/&lt;Theme&gt;, vd. Loops/Bathroom = nước nhỏ giọt, Loops/Kitchen = tủ lạnh ù), crossfade khi đổi phòng.
///  - Tiếng động ngẫu nhiên phát 3D ở phòng LÂN CẬN (cách 1-2 phòng): gỗ kẽo kẹt (Creaks), bước chân đi ngang (Footsteps),
///    gõ / đập (Knocks), tiếng riêng của phòng (Ambience/Rooms/&lt;Theme&gt;). Sanity thấp: thì thầm sát tai (Whispers), dày hơn.
///  - Ở phòng an toàn thì thưa và nhẹ hơn.
/// Thư mục trống -> dùng âm tổng hợp thay thế. Danh sách thư mục: Assets/Resources/Audio/README.md.
/// </summary>
public class AmbienceDirector : MonoBehaviour
{
    [SerializeField] private LevelGenerator levelGenerator;

    [Header("Nền lặp")]
    [SerializeField, Range(0f, 1f)] private float baseLoopVolume = 0.35f;
    [SerializeField, Range(0f, 1f)] private float roomLoopVolume = 0.45f;
    [SerializeField] private float crossfadeTime = 2f;

    [Header("Tiếng động ngẫu nhiên")]
    [Tooltip("Khoảng cách giữa 2 tiếng (giây), ở sanity đầy")]
    [SerializeField] private Vector2 interval = new Vector2(9f, 22f);
    [Tooltip("Sanity cạn thì khoảng cách nhân hệ số này (nhỏ = dày hơn)")]
    [SerializeField, Range(0.1f, 1f)] private float lowSanityIntervalScale = 0.4f;
    [SerializeField, Range(0f, 1f)] private float oneShotVolume = 0.8f;
    [Tooltip("Dưới mức sanity này mới có thì thầm")]
    [SerializeField, Range(0f, 1f)] private float whisperSanity = 0.5f;
    [SerializeField] private float safeRoomIntervalScale = 2.5f;

    private AudioSource baseLoop, roomLoopA, roomLoopB;
    private bool useA = true;
    private RoomModule.RoomTheme? currentTheme;
    private Transform player;
    private SanitySystem sanity;
    private float timer;
    private bool ready;

    private void OnEnable()
    {
        if (levelGenerator == null) levelGenerator = FindFirstObjectByType<LevelGenerator>();
        if (levelGenerator != null) levelGenerator.Generated += OnGenerated;
    }

    private void OnDisable()
    {
        if (levelGenerator != null) levelGenerator.Generated -= OnGenerated;
    }

    private void Start()
    {
        baseLoop = Make2D("BaseLoop", true);
        roomLoopA = Make2D("RoomLoopA", true);
        roomLoopB = Make2D("RoomLoopB", true);
        baseLoop.clip = AudioLibrary.Pick("Ambience/Loops/Base", ProceduralAudio.Drone);
        baseLoop.volume = baseLoopVolume;
        baseLoop.Play();
        timer = Random.Range(interval.x, interval.y) * 0.5f;
        if (levelGenerator != null && levelGenerator.Rooms.Count > 0) ready = true;
    }

    private void OnGenerated(LevelGenerator gen)
    {
        if (!Application.isPlaying) return;
        ready = true;
        currentTheme = null;
    }

    private AudioSource Make2D(string n, bool loop)
    {
        var go = new GameObject(n);
        go.transform.SetParent(transform, false);
        var s = go.AddComponent<AudioSource>();
        s.loop = loop;
        s.spatialBlend = 0f;
        s.playOnAwake = false;
        s.volume = 0f;
        return s;
    }

    private void Update()
    {
        if (!ready || levelGenerator == null) return;
        if (player == null)
        {
            PlayerMotor m = FindFirstObjectByType<PlayerMotor>();
            if (m == null) return;
            player = m.transform;
            sanity = m.GetComponent<SanitySystem>();
        }

        RoomModule room = RoomGraph.RoomAt(levelGenerator.Rooms, player.position);
        if (room != null && room.Theme != currentTheme) SwitchRoomLoop(room.Theme);

        bool safe = SafeRoom.Contains(player.position);
        float s01 = sanity != null ? sanity.Normalized : 1f;
        float scale = Mathf.Lerp(lowSanityIntervalScale, 1f, s01) * (safe ? safeRoomIntervalScale : 1f);
        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = Random.Range(interval.x, interval.y) * scale;
        PlayRandomEvent(room, s01, safe);
    }

    private void SwitchRoomLoop(RoomModule.RoomTheme theme)
    {
        currentTheme = theme;
        AudioSource from = useA ? roomLoopA : roomLoopB;
        AudioSource to = useA ? roomLoopB : roomLoopA;
        useA = !useA;

        string folder = "Ambience/Loops/" + theme;
        AudioClip clip = AudioLibrary.Has(folder) ? AudioLibrary.Pick(folder) : null;
        StopAllCoroutines();
        StartCoroutine(Fade(from, 0f));
        if (clip != null)
        {
            to.clip = clip;
            to.Play();
            StartCoroutine(Fade(to, roomLoopVolume));
        }
    }

    private IEnumerator Fade(AudioSource s, float target)
    {
        float start = s.volume;
        for (float t = 0f; t < crossfadeTime; t += Time.deltaTime)
        {
            s.volume = Mathf.Lerp(start, target, t / crossfadeTime);
            yield return null;
        }
        s.volume = target;
        if (target <= 0f) s.Stop();
    }

    // ================================================================ Tiếng động ngẫu nhiên

    private void PlayRandomEvent(RoomModule playerRoom, float sanity01, bool safe)
    {
        float r = Random.value;
        if (!safe && sanity01 < whisperSanity && r < 0.2f)
        {
            // Thì thầm sát tai (trái / phải / sau lưng)
            Vector3 p = player.position + Vector3.up * 1.6f + Quaternion.Euler(0f, Random.Range(90f, 270f), 0f) * player.forward * 1.2f;
            AudioLibrary.PlayAt("Ambience/Whispers", p, oneShotVolume * 0.7f, 6f, ProceduralAudio.Whisper, 0.12f);
            return;
        }

        Vector3 pos = NearbyRoomPoint(playerRoom, out RoomModule srcRoom);
        if (r < 0.5f)
            AudioLibrary.PlayAt("Ambience/Creaks", pos, oneShotVolume, 22f, ProceduralAudio.Creak, 0.2f);
        else if (r < 0.7f && !safe)
            StartCoroutine(FootstepsPassing(pos));
        else if (r < 0.82f && !safe)
            AudioLibrary.PlayAt("Ambience/Knocks", pos, oneShotVolume, 25f, ProceduralAudio.Knock, 0.1f);
        else
        {
            string folder = srcRoom != null ? "Ambience/Rooms/" + srcRoom.Theme : "Ambience/Creaks";
            if (AudioLibrary.Has(folder)) AudioLibrary.PlayAt(folder, pos, oneShotVolume, 20f);
            else if (srcRoom != null && srcRoom.Theme == RoomModule.RoomTheme.Bathroom)
                AudioLibrary.PlayAt("Ambience/Rooms/Bathroom", pos, oneShotVolume * 0.6f, 14f, ProceduralAudio.Drip, 0.15f);
            else AudioLibrary.PlayAt("Ambience/Creaks", pos, oneShotVolume, 22f, ProceduralAudio.Creak, 0.2f);
        }
    }

    /// <summary>Vài bước chân đi ngang qua phòng bên cạnh.</summary>
    private IEnumerator FootstepsPassing(Vector3 start)
    {
        Vector3 dir = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward;
        int steps = Random.Range(3, 7);
        for (int i = 0; i < steps; i++)
        {
            AudioLibrary.PlayAt("Ambience/Footsteps", start + dir * (i * 0.7f), oneShotVolume * 0.8f, 18f, ProceduralAudio.Footstep, 0.1f);
            yield return new WaitForSeconds(Random.Range(0.45f, 0.6f));
        }
    }

    /// <summary>Điểm trong phòng cách người chơi 1-2 phòng (không có thì quanh người chơi 5-9m).</summary>
    private Vector3 NearbyRoomPoint(RoomModule playerRoom, out RoomModule room)
    {
        room = null;
        if (playerRoom != null)
        {
            var near = new List<RoomModule>();
            foreach (KeyValuePair<RoomModule, int> kv in RoomGraph.Distances(playerRoom))
            {
                if (kv.Value >= 1 && kv.Value <= 2 && kv.Key != null) near.Add(kv.Key);
            }
            if (near.Count > 0)
            {
                room = near[Random.Range(0, near.Count)];
                Vector3 size = room.Size;
                Vector3 local = new Vector3(Random.Range(-0.35f, 0.35f) * size.x, 1.2f, Random.Range(-0.35f, 0.35f) * size.z);
                return room.transform.TransformPoint(local);
            }
        }
        return player.position + Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * Vector3.forward * Random.Range(5f, 9f) + Vector3.up;
    }
}
