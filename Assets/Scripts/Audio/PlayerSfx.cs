using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Âm thanh của NGƯỜI CHƠI và việc người chơi làm. Thả file vào Assets/Resources/Audio/Player/&lt;thư mục&gt;
/// (danh sách trong Resources/Audio/README.md) là game tự dùng; thư mục trống thì phát âm tổng hợp tạm bằng code.
/// Tiếng gắn với vật (đóng đinh, cạy ván, lắp kính, lau...) phát ở chỗ vật đó -> chơi online người khác cũng nghe
/// (vì sự kiện được phát lại trên mọi máy).
/// </summary>
public static class PlayerSfx
{
    // ---------------- Di chuyển
    public const string Walk = "Player/Footsteps/Walk";
    public const string Run = "Player/Footsteps/Run";
    public const string Crouch = "Player/Footsteps/Crouch";
    public const string Jump = "Player/Movement/Jump";
    public const string Land = "Player/Movement/Land";
    public const string Breath = "Player/Movement/Breath";
    public const string Hurt = "Player/Body/Hurt";
    public const string Stunned = "Player/Body/Stunned";

    // ---------------- Dụng cụ
    public const string HammerSwing = "Player/Tools/HammerSwing";
    public const string HammerHit = "Player/Tools/HammerHit";
    public const string Mop = "Player/Tools/Mop";
    public const string StainCleaned = "Player/Tools/StainCleaned";

    // ---------------- Sửa nhà
    public const string Nail = "Player/Repairs/Nail";
    public const string NailDone = "Player/Repairs/NailDone";
    public const string BoardHit = "Player/Repairs/BoardHit";
    public const string BoardOff = "Player/Repairs/BoardOff";
    public const string GlassInstall = "Player/Repairs/GlassInstall";
    public const string PanelPlace = "Player/Repairs/PanelPlace";
    public const string PanelDone = "Player/Repairs/PanelDone";
    public const string WallHit = "Player/Repairs/WallHit";
    public const string WallBreak = "Player/Repairs/WallBreak";

    // ---------------- Đồ vật
    public const string Pickup = "Player/Items/Pickup";
    public const string Drop = "Player/Items/Drop";
    public const string Throw = "Player/Items/Throw";
    public const string SwitchSlot = "Player/Items/SwitchSlot";
    public const string Battery = "Player/Items/Battery";
    public const string Bonk = "Player/Items/Bonk";

    // ---------------- Tương tác
    public const string LightSwitch = "Player/Interact/LightSwitch";
    public const string FuseLever = "Player/Interact/FuseLever";
    public const string PowerOn = "Player/Interact/PowerOn";
    public const string Flashlight = "Player/Interact/Flashlight";
    public const string HideIn = "Player/Interact/HideIn";
    public const string HideOut = "Player/Interact/HideOut";

    /// <summary>Mọi thư mục (để tạo sẵn thư mục / ghi README).</summary>
    public static readonly string[] AllFolders =
    {
        Walk, Run, Crouch, Jump, Land, Breath, Hurt, Stunned,
        HammerSwing, HammerHit, Mop, StainCleaned,
        Nail, NailDone, BoardHit, BoardOff, GlassInstall, PanelPlace, PanelDone, WallHit, WallBreak,
        Pickup, Drop, Throw, SwitchSlot, Battery, Bonk,
        LightSwitch, FuseLever, PowerOn, Flashlight, HideIn, HideOut,
    };

    /// <summary>Phát 1 lần ở vị trí (âm 3D). Thư mục trống -> âm tổng hợp hợp với loại tiếng.</summary>
    public static AudioSource Play(string folder, Vector3 position, float volume = 1f, float maxDistance = 16f, float pitchJitter = 0.08f)
    {
        return AudioLibrary.PlayAt(folder, position, volume, maxDistance, () => Fallback(folder), pitchJitter);
    }

    // ================================================================ Âm tổng hợp tạm

    private static readonly Dictionary<string, AudioClip> fallbacks = new Dictionary<string, AudioClip>();

