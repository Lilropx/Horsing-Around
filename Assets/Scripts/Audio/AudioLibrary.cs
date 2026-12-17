using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

/// <summary>
/// Thư viện SFX theo THƯ MỤC: chỉ cần thả file âm thanh vào
///   Assets/Resources/Audio/&lt;thư mục&gt;/   (vd. Audio/Ambience/Creaks, Audio/Doors/Creak, Audio/Monsters/Shade)
/// là game tự dùng (Resources.LoadAll, bốc ngẫu nhiên). Thư mục trống -> dùng âm thay thế tổng hợp bằng code.
/// Danh sách thư mục: xem Assets/Resources/Audio/README.md.
/// </summary>
public static class AudioLibrary
{
    private static readonly Dictionary<string, AudioClip[]> Cache = new Dictionary<string, AudioClip[]>();
    private static readonly Dictionary<string, AudioClip> Fallbacks = new Dictionary<string, AudioClip>();

    /// <summary>Mọi clip trong Resources/Audio/&lt;folder&gt; (mảng rỗng nếu không có).</summary>
    public static AudioClip[] Get(string folder)
    {
        if (Cache.TryGetValue(folder, out AudioClip[] clips)) return clips;
        AudioClip[] raw = Resources.LoadAll<AudioClip>("Audio/" + folder);
        // Sơ chế cho khớp cách dùng: cắt lặng, tách từng tiếng, nối vòng lặp, chuẩn hoá (SfxProcessor)
        var list = new List<AudioClip>();
        foreach (AudioClip c in raw) list.AddRange(SfxProcessor.Process(folder, c));
        clips = list.ToArray();
        Cache[folder] = clips;
        return clips;
    }

    public static bool Has(string folder) => Get(folder).Length > 0;

    /// <summary>Bốc ngẫu nhiên 1 clip; thư mục trống thì tạo âm thay thế (cache theo tên).</summary>
    public static AudioClip Pick(string folder, Func<AudioClip> fallback = null)
    {
        AudioClip[] clips = Get(folder);
        if (clips.Length > 0) return clips[Random.Range(0, clips.Length)];
        if (fallback == null) return null;
        if (!Fallbacks.TryGetValue(folder, out AudioClip f) || f == null)
        {
            f = fallback();
            Fallbacks[folder] = f;
        }
        return f;
    }

    /// <summary>Phát 1 lần ở vị trí (âm 3D), tự huỷ khi xong.</summary>
    public static AudioSource PlayAt(string folder, Vector3 position, float volume = 1f, float maxDistance = 20f,
        Func<AudioClip> fallback = null, float pitchJitter = 0.08f, float spatial = 1f)
    {
        AudioClip clip = Pick(folder, fallback);
        if (clip == null) return null;
        var go = new GameObject("SFX_" + folder.Replace('/', '_'));
        go.transform.position = position;
        var src = go.AddComponent<AudioSource>();
        src.clip = clip;
        src.volume = volume;
        src.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
        src.spatialBlend = spatial;
        src.rolloffMode = AudioRolloffMode.Linear;
        src.minDistance = 1f;
        src.maxDistance = maxDistance;
        src.dopplerLevel = 0f;
        src.Play();
        UnityEngine.Object.Destroy(go, clip.length / Mathf.Max(0.1f, src.pitch) + 0.1f);
        return src;
    }

    public static void ClearCache()
    {
        Cache.Clear();
        SfxProcessor.ClearCache();
    }
}

/// <summary>Âm thay thế tổng hợp bằng code (dùng khi chưa có file SFX thật).</summary>
public static class ProceduralAudio
{
    private const int Rate = 44100;

    private static AudioClip Make(string name, float seconds, Func<float, float> sample)
    {
        int n = Mathf.Max(1, (int)(seconds * Rate));
        var data = new float[n];
        for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(sample(i / (float)Rate), -1f, 1f);
        AudioClip clip = AudioClip.Create(name, n, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    private static System.Random noiseRng = new System.Random(1234);
    private static float Noise() => (float)(noiseRng.NextDouble() * 2.0 - 1.0);

    /// <summary>Gỗ kẽo kẹt: sóng răng cưa trầm, cao độ trượt, rung giật.</summary>
    public static AudioClip Creak() => Make("Creak", 1.3f, t =>
    {
        float f = 140f + 60f * Mathf.Sin(t * 3.1f) + 25f * Mathf.Sin(t * 17f);
        float phase = t * f;
        float saw = 2f * (phase - Mathf.Floor(phase + 0.5f));
        float stick = Mathf.Pow(Mathf.Abs(Mathf.Sin(t * 38f)), 6f); // ma sát giật cục
        float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 1.3f));
        return saw * stick * env * 0.35f;
    });

    /// <summary>Tiếng bước chân trầm (1 bước).</summary>
    public static AudioClip Footstep() => Make("Footstep", 0.35f, t =>
    {
        float env = Mathf.Exp(-t * 22f);
        return (Mathf.Sin(2f * Mathf.PI * 70f * t) * 0.7f + Noise() * 0.35f) * env * 0.8f;
    });

    /// <summary>Gõ cửa 3 tiếng.</summary>
    public static AudioClip Knock() => Make("Knock", 1.1f, t =>
    {
        float v = 0f;
        foreach (float s in new[] { 0f, 0.28f, 0.56f })
        {
            float u = t - s;
            if (u < 0f) continue;
            v += (Mathf.Sin(2f * Mathf.PI * 160f * u) * 0.6f + Noise() * 0.4f) * Mathf.Exp(-u * 35f);
        }
        return v * 0.8f;
    });

