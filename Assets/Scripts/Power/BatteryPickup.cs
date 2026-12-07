using UnityEngine;
using UnityEngine.Events;

/// <summary>Cục pin nằm trong nhà. Nhấn E để nạp pin đèn pin (+amount %).</summary>
public class BatteryPickup : Interactable
{
    [SerializeField, Range(1f, 100f)] private float amount = 35f;
    [SerializeField] private float bobHeight = 0.03f;
    [SerializeField] private Transform model;

    public UnityEvent onPicked;

    private Vector3 modelBase;
    private bool spin = true;

    /// <summary>Nằm yên (pin cất trong ngăn kéo / đặt trên bàn): không nhấp nhô, không xoay.</summary>
    public void MakeStill()
    {
        bobHeight = 0f;
        spin = false;
        if (model != null) model.localPosition = modelBase;
    }

    private void Awake()
    {
        if (model != null) modelBase = model.localPosition;
    }

    public override string OnLook() => $"Battery (+{amount:0}%)";

    protected override void Interact()
    {
        Flashlight light = FindFirstObjectByType<Flashlight>();
        if (light == null) return;

        if (!light.AddBattery(amount))
        {
            ScreenOverlay.Instance.Toast("Flashlight is already full");
            return;
        }

        ScreenOverlay.Instance.Toast($"Battery +{amount:0}%", 1.5f);
        onPicked.Invoke();
        NetWorld.BatteryTaken(this); // online: máy khác xoá cục pin này
        PlayerSfx.Play(PlayerSfx.Battery, transform.position, 0.7f, 8f, 0.05f);
        Destroy(gameObject);
    }

    private void Update()
    {
        if (model == null || !spin) return;
        model.localPosition = modelBase + Vector3.up * (Mathf.Sin(Time.time * 2.5f) * 0.5f + 0.5f) * bobHeight;
        model.Rotate(Vector3.up, 40f * Time.deltaTime, Space.World);
    }
}
