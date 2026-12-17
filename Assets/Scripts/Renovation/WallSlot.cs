using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Ô trống để lắp tấm tường làm sẵn.
/// Luồng: người chơi cầm tấm tường (PickableItem.itemId khớp) nhìn vào ô -> hiện bản xem trước
/// -> click để đặt (snap) -> các NailPoint hiện ra -> đóng hết đinh thì tường được cố định và nhận thưởng.
/// Cần 1 Collider (nên là trigger) trên layer nằm trong PlayerInteract.placeMask.
/// </summary>
public class WallSlot : MonoBehaviour
{
    public enum SlotState { Empty, Placed, Secured }

    [Header("Requirement")]
    [SerializeField] private string requiredPanelId = "wall_panel";
    public string RequiredPanelId => requiredPanelId;
    [SerializeField] private int reward = 50;

    [Header("Snap")]
    [Tooltip("Vị trí/hướng tấm tường sau khi đặt. Để trống = dùng transform của slot")]
    [SerializeField] private Transform snapPoint;
    [Tooltip("Bản xem trước (mesh trong suốt, không collider)")]
    [SerializeField] private GameObject previewGhost;
    [Tooltip("Layer gán cho tấm tường sau khi đặt. Không được nằm trong mask tương tác của người chơi")]
    [SerializeField] private string placedLayerName = "Default";

    [Header("Nails")]
    [SerializeField] private NailPoint[] nailPoints;

    [Header("Events")]
    public UnityEvent onPanelPlaced;
    public UnityEvent onSecured;

    public SlotState State { get; private set; } = SlotState.Empty;

    private int remainingNails;

    private void Awake()
    {
        if (snapPoint == null) snapPoint = transform;

        SetPreview(false);

        remainingNails = nailPoints.Length;
        for (int i = 0; i < nailPoints.Length; i++)
        {
            if (nailPoints[i] == null) { remainingNails--; continue; }

            nailPoints[i].gameObject.SetActive(false); // chỉ hiện sau khi đặt tường
            nailPoints[i].Driven += OnNailDriven;
        }
    }

    private void Start()
    {
        RenovationManager.RegisterTask(reward);
        TaskTell.Add(gameObject, TaskTell.Kind.Crumbs, () => State != SlotState.Secured); // vụn rơi từ mép lỗ tường
    }

    private void OnDestroy()
    {
        for (int i = 0; i < nailPoints.Length; i++)
        {
            if (nailPoints[i] != null) nailPoints[i].Driven -= OnNailDriven;
        }
    }

    /// <summary>Tuỳ chọn: lý do CHƯA cho vá (null = được vá). Vd lỗ thủng ở lối đi: phía sau còn việc / còn người.</summary>
    public System.Func<string> SealBlocker;

    /// <summary>Đúng loại tấm nhưng chưa được vá: lý do hiện cho người chơi (null nếu không bị chặn).</summary>
    public string BlockReason(PickableItem item) =>
        State == SlotState.Empty && item != null && item.itemId == requiredPanelId && SealBlocker != null ? SealBlocker() : null;

    public bool CanAccept(PickableItem item)
    {
        return State == SlotState.Empty
            && item != null
            && item.itemId == requiredPanelId
            && (SealBlocker == null || SealBlocker() == null);
    }

    public void ShowPreview(bool show)
    {
        SetPreview(show && State == SlotState.Empty);
    }

    /// <summary>Đặt tấm tường vào ô. Tấm tường đã được PlayerInteract buông khỏi tay.</summary>
    public void Place(GameObject panel)
    {
        if (panel == null || State != SlotState.Empty) return;

        State = SlotState.Placed;
        PlayerSfx.Play(PlayerSfx.PanelPlace, snapPoint != null ? snapPoint.position : transform.position, 0.9f, 14f);
        SetPreview(false);

        if (panel.TryGetComponent(out Rigidbody rb))
        {
            rb.isKinematic = true;
            rb.useGravity = false;
        }

        panel.transform.SetPositionAndRotation(snapPoint.position, snapPoint.rotation);
        if (rb != null)
        {
            // Rigidbody nội suy (Interpolate) sẽ kéo Transform về vị trí cũ (trong tay) ở frame sau
            // nếu chỉ đổi Transform -> đặt luôn vị trí Rigidbody và tắt nội suy cho tấm đã lắp
            rb.interpolation = RigidbodyInterpolation.None;
            rb.position = snapPoint.position;
            rb.rotation = snapPoint.rotation;
        }

        // Không cho nhặt lại: bỏ PickableItem và chuyển sang layer "đã lắp"
        if (panel.TryGetComponent(out PickableItem item)) Destroy(item);

        int layer = LayerMask.NameToLayer(placedLayerName);
        panel.SetLayerRecursive(layer == -1 ? 0 : layer);

        for (int i = 0; i < nailPoints.Length; i++)
        {
            if (nailPoints[i] != null) nailPoints[i].gameObject.SetActive(true);
        }

        onPanelPlaced.Invoke();

        if (remainingNails <= 0) Secure(); // slot không yêu cầu đinh
    }

    private void OnNailDriven(NailPoint nail)
    {
        remainingNails--;
        if (remainingNails <= 0 && State == SlotState.Placed) Secure();
    }

    private void Secure()
    {
        State = SlotState.Secured;
        PlayerSfx.Play(PlayerSfx.PanelDone, transform.position, 0.6f, 10f, 0.02f);
        RenovationManager.CompleteTask(reward);
        onSecured.Invoke();
    }

    private void SetPreview(bool on)
    {
        if (previewGhost != null && previewGhost.activeSelf != on)
            previewGhost.SetActive(on);
    }
}