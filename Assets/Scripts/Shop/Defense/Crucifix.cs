using UnityEngine;

/// <summary>
/// Thánh giá: giữ chuột trái để giơ lên - quái trong nón 50° phía trước, 6.5 m, nhìn thấy được thì lùi lại / bỏ chạy.
/// "Đức tin" (10 giây giơ) cạn thì vỡ vụn. Bóng tối bị đẩy tan ngay.
/// </summary>
public class Crucifix : UsableItem
{
    [SerializeField] private float faith = 10f;
    [SerializeField] private float range = 6.5f, cone = 50f, flee = 4f;
    [SerializeField] private Transform model;
    [SerializeField] private Light glow;

    private float left = -1f, raise, pulse, lastHeld = -1f;
    private Vector3 restPos;
    private Quaternion restRot;

    protected override void Awake()
    {
        base.Awake();
        if (left < 0f) left = faith;
        if (model != null) { restPos = model.localPosition; restRot = model.localRotation; }
    }

    public override string UseHint => $"Hold Left Click - Raise the crucifix  (faith {Mathf.CeilToInt(100f * left / faith)}%)\nG - Drop";

    public override void Use() { } // chỉ giữ chuột

    public override void UseHeld()
    {
        if (!IsEquipped || left <= 0f) return;
        lastHeld = Time.time;
        left -= Time.deltaTime;
        pulse -= Time.deltaTime;
        if (pulse <= 0f && raise > 0.6f)
        {
            pulse = 0.4f;
            Vector3 from = Aim.position, dir = Aim.forward;
            DefenseNet.Repel(from, range, flee, MonsterBase.RepelKind.Flee, true, dir, cone);
            if (Random.value < 0.35f) DefenseNet.Fx(ShopFx.Kind.Holy, transform.position);
        }
        if (left <= 0f)
        {
            DefenseNet.Fx(ShopFx.Kind.Crumble, transform.position);
            if (ScreenOverlay.Instance != null) ScreenOverlay.Instance.Toast("The crucifix crumbles to dust. Out of faith.", 3f);
            DefenseNet.Consume(gameObject);
        }
    }

    private void LateUpdate()
    {
        bool holding = IsEquipped && Time.time - lastHeld < 0.1f && left > 0f;
        raise = Mathf.MoveTowards(raise, holding ? 1f : 0f, Time.deltaTime * 5f);
        if (model != null)
        {
            model.localPosition = restPos + new Vector3(-0.08f, 0.12f, 0.12f) * raise;
            model.localRotation = restRot * Quaternion.Euler(-25f * raise, 0f, 0f);
        }
        if (glow != null)
        {
            glow.enabled = raise > 0.01f;
            glow.intensity = raise * (2.2f + Mathf.Sin(Time.time * 9f) * 0.4f) * Mathf.Clamp01(left / faith + 0.3f);
        }
    }
}
