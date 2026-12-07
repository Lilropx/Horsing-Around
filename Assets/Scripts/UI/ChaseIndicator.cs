using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Cảnh báo quái đe doạ bằng một ĐỢT NHIỄU MÀN HÌNH NGẮN, NHẸ (kiểu TV mất sóng chớp qua) — không chữ, không vòng ngắm.
/// Đợt nhiễu chỉ bật lên trong khoảnh khắc:
///  - một con quái VỪA bắt đầu đe doạ (ThreatLevel >= threshold), hoặc
///  - mức nguy hiểm TĂNG VỌT (vd. lần theo -> rượt đuổi, quái lao tới gần).
/// Trong đợt nhiễu: hạt nhiễu mờ cả màn hình + dày hơn ở mép phía con quái (trên = trước mặt, dưới = sau lưng),
/// vài vạch xé hình, tiếng rè ngắn. Hết đợt thì màn hình trong lại; lúc bị đuổi chỉ còn tiếng tim đập.
/// CrosshairUI tự gắn component này lên Player nếu chưa có.
/// </summary>
public class ChaseIndicator : MonoBehaviour
{
    [Header("Điều kiện")]
    [Tooltip("Chỉ tính quái có ThreatLevel >= mức này (0.5 = đang lần theo, 1 = rượt đuổi)")]
    [SerializeField, Range(0f, 1f)] private float threshold = 0.5f;
    [Tooltip("Quái xa hơn khoảng này (m) thì hiệu ứng yếu nhất")]
    [SerializeField] private float maxDistance = 22f;
    [SerializeField] private float fadeIn = 4f;
    [SerializeField] private float fadeOut = 1.2f;

    [Header("Đợt nhiễu")]
    [Tooltip("Thời lượng 1 đợt nhiễu (giây)")]
    [SerializeField] private float burstDuration = 0.8f;
    [Tooltip("Mức nguy hiểm phải tăng thêm bao nhiêu (so với đợt trước) mới nhiễu lại")]
    [SerializeField, Range(0.1f, 1f)] private float escalateStep = 0.3f;
    [Tooltip("Không còn quái đe doạ trong bấy lâu thì coi như đã thoát (lần sau bị phát hiện sẽ nhiễu lại)")]
    [SerializeField] private float lostAfter = 2.5f;
    [Tooltip("Khoảng cách tối thiểu giữa 2 đợt nhiễu")]
    [SerializeField] private float minInterval = 3f;

    [Header("Độ đậm (lúc mạnh nhất của đợt)")]
    [SerializeField, Range(0f, 1f)] private float staticMax = 0.07f;
    [Tooltip("Độ đậm nhiễu ở mép phía con quái")]
    [SerializeField, Range(0f, 1f)] private float edgeMax = 0.18f;
    [SerializeField, Range(0f, 1f)] private float scanlineMax = 0.08f;
    [Tooltip("Số khung hình nhiễu mỗi giây")]
    [SerializeField] private float noiseFps = 30f;
    [SerializeField] private Color tint = new Color(0.85f, 0.88f, 0.9f, 1f);

    [Header("Thử nghiệm (Play mode)")]
    [Tooltip("> 0: giả lập một con quái đe doạ ở hướng debugAngle (độ, 0 = trước mặt) để chỉnh hiệu ứng")]
    [SerializeField, Range(0f, 1f)] private float debugThreat;
    [SerializeField, Range(-180f, 180f)] private float debugAngle = -60f;

    [Header("Âm thanh")]
    [SerializeField] private Vector2 bpm = new Vector2(75f, 160f);
    [SerializeField] private bool heartbeatSound = true;
    [SerializeField, Range(0f, 1f)] private float heartbeatVolume = 0.8f;
    [SerializeField] private bool staticSound = true;
    [SerializeField, Range(0f, 1f)] private float staticVolume = 0.18f;

    private const int NoiseW = 320, NoiseH = 180, Frames = 4;