    private static AudioClip Fallback(string folder)
    {
        if (fallbacks.TryGetValue(folder, out AudioClip c) && c != null) return c;
        c = folder switch
        {
            Walk or Run or Crouch => ProceduralAudio.Footstep(),
            Land or Drop or WallHit => Thud(folder == WallHit ? 0.5f : 1f),
            Jump or HammerSwing or Throw => Whoosh(folder == Jump ? 0.18f : 0.25f),
            HammerHit or Nail or BoardHit => ProceduralAudio.Knock(),
            NailDone or PanelDone or StainCleaned or PowerOn => Chime(folder == PowerOn ? 0.5f : 0.35f),
            Mop => Scrub(),
            GlassInstall => Clink(),
            BoardOff or WallBreak => ProceduralAudio.Pop(),
            PanelPlace => Thud(0.7f),
            Breath => Breathe(),
            Hurt => Thud(1.4f),
            Stunned => Chime(0.6f),
            Bonk => ProceduralAudio.Knock(),
            HideIn or HideOut => ProceduralAudio.Creak(),
            _ => Click(),
        };
        fallbacks[folder] = c;
        return c;
    }

    private const int Rate = 44100;
    private static readonly System.Random rng = new System.Random(77);
    private static float N() => (float)(rng.NextDouble() * 2.0 - 1.0);

    private static AudioClip Make(string name, float seconds, Func<float, float> sample)
    {
        int n = Mathf.Max(1, (int)(seconds * Rate));
        var data = new float[n];
        for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(sample(i / (float)Rate), -1f, 1f);
        AudioClip clip = AudioClip.Create(name, n, 1, Rate, false);
        clip.SetData(data, 0);
        return clip;
    }

    /// <summary>Tách nhỏ (công tắc, nhặt đồ, đèn pin).</summary>
    private static AudioClip Click() => Make("Click", 0.06f, t => N() * Mathf.Exp(-t * 120f) * 0.6f + Mathf.Sin(t * 2f * Mathf.PI * 2200f) * Mathf.Exp(-t * 90f) * 0.3f);

    /// <summary>Thịch trầm (tiếp đất, đồ rơi, bị đánh).</summary>
    private static AudioClip Thud(float weight)
    {
        float lp = 0f;
        return Make("Thud", 0.3f, t =>
        {
            lp += (N() - lp) * 0.08f;
            float body = Mathf.Sin(t * 2f * Mathf.PI * (70f / weight) * (1f - t)) * Mathf.Exp(-t * 18f);
            return (body * 0.8f + lp * 1.5f * Mathf.Exp(-t * 30f)) * 0.8f;
        });
    }

    /// <summary>Vụt gió (vung búa, ném, nhảy).</summary>
    private static AudioClip Whoosh(float len)
    {
        float lp = 0f;
        return Make("Whoosh", len, t =>
        {
            float k = t / len;
            lp += (N() - lp) * (0.05f + 0.25f * Mathf.Sin(Mathf.PI * k));
            return lp * Mathf.Sin(Mathf.PI * k) * 1.6f;
        });
    }

    /// <summary>Sột soạt chà sàn (lau vết bẩn).</summary>
    private static AudioClip Scrub()
    {
        float lp = 0f;
        return Make("Scrub", 0.35f, t =>
        {
            lp += (N() - lp) * 0.35f;
            float strokes = 0.5f + 0.5f * Mathf.Sin(t * 2f * Mathf.PI * 9f);
            return lp * strokes * Mathf.Sin(Mathf.PI * t / 0.35f) * 0.7f;
        });
    }

    /// <summary>Leng keng kính.</summary>
    private static AudioClip Clink() => Make("Clink", 0.8f, t =>
        (Mathf.Sin(t * 2f * Mathf.PI * 2600f) * 0.5f + Mathf.Sin(t * 2f * Mathf.PI * 3900f) * 0.3f + Mathf.Sin(t * 2f * Mathf.PI * 5300f) * 0.2f)
        * Mathf.Exp(-t * 6f) * 0.5f + N() * Mathf.Exp(-t * 60f) * 0.3f);

    /// <summary>"Ting" xong việc.</summary>
    private static AudioClip Chime(float len) => Make("Chime", len, t =>
        (Mathf.Sin(t * 2f * Mathf.PI * 880f) + 0.5f * Mathf.Sin(t * 2f * Mathf.PI * 1320f)) * Mathf.Exp(-t * 7f) * 0.35f);

    /// <summary>Thở dốc.</summary>
    private static AudioClip Breathe()
    {
        float lp = 0f;
        return Make("Breath", 1.4f, t =>
        {
            lp += (N() - lp) * 0.12f;
            float cycle = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * 2f * Mathf.PI * 1.4f)), 2f);
            return lp * cycle * 0.9f;
        });
    }
}
