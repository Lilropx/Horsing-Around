using UnityEngine;

/// <summary>
/// Bóng đèn trần cháy cần thay. RenovationDirector gắn lên một đèn của phòng (con của Light) lúc sinh nhà:
/// bóng bị đánh dấu vỡ trong PowerSystem (phòng tối hơn). Cầm "light_bulb", nhìn lên đèn, [E] -> lắp bóng mới.
/// Bóng mới lại vỡ (chập chờn quá nhiều / poltergeist) -> nhiệm vụ lùi lại, cần thay tiếp.
/// Collider tương tác kéo dài xuống thấp để người chơi (thấp ~1m) với tới được.
/// </summary>
public class BulbSocket : ChoreTask
{
    public const string BulbId = "light_bulb";

    [SerializeField] private Light lamp;

    public override int Steps => 1;
    public Light Lamp => lamp;

    public void Setup(Light l, int value)
    {
        lamp = l;
        reward = value;
    }

    protected override void Start()
    {
        base.Start();
        PowerSystem ps = PowerSystem.Instance;
        if (ps == null || lamp == null) return;
        LevelGenerator gen = FindFirstObjectByType<LevelGenerator>();
        if (gen != null) ps.Prepare(gen);
        ps.BreakBulb(lamp);
        ps.PowerChanged += OnPowerChanged;
    }

    private void OnDestroy()
    {
        if (PowerSystem.Instance != null) PowerSystem.Instance.PowerChanged -= OnPowerChanged;
    }

    private void OnPowerChanged()
    {
        if (IsDone && PowerSystem.Instance != null && PowerSystem.Instance.IsBulbBroken(lamp)) ResetChore();
    }

    public override string OnLook()
    {
        if (IsDone) return string.Empty;
        return HeldItem(BulbId) != null ? "[E] Screw in the new light bulb" : "Dead bulb - bring a LIGHT BULB";
    }

    protected override void Interact()
    {
        if (IsDone) return;
        PickableItem bulb = HeldItem(BulbId);
        if (bulb == null)
        {
            ScreenOverlay.Instance?.Toast("You need to hold a light bulb (box in the entrance hall)", 2.5f);
            return;
        }
        Advance(bulb);
    }

    public override bool HostCanAdvance(PickableItem item) => !IsDone && item != null && item.itemId == BulbId;

    protected override void OnCompleted()
    {
        PowerSystem.Instance?.FixBulb(lamp);
        PlayerSfx.Play(PlayerSfx.LightSwitch, transform.position, 0.8f, 8f);
        ScreenOverlay.Instance?.Toast("Let there be light!", 2f);
    }
}
