using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Trốn tủ quá lâu thì Shade lôi người chơi vào bóng tối (chết). Chạy ở máy của chính người chơi đó
/// (PlayerHiding tự gắn); cái chết đồng bộ như mọi cái chết khác, tiếng cào / gõ cửa tủ gửi cho đồng đội nghe.
///
/// Độ "ngộp" tăng 1/giây khi ở trong tủ, ra ngoài thì giảm 0,6/giây (chui ra chui vào liên tục không reset được).
///  0 .. warn       yên
///  warn .. take    báo hiệu tăng dần: mép màn hình đen lại + tua bóng tối, tiếng ù của Shade, thì thầm, cào / gõ cửa tủ,
///                  cửa tủ rung, dòng nhắc "[E] GET OUT"
///  take            màn hình đen kịt, tiếng Shade hiện hình -> chết ("Dragged into the dark")
/// take: 40 giây ở độ khó 0 -> 28 giây ở độ khó 1 (lâu hơn thời gian quái thường canh tủ rồi bỏ đi).
/// </summary>
[DisallowMultipleComponent]
public class ClosetDread : MonoBehaviour
{
    private const float WarnFraction = 0.45f;
    private const float DecayRate = 0.6f;

    private PlayerHiding hiding;
    private LevelGenerator gen;
    private PlayerHealth health;
    private float exposure;
    private float takeTime = 34f;
    private float whisperTimer, knockTimer;
    private bool taken;
    private bool hintShown;

    private Canvas canvas;
    private Image edge, tendrils, black;
    private AudioSource hum;

    /// <summary>0..1: mức báo hiệu hiện tại (debug / kiểm thử).</summary>
    public float Dread01 { get; private set; }
    public float Exposure => exposure;
    public float TakeTime => takeTime;
    public float WarnTime => takeTime * WarnFraction;

    private void Awake()
    {
        hiding = GetComponent<PlayerHiding>();
        health = GetComponent<PlayerHealth>();
    }

    private bool Active
    {
        get
        {
            // Chỉ trong căn nhà đang làm việc (không phải hướng dẫn / xe tải)
            if (HouseClock.Instance == null || !HouseClock.Instance.Ticking) return false;
            return TutorialDirector.Instance == null;
        }
    }

    private void Update()
    {
        if (hiding == null) return;
        float dt = Time.deltaTime;
        bool dead = health != null && health.IsDead;

        if (dead || !Active)
        {
            exposure = 0f;
            taken = false;
            SetDread(0f, false);
            return;
        }

        if (gen == null) gen = FindAnyObjectByType<LevelGenerator>();
        float diff = gen != null ? gen.Difficulty : 0.3f;
        takeTime = Mathf.Lerp(40f, 28f, diff);
        float warn = WarnTime;

        if (hiding.IsHidden) exposure += dt;
        else exposure = Mathf.Max(0f, exposure - dt * DecayRate);

        float k = hiding.IsHidden ? Mathf.Clamp01((exposure - warn) / Mathf.Max(0.1f, takeTime - warn)) : 0f;
        SetDread(k, hiding.IsHidden);
        if (!hiding.IsHidden) return;

        if (k > 0f) Torment(k, dt);
        if (exposure >= takeTime && !taken) Take();
    }

    /// <summary>Âm thanh + cửa tủ rung, dày dần theo k.</summary>
    private void Torment(float k, float dt)
    {
        HidingSpot spot = hiding.Spot;
        Vector3 at = spot != null ? spot.transform.position + Vector3.up * 1.2f : transform.position;

        whisperTimer -= dt;
        if (whisperTimer <= 0f)
        {
            whisperTimer = Mathf.Lerp(4.5f, 1.3f, k);
            AudioLibrary.PlayAt(Random.value < 0.5f ? "Monsters/Shade/Whisper" : "Ambience/Whispers", at, Mathf.Lerp(0.35f, 1f, k), 8f,
                () => ProceduralAudio.Whisper(), 0.12f, 0.4f);
        }

        knockTimer -= dt;
        if (knockTimer <= 0f)
        {
            knockTimer = Mathf.Lerp(3.5f, 0.7f, k) * Random.Range(0.7f, 1.3f);
            // Đồng đội ở gần cũng nghe thấy tủ bị cào / gõ
            NetSfx.Shared("Ambience/Knocks", "Knock", at, Mathf.Lerp(0.4f, 1f, k), 14f, 0.15f);
            if (spot != null) spot.Rattle(Mathf.Lerp(0.3f, 1f, k));
        }

        if (!hintShown || Time.frameCount % 30 == 0)
        {
            hintShown = true;
            ScreenOverlay.Instance.SetHint(k < 0.6f ? "Something is in here with you...  [E] Get out" : "IT'S TAKING YOU - [E] GET OUT!");
        }
    }