    private PlayerHealth health;
    private Camera cam;
    private GameObject root;
    private RawImage full, edge, scan;
    private readonly List<Image> tears = new List<Image>();
    private readonly float[] tearLife = new float[3];
    private Texture2D[] fullFrames, edgeFrames;
    private int frame;
    private float frameTimer;
    private AudioSource beatSource, hissSource;
    private static AudioClip beatClip, hissClip;

    /// <summary>Tiếng tim đập (tổng hợp, dùng chung cho cảnh chết).</summary>
    public static AudioClip HeartbeatClip() => beatClip != null ? beatClip : beatClip = MakeHeartbeat();

    private float level;          // mức đe doạ 0..1 sau khi làm mượt (tim đập)
    private float beatPhase;      // 0..1
    private bool beatPlayed;
    private float edgeAngle;      // góc mép nhiễu (làm mượt)
    private float burstT = -1f;   // thời gian đã trôi trong đợt nhiễu (< 0 = không nhiễu)
    private float burstPower;     // độ mạnh đợt hiện tại 0..1
    private float flick = 1f;     // nhấp nháy trong đợt
    private float glitch;         // = độ hiện của đợt nhiễu (dùng cho vạch xé hình)
    private bool engaged;         // đang bị đe doạ (đã nhiễu báo rồi)
    private float lastBurstLevel, lostTimer, lastBurstTime = -99f;

    /// <summary>Mức cảnh báo hiện tại 0..1 (cho script khác: nhạc, rung camera...).</summary>
    public float Level => level;

    /// <summary>Bật một đợt nhiễu ngay (script khác gọi được, vd. jump scare).</summary>
    public void Burst(float power = 1f)
    {
        burstT = 0f;
        burstPower = Mathf.Clamp01(power);
        lastBurstTime = Time.time;
    }

    private void Awake()
    {
        health = GetComponent<PlayerHealth>();
    }

    private void Start()
    {
        Build();
        if (heartbeatSound)
        {
            beatSource = gameObject.AddComponent<AudioSource>();
            beatSource.playOnAwake = false;
            beatSource.spatialBlend = 0f;
            beatSource.clip = HeartbeatClip();
        }
        if (staticSound)
        {
            hissSource = gameObject.AddComponent<AudioSource>();
            hissSource.playOnAwake = false;
            hissSource.spatialBlend = 0f;
            hissSource.loop = true;
            hissSource.volume = 0f;
            hissSource.clip = hissClip != null ? hissClip : hissClip = MakeHiss();
        }
    }

    private void OnDestroy()
    {
        if (root != null) Destroy(root);
        DestroyFrames(fullFrames);
        DestroyFrames(edgeFrames);
    }

