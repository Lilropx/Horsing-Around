using UnityEngine;

/// <summary>Máy pha cà phê trong xe tải: [E] uống một cốc -> hồi đầy sanity (mỗi 15 giây một cốc).</summary>
public class CoffeeMachine : Interactable
{
    [SerializeField] private float cooldown = 15f;
    private float readyAt;

    public override string OnLook() => Time.time < readyAt ? "Brewing..." : "[E] Grab a coffee (restores sanity)";

    protected override void Interact()
    {
        if (Time.time < readyAt) return;
        readyAt = Time.time + cooldown;
        AudioLibrary.PlayAt("Lobby/Coffee", transform.position, 0.8f, 8f, ProceduralAudio.Drip, 0.05f);
        PlayerMotor me = FindFirstObjectByType<PlayerMotor>();
        if (me != null && me.TryGetComponent(out SanitySystem sanity)) sanity.Restore(1000f);
        if (ScreenOverlay.Instance != null) ScreenOverlay.Instance.Toast("Ahh, fresh coffee. Nerves steady again.", 2.5f);
    }
}
