using UnityEngine;

/// <summary>(Host / chơi đơn) Nhìn vào Kẻ Dưới Tấm Phủ đang tóm đồng đội, bấm [E] để kéo người đó ra. Client dùng ProxyPetInteractable.</summary>
public class LurkerPullInteractable : Interactable
{
    private SheetLurker lurker;
    private void Awake() => lurker = GetComponentInParent<SheetLurker>();
    public override string OnLook() => lurker != null ? lurker.PullPrompt : string.Empty;
    protected override void Interact()
    {
        if (lurker != null) lurker.PullFree(PlayerTarget.LocalTarget);
    }
}
