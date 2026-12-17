using UnityEngine;

/// <summary>
/// Vùng tương tác (nhấn E) để vuốt ve Baker Cat. Gắn lên object Model của mèo (có collider,
/// layer Interactable) để viền highlight bao đúng thân mèo.
/// </summary>
public class CatPetInteractable : Interactable
{
    [SerializeField] private BakerCat cat;

    private void Awake()
    {
        if (cat == null) cat = GetComponentInParent<BakerCat>();
    }

    public override string OnLook() => cat != null ? cat.PetPrompt : string.Empty;

    protected override void Interact()
    {
        if (cat == null) return;
        // Mèo đang ngủ ở phòng neo: vuốt ve thì đánh thức luôn
        if (cat.TryGetComponent(out MonsterAnchor anchor) && anchor.IsDormant) anchor.Wake("được vuốt ve");
        // Online: mèo đang bám người khác thì quay sang người vừa vuốt (không thì vuốt quá đà lại đè nhầm người kia)
        PlayerTarget me = PlayerTarget.LocalTarget;
        if (me != null && !cat.IsKneading) cat.SetTarget(me);
        cat.Pet();
    }
}