    private void Update()
    {
        if (root == null) return;
        if (cam == null) cam = Camera.main;
        float dt = Time.deltaTime;

        // Quái đe doạ mạnh nhất (cường độ + hướng)
        float target = 0f;
        float? angle = null;
        bool dead = health != null && health.IsDead;
        if (!dead)
        {
            // Online (client): quái chạy ở host - đọc mức đe doạ từ bóng quái đang nhắm mình
            ulong me = NetWorld.LocalClientId;
            foreach (NetMonsterProxy px in NetMonsterProxy.All)
            {
                if (px == null || px.IsServer) continue;
                float t = px.ThreatFor(me);
                if (t < threshold) continue;
                Vector3 d = px.transform.position - transform.position;
                d.y = 0f;
                float k = t * Mathf.Lerp(0.35f, 1f, 1f - Mathf.Clamp01(d.magnitude / maxDistance));
                if (k <= target) continue;
                target = k;
                angle = cam != null ? AngleTo(px.transform.position) : (float?)null;
            }

            foreach (MonsterBase m in MonsterBase.All)
            {
                if (m == null || !m.isActiveAndEnabled) continue;
                if (m.Target != null && !m.Target.IsLocal) continue; // đang đuổi người khác (co-op)
                float t = m.ThreatLevel;
                if (t < threshold) continue;
                Vector3 d = m.transform.position - transform.position;
                d.y = 0f;
                float near = 1f - Mathf.Clamp01(d.magnitude / maxDistance);
                float k = t * Mathf.Lerp(0.35f, 1f, near);
                if (k <= target) continue;
                target = k;
                angle = cam != null ? AngleTo(m.transform.position) : (float?)null;
            }
            if (debugThreat > target)
            {
                target = debugThreat;
                angle = debugAngle;
            }
        }

        level = Mathf.MoveTowards(level, target, (target > level ? fadeIn : fadeOut) * dt);
        if (angle.HasValue) edgeAngle = burstT < 0f ? angle.Value : Mathf.LerpAngle(edgeAngle, angle.Value, dt * 6f);

        // ---- Khi nào nhiễu: vừa bị phát hiện, hoặc nguy hiểm tăng vọt
        if (target > 0f)
        {
            lostTimer = 0f;
            bool canBurst = Time.time - lastBurstTime >= minInterval;
            if (!engaged)
            {
                engaged = true;
                lastBurstLevel = target;
                Burst(Mathf.Lerp(0.6f, 1f, target));
            }
            else if (canBurst && target >= lastBurstLevel + escalateStep)
            {
                lastBurstLevel = target;
                Burst(Mathf.Lerp(0.6f, 1f, target));
            }
            lastBurstLevel = Mathf.Min(lastBurstLevel, Mathf.Max(target, lastBurstLevel - dt * 0.1f)); // quái lùi xa -> lần áp sát sau lại nhiễu
        }
        else if (engaged && (lostTimer += dt) >= lostAfter)
        {
            engaged = false;
            lastBurstLevel = 0f;
        }

        // Nhịp tim (âm thanh) suốt lúc bị đe doạ
        float rate = Mathf.Lerp(bpm.x, bpm.y, level) / 60f;
        beatPhase += rate * dt;
        if (beatPhase >= 1f) { beatPhase -= 1f; beatPlayed = false; }
        if (!beatPlayed && level > 0.02f)
        {
            beatPlayed = true;
            if (beatSource != null) beatSource.PlayOneShot(beatSource.clip, heartbeatVolume * Mathf.Clamp01(level * 1.4f));
        }

        // ---- Đường bao đợt nhiễu: bật nhanh, tắt dần
        float vis = 0f;
        if (burstT >= 0f)
        {
            burstT += dt;
            float p = burstT / Mathf.Max(0.05f, burstDuration);
            if (p >= 1f) burstT = -1f;
            else vis = burstPower * Mathf.Clamp01(p / 0.1f) * (1f - p) * (1f - p);
        }
        glitch = vis;

        if (hissSource != null)
        {
            hissSource.volume = staticVolume * vis * flick;
            if (vis > 0.001f && !hissSource.isPlaying) hissSource.Play();
            else if (vis <= 0.001f && hissSource.isPlaying) hissSource.Stop();
        }

        bool show = vis > 0.005f;
        root.SetActive(show);
        if (!show) return;

        // Đổi khung nhiễu + dịch UV ngẫu nhiên -> hạt nhiễu "sôi"; nhấp nháy mạnh/yếu như mất sóng
        frameTimer -= dt;
        if (frameTimer <= 0f)
        {
            frameTimer = 1f / Mathf.Max(1f, noiseFps);
            frame = (frame + 1) % Frames;
            full.texture = fullFrames[frame];
            edge.texture = edgeFrames[(frame + 2) % Frames];
            full.uvRect = new Rect(Random.value, Random.value, 1f, 1f);
            edge.uvRect = new Rect(Random.value * 0.2f, Random.value, 1f, 1f);
            flick = Random.value < 0.25f ? Random.Range(0.3f, 0.6f) : Random.Range(0.85f, 1f);
        }

        float a = vis * flick;
        full.color = WithAlpha(tint, staticMax * a);
        // Mép nhiễu phía con quái (texture đậm ở mép phải -> xoay về hướng quái; 0 = trước mặt -> mép trên)
        edge.color = WithAlpha(tint, edgeMax * a);
        edge.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 90f - edgeAngle);
        scan.color = WithAlpha(Color.black, scanlineMax * a);
        scan.uvRect = new Rect(0f, Time.unscaledTime * 0.6f % 1f, 1f, 1080f / 4f);
        UpdateTears(dt);
    }


    private float AngleTo(Vector3 worldPos)
    {
        Vector3 local = cam.transform.InverseTransformDirection(worldPos - cam.transform.position);
        return Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg; // 0 = trước mặt, 90 = bên phải
    }

    private void UpdateTears(float dt)
    {
        for (int i = 0; i < tears.Count; i++)
        {
            Image t = tears[i];
            tearLife[i] -= dt;
            if (tearLife[i] <= 0f)
            {
                // Sinh vạch mới với xác suất theo mức nguy hiểm
                if (Random.value < glitch * dt * 10f)
                {
                    tearLife[i] = Random.Range(0.05f, 0.22f);
                    var rt = t.rectTransform;
                    rt.anchoredPosition = new Vector2(Random.Range(-40f, 40f), Random.Range(-540f, 540f));
                    rt.sizeDelta = new Vector2(2200f, Random.Range(2f, 6f + 8f * glitch));
                    t.color = WithAlpha(Random.value < 0.6f ? tint : Color.black, Random.Range(0.06f, 0.18f) * Mathf.Clamp01(glitch * 1.5f));
                    t.enabled = true;
                }
                else t.enabled = false;
            }
            else
            {
                // Vạch trôi dọc màn hình, đôi khi giật ngang
                var rt = t.rectTransform;
                rt.anchoredPosition += new Vector2(Random.Range(-25f, 25f) * glitch, -dt * 900f);
            }
        }
    }

    /// <summary>Đường cong nhịp tim: đỉnh lớn ở 0, đỉnh nhỏ ở 0.22.</summary>
    private static float Beat(float p)
    {
        float a = Mathf.Exp(-p * 18f);
        float b = 0.6f * Mathf.Exp(-Mathf.Abs(p - 0.22f) * 22f);
        return Mathf.Clamp01(a + b);
    }

    private static Color WithAlpha(Color c, float a)
    {
        c.a = a;
        return c;
    }

    // ================================================================ Dựng UI

    private void Build()
    {
        root = new GameObject("ChaseIndicator", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        var canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 45; // dưới tâm ngắm (50)
        var scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        fullFrames = MakeNoiseFrames(false);
        edgeFrames = MakeNoiseFrames(true);

        full = Raw("Static", fullFrames[0]);
        Stretch(full.rectTransform);

        // Hình vuông lớn hơn màn hình để khi xoay không lộ góc
        edge = Raw("EdgeStatic", edgeFrames[0]);
        var ert = edge.rectTransform;
        ert.anchorMin = ert.anchorMax = new Vector2(0.5f, 0.5f);
        ert.sizeDelta = new Vector2(2300f, 2300f);

        scan = Raw("Scanlines", MakeScanlineTexture());
        Stretch(scan.rectTransform);

        for (int i = 0; i < tearLife.Length; i++)
        {
            var go = new GameObject("Tear", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(root.transform, false);
            var img = go.GetComponent<Image>();
            img.raycastTarget = false;
            img.enabled = false;
            ((RectTransform)go.transform).anchorMin = ((RectTransform)go.transform).anchorMax = new Vector2(0.5f, 0.5f);
            tears.Add(img);
        }
        root.SetActive(false);
    }

    private RawImage Raw(string name, Texture tex)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(RawImage));
        go.transform.SetParent(root.transform, false);
        var img = go.GetComponent<RawImage>();
        img.texture = tex;
        img.raycastTarget = false;
        return img;
    }

    private static void Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }

    /// <summary>
    /// Các khung hạt nhiễu xám. edge = true: alpha đậm ở mép phải, nhạt dần về giữa (xoay ảnh để chỉ hướng),
    /// có vệt ngang (dòng quét lệch) cho giống mất sóng.
    /// </summary>
    private static Texture2D[] MakeNoiseFrames(bool edgeMask)
    {
        var frames = new Texture2D[Frames];
        var px = new Color32[NoiseW * NoiseH];
        for (int f = 0; f < Frames; f++)
        {
            for (int y = 0; y < NoiseH; y++)
            {
                float lineBoost = Random.value < 0.06f ? Random.Range(0.3f, 0.7f) : 0f; // dòng sáng lệch
                for (int x = 0; x < NoiseW; x++)
                {
                    float v = Mathf.Clamp01(Random.value * Random.value * 1.6f + lineBoost * Random.value);
                    float alpha = 1f;
                    if (edgeMask)
                    {
                        float u = (float)x / (NoiseW - 1);
                        float m = Mathf.Clamp01((u - 0.56f) / 0.2f); // tâm ảnh = tâm màn hình; mép trên/dưới (u≈0.73) đã gần đậm hết
                        alpha = m * m * (3f - 2f * m) * (0.7f + 0.3f * Random.value);
                    }
                    else alpha = 0.55f + 0.45f * Random.value;
                    byte b = (byte)(v * 255f);
                    px[y * NoiseW + x] = new Color32(b, b, b, (byte)(alpha * 255f));
                }
            }
            var tex = new Texture2D(NoiseW, NoiseH, TextureFormat.RGBA32, false)
            {
                name = edgeMask ? "EdgeStatic" : "Static",
                filterMode = FilterMode.Point,
                wrapMode = edgeMask ? TextureWrapMode.Clamp : TextureWrapMode.Repeat,
            };
            if (edgeMask) tex.wrapModeV = TextureWrapMode.Repeat;
            tex.SetPixels32(px);
            tex.Apply(false, true);
            frames[f] = tex;
        }
        return frames;
    }

    private static Texture2D MakeScanlineTexture()
    {
        var tex = new Texture2D(1, 4, TextureFormat.RGBA32, false)
        {
            name = "Scanlines",
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Repeat,
        };
        tex.SetPixels32(new[]
        {
            new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 90),
            new Color32(255, 255, 255, 0), new Color32(255, 255, 255, 0),
        });
        tex.Apply(false, true);
        return tex;
    }

    private static void DestroyFrames(Texture2D[] frames)
    {
        if (frames == null) return;
        foreach (Texture2D t in frames) if (t != null) Destroy(t);
    }

    // ================================================================ Âm thanh tổng hợp

    /// <summary>Tổng hợp tiếng "thình thịch": hai xung sin trầm tắt nhanh.</summary>
    private static AudioClip MakeHeartbeat()
    {
        const int rate = 44100;
        int n = (int)(rate * 0.45f);
        var data = new float[n];
        void Thump(float start, float amp, float freq)
        {
            int s0 = (int)(start * rate);
            for (int i = s0; i < n; i++)
            {
                float t = (i - s0) / (float)rate;
                float env = Mathf.Exp(-t * 28f) * Mathf.Clamp01(t * 400f);
                data[i] += amp * env * Mathf.Sin(2f * Mathf.PI * freq * t * (1f - t * 1.5f));
            }
        }
        Thump(0f, 0.9f, 58f);
        Thump(0.16f, 0.6f, 50f);
        AudioClip clip = AudioClip.Create("Heartbeat", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    /// <summary>Tiếng rè TV mất sóng: nhiễu trắng lọc nhẹ + lách tách, lặp liền mạch 2 giây.</summary>
    private static AudioClip MakeHiss()
    {
        const int rate = 44100;
        int n = rate * 2;
        var data = new float[n];
        var rng = new System.Random(7);
        float lp = 0f;
        for (int i = 0; i < n; i++)
        {
            float w = (float)(rng.NextDouble() * 2.0 - 1.0);
            lp += (w - lp) * 0.55f;                       // bớt chói
            float crackle = rng.NextDouble() < 0.0015 ? (float)(rng.NextDouble() * 2.0 - 1.0) * 1.5f : 0f;
            float wob = 0.75f + 0.25f * Mathf.Sin(i / (float)rate * Mathf.PI * 2f * 3f); // nhấp nhô 3Hz (chia hết 2s -> lặp liền)
            data[i] = Mathf.Clamp((lp * 0.5f * wob) + crackle, -1f, 1f);
        }
        AudioClip clip = AudioClip.Create("TvStatic", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
