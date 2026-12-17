using UnityEngine;

/// <summary>Bấm [E] vào gián khổng lồ = chọc nó (không hiện chữ gợi ý). Host / chơi đơn; client đi qua NetMonsterProxy.PetRpc.</summary>
public class RoachPoke : Interactable
{
    [SerializeField] private GiantRoach roach;

    private void Awake()
    {
        if (roach == null) roach = GetComponentInParent<GiantRoach>();
    }

    public override string OnLook() => string.Empty;

    protected override void Interact()
    {
        if (roach == null) return;
        if (roach.TryGetComponent(out MonsterAnchor anchor) && anchor.IsDormant) anchor.Wake("bị chọc");
        roach.Provoke(PlayerTarget.LocalTarget);
    }
}
