using UnityEngine;

/// <summary>
/// Bình xịt côn trùng: giữ chuột trái để xịt (nón 30°, 4.5 m, phải thấy được). Chỉ có tác dụng với côn trùng (gián khổng lồ):
///  - xịt trúng ~0.5 s: gián rơi khỏi tường / trần, ngửa bụng giãy ~4 s rồi bỏ chạy, bình tĩnh lâu;
///  - tổng ~3.5 s trúng: gián chết hẳn.
/// Bình chứa 6 giây xịt. Quái khác thì không sao cả.
/// </summary>
public class BugSpray : UsableItem
{
    [SerializeField] private float capacity = 6f;
    [SerializeField] private float range = 4.5f, cone = 30f;
    [SerializeField] private float tick = 0.1f;

    private float left = -1f, pulse, fxPulse, lastHeld = -1f;
    private AudioSource hiss;

    protected override void Awake()
    {
        base.Awake();
        if (left < 0f) left = capacity;
    }

    public override string UseHint => $"Hold Left Click - Spray  ({Mathf.CeilToInt(100f * left / capacity)}% left)\nG - Drop";

    public override void Use() { } // chỉ giữ chuột

    public override void UseHeld()
    {
        if (!IsEquipped || left <= 0f) return;
        lastHeld = Time.time;
        left -= Time.deltaTime;
        pulse -= Time.deltaTime;
        fxPulse -= Time.deltaTime;
        Vector3 from = Aim.position, dir = Aim.forward;
        if (pulse <= 0f)
        {
            pulse = tick;
            // 'duration' = liều (giây xịt) cộng cho gián trúng
            DefenseNet.Repel(from, range, tick, MonsterBase.RepelKind.Spray, true, dir, cone);
        }
        if (fxPulse <= 0f)
        {
            fxPulse = 0.12f;
            DefenseNet.Fx(ShopFx.Kind.Spray, from + dir * 1.2f);
        }
        if (left <= 0f)
        {
            if (ScreenOverlay.Instance != null) ScreenOverlay.Instance.Toast("The can sputters... empty.", 2.5f);
            DefenseNet.Consume(gameObject);
        }
    }

    private void LateUpdate()
    {
        bool spraying = IsEquipped && Time.time - lastHeld < 0.1f && left > 0f;
        if (hiss == null && spraying)
        {
            hiss = gameObject.AddComponent<AudioSource>();
            hiss.clip = AudioLibrary.Pick("Items/BugSpray", ProceduralAudio.SprayHiss);
            hiss.loop = true;
            hiss.spatialBlend = 0.6f;
            hiss.volume = 0f;
            hiss.Play();
        }
        if (hiss != null) hiss.volume = Mathf.MoveTowards(hiss.volume, spraying ? 0.5f : 0f, Time.deltaTime * 8f);
    }
}
