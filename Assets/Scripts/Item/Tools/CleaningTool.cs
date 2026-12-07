using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Bàn chải / giẻ lau. GIỮ chuột trái khi nhìn vào vết bẩn (Dirt) để lau.
/// Model (swingPivot) rung qua lại trong lúc chà.
/// </summary>
public class CleaningTool : UsableItem
{
    [Header("Cleaning")]
    [Tooltip("1 = lau đúng tốc độ secondsToClean của Dirt")]
    [SerializeField] private float cleanPower = 1f;

    [Header("Hiệu ứng chà")]
    [SerializeField] private float scrubDistance = 0.04f;
    [SerializeField] private float scrubSpeed = 22f;

    public UnityEvent<bool> onScrubbing; // true khi bắt đầu chà, false khi dừng (bật/tắt âm thanh)

    private Collider lastCollider;
    private Dirt lastDirt;
    private Vector3 pivotRestPosition;
    private bool scrubbedThisFrame;
    private bool scrubbing;
    private float scrubPhase;

    protected override void Awake()
    {
        base.Awake();
        if (swingPivot != null) pivotRestPosition = swingPivot.localPosition;
    }

    // Click đơn không làm gì, chỉ giữ chuột mới lau
    public override void Use() { }

    public override void UseHeld()
    {
        if (!TryAim(out RaycastHit hit)) return;

        // Chỉ tra lại component khi collider thay đổi
        if (hit.collider != lastCollider)
        {
            lastCollider = hit.collider;
            lastDirt = hit.collider.GetComponentInParent<Dirt>();
        }

        if (lastDirt == null) return;

        NetWorld.Clean(lastDirt, cleanPower * Time.deltaTime);
        scrubbedThisFrame = true;
    }

    public override void Unequip()
    {
        base.Unequip();
        SetScrubbing(false);
        if (swingPivot != null) swingPivot.localPosition = pivotRestPosition;
    }

    private void LateUpdate()
    {
        SetScrubbing(scrubbedThisFrame);
        scrubbedThisFrame = false;

        if (swingPivot == null) return;

        if (scrubbing)
        {
            scrubPhase += Time.deltaTime * scrubSpeed;
            swingPivot.localPosition = pivotRestPosition + Vector3.right * (Mathf.Sin(scrubPhase) * scrubDistance);
        }
        else
        {
            swingPivot.localPosition = Vector3.Lerp(swingPivot.localPosition, pivotRestPosition, 1f - Mathf.Exp(-15f * Time.deltaTime));
        }
    }

    private void SetScrubbing(bool on)
    {
        if (scrubbing == on) return;
        scrubbing = on;
        onScrubbing.Invoke(on);
    }
}