    private void Take()
    {
        taken = true;
        HidingSpot spot = hiding.Spot;
        Vector3 at = spot != null ? spot.transform.position + Vector3.up : transform.position;
        NetSfx.Shared("Monsters/Shade/Appear", "Slam", at, 1f, 20f, 0.04f);
        NetSfx.Shared("Doors/Slam", "Slam", at, 0.9f, 20f, 0.06f);
        if (black != null) black.color = Color.black;
        PlayerTarget me = PlayerTarget.LocalTarget;
        if (me != null) me.Kill("Dragged into the dark - you hid too long", null);
        else if (health != null) { GameSession.LastDeathCause = "Dragged into the dark - you hid too long"; health.Damage(health.Max * 10f); }
    }

    // ================================================================ Hình + tiếng nền

    private void SetDread(float k, bool hidden)
    {
        Dread01 = k;
        if (k <= 0f && canvas == null) return;
        EnsureUi();

        float pulse = 0.85f + 0.15f * Mathf.Sin(Time.time * Mathf.Lerp(2f, 9f, k));
        edge.color = new Color(0f, 0f, 0f, Mathf.Clamp01(k * 1.1f) * pulse);
        float s = Mathf.Lerp(1.9f, 1.05f, k) + Mathf.Sin(Time.time * 3.1f) * 0.04f * k;
        edge.rectTransform.localScale = new Vector3(s, s, 1f);

        float tk = Mathf.Clamp01((k - 0.35f) / 0.65f);
        tendrils.color = new Color(0.02f, 0f, 0.04f, tk * (0.55f + 0.45f * Mathf.PerlinNoise(Time.time * 2.3f, 0.5f)));
        float ts = Mathf.Lerp(2.2f, 1.2f, tk);
        tendrils.rectTransform.localScale = new Vector3(ts, ts * 0.9f, 1f);
        tendrils.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Time.time * 12f);
        tendrils.rectTransform.anchoredPosition = new Vector2(Random.Range(-6f, 6f), Random.Range(-6f, 6f)) * tk;

        float bk = taken ? 1f : Mathf.Clamp01((k - 0.85f) / 0.15f) * 0.8f;
        black.color = new Color(0f, 0f, 0f, bk);

        hum.volume = k * 0.9f;
        if (k > 0f && !hum.isPlaying) hum.Play();
        else if (k <= 0f && hum.isPlaying) hum.Stop();

        bool show = k > 0f || taken;
        canvas.enabled = show;
        if (!hidden && hintShown)
        {
            hintShown = false; // PlayerHiding.Leave đã xoá dòng nhắc
        }
        if (k <= 0f && !taken) whisperTimer = knockTimer = 0f;
    }

    private void EnsureUi()
    {
        if (canvas != null) return;
        var go = new GameObject("ClosetDreadUI");
        go.transform.SetParent(transform, false);
        canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 40; // dưới menu tạm dừng / màn hình chết

        edge = MakeImage(go.transform, "Edge", ProceduralSprites.Vignette);
        tendrils = MakeImage(go.transform, "Tendrils", ProceduralSprites.Vignette);
        black = MakeImage(go.transform, "Black", null);
        black.color = Color.clear;

        hum = gameObject.AddComponent<AudioSource>();
        hum.clip = AudioLibrary.Pick("Monsters/Shade/Presence", () => ProceduralAudio.Drone());
        hum.loop = true;
        hum.spatialBlend = 0f;
        hum.volume = 0f;
        hum.playOnAwake = false;
    }

    private static Image MakeImage(Transform parent, string name, Sprite sprite)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        var img = go.GetComponent<Image>();
        img.sprite = sprite;
        img.raycastTarget = false;
        img.color = Color.clear;
        return img;
    }
}