    /// <summary>Thì thầm: nhiễu có biên độ dao động như âm tiết.</summary>
    public static AudioClip Whisper()
    {
        float lp = 0f;
        return Make("Whisper", 2.2f, t =>
        {
            lp += (Noise() - lp) * 0.25f; // lọc thông thấp nhẹ
            float hiss = Noise() - lp;     // còn lại phần "xì"
            float syll = Mathf.Pow(Mathf.Abs(Mathf.Sin(t * 7.3f + Mathf.Sin(t * 2.1f) * 2f)), 3f);
            float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 2.2f));
            return hiss * syll * env * 0.45f;
        });
    }

    /// <summary>Tiếng ù nền trầm (lặp được).</summary>
    public static AudioClip Drone() => Make("Drone", 8f, t =>
    {
        float a = Mathf.Sin(2f * Mathf.PI * 55f * t) * 0.18f + Mathf.Sin(2f * Mathf.PI * 82.5f * t) * 0.1f;
        float b = Mathf.Sin(2f * Mathf.PI * 0.125f * t) * 0.5f + 0.5f; // chu kỳ 8s -> lặp liền mạch
        return (a * (0.6f + 0.4f * b) + Noise() * 0.015f) * 0.6f;
    });

    /// <summary>Nước nhỏ giọt.</summary>
    public static AudioClip Drip() => Make("Drip", 0.4f, t =>
        Mathf.Sin(2f * Mathf.PI * (900f - 1200f * t) * t) * Mathf.Exp(-t * 30f) * 0.5f);

    /// <summary>Bóng đèn rè điện (lặp được).</summary>
    public static AudioClip Buzz() => Make("Buzz", 1f, t =>
        (Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 120f * t)) * 0.08f + Noise() * 0.03f) * (0.7f + 0.3f * Mathf.Sin(2f * Mathf.PI * 3f * t)));

    /// <summary>Bóng đèn nổ vỡ.</summary>
    public static AudioClip Pop() => Make("Pop", 0.6f, t =>
    {
        float crack = Noise() * Mathf.Exp(-t * 40f);
        float tinkle = Mathf.Sin(2f * Mathf.PI * (3200f + 800f * Mathf.Sin(t * 90f)) * t) * Mathf.Exp(-t * 9f) * 0.25f * (t > 0.05f ? 1f : 0f);
        return (crack + tinkle) * 0.9f;
    });

    /// <summary>Cửa đóng sầm.</summary>
    public static AudioClip Slam() => Make("Slam", 0.7f, t =>
        (Mathf.Sin(2f * Mathf.PI * 60f * t) * 0.8f + Noise() * 0.5f) * Mathf.Exp(-t * 12f));

    /// <summary>Chân côn trùng lạch xạch (lặp được): chuỗi tiếng tách khô ngẫu nhiên.</summary>
    public static AudioClip Skitter()
    {
        var rng = new System.Random(77);
        var ticks = new float[64];
        for (int i = 0; i < ticks.Length; i++) ticks[i] = (float)rng.NextDouble();
        return Make("Skitter", 1f, t =>
        {
            float s = 0f;
            foreach (float k in ticks)
            {
                float d = t - k;
                if (d >= 0f && d < 0.012f) s += Noise() * Mathf.Exp(-d * 500f) * 0.5f;
            }
            return s;
        });
    }

    /// <summary>Cánh côn trùng vo ve (lặp được).</summary>
    public static AudioClip WingBuzz() => Make("WingBuzz", 1f, t =>
    {
        float f = 110f;
        float saw = 2f * (t * f - Mathf.Floor(t * f + 0.5f));
        return (saw * 0.22f + Noise() * 0.08f) * (0.75f + 0.25f * Mathf.Sin(2f * Mathf.PI * 9f * t));
    });

    /// <summary>Bình xịt xì xì (lặp được).</summary>
    public static AudioClip SprayHiss() => Make("SprayHiss", 1f, t => Noise() * 0.35f * (0.9f + 0.1f * Mathf.Sin(2f * Mathf.PI * 13f * t)));

    /// <summary>Tiếng rít xì (gián nổi điên).</summary>
    public static AudioClip Hiss() => Make("Hiss", 1.1f, t =>
    {
        float env = Mathf.Min(1f, t * 20f) * Mathf.Exp(-t * 2.2f);
        float n = Noise();
        float chatter = 0.6f + 0.4f * Mathf.Sign(Mathf.Sin(2f * Mathf.PI * 38f * t));
        return n * env * chatter * 0.7f;
    });

    /// <summary>Cắn rắc (hàm côn trùng).</summary>
    public static AudioClip Crunch() => Make("Crunch", 0.45f, t =>
    {
        float a = Noise() * Mathf.Exp(-t * 30f);
        float b = t > 0.12f ? Noise() * Mathf.Exp(-(t - 0.12f) * 35f) * 0.8f : 0f;
        return (a + b + Mathf.Sin(2f * Mathf.PI * 90f * t) * Mathf.Exp(-t * 20f) * 0.4f) * 0.9f;
    });

    /// <summary>Tiếng gầm gừ / thở khò khè (cao độ khác nhau theo loại quái).</summary>
    public static AudioClip Growl(float pitch = 1f) => Make("Growl", 1.6f, t =>
    {
        float f = (75f + 20f * Mathf.Sin(t * 5f)) * pitch;
        float rough = 0.6f + 0.4f * Mathf.Sin(2f * Mathf.PI * 23f * t);
        float env = Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 1.6f));
        return (Mathf.Sin(2f * Mathf.PI * f * t) * rough * 0.5f + Noise() * 0.12f) * env * 0.8f;
    });
}
