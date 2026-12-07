using UnityEngine;

/// <summary>
/// Còi hơi: 3 lần bóp. Mỗi lần: quái trong 9 m (xuyên tường) giật mình bỏ chạy 3.5 giây - nhưng cả căn nhà nghe thấy chỗ bạn đứng.
/// </summary>
public class AirHorn : UsableItem
{
    [SerializeField] private int charges = 3;
    [SerializeField] private float radius = 9f, flee = 3.5f;
    private int left = -1;

    protected override void Awake()
    {
        base.Awake();
        if (left < 0) left = charges;
    }

    public override string UseHint => $"Left Click - HONK  ({left} left)\nG - Drop";

    protected override void OnUse()
    {
        if (!IsEquipped || left <= 0) return;
        left--;
        Vector3 p = Aim.position;
        DefenseNet.Repel(p, radius, flee, MonsterBase.RepelKind.Flee, false);
        NoiseSystem.Emit(p, 30f, NoiseType.Impact, gameObject);
        DefenseNet.Fx(ShopFx.Kind.Horn, transform.position);
        if (left <= 0)
        {
            if (ScreenOverlay.Instance != null) ScreenOverlay.Instance.Toast("The air horn wheezes... empty.", 2.5f);
            DefenseNet.Consume(gameObject);
        }
    }
}
