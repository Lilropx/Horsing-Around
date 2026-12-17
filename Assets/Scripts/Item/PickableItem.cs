using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class PickableItem : Interactable
{
    [Tooltip("Khớp với Repairable.requiredItemId / WallSlot.requiredPanelId. Vd: plank, wall_panel")]
    public string itemId;

    [Tooltip("Icon hiện trong ô túi đồ. Để trống = hiện tên")]
    public Sprite icon;

    [Header("Tư thế khi cầm (so với HoldArea trước camera)")]
    [Tooltip("Dời vị trí khi cầm (m, theo trục camera: phải / lên / trước)")]
    public Vector3 holdOffset;
    [Tooltip("Xoay khi cầm (độ). Vd đồ dài thì nghiêng tới trước cho trọn trong tầm nhìn")]
    public Vector3 holdEuler;

    /// <summary>Tên hiện trên HUD.</summary>
    public string DisplayName => string.IsNullOrEmpty(promptMessage) ? gameObject.name : promptMessage;

    private Rigidbody body;

    /// <summary>Rơi khỏi bản đồ (lọt sàn / bị đẩy văng xuyên tường) thì đưa về cạnh người chơi.</summary>
    private float nextImpactCheck;

    private void FixedUpdate()
    {
        // Ném trúng quái (host / chơi đơn): gây đòn + choáng (MonsterHits)
        if (body == null) body = GetComponent<Rigidbody>();
        if (body != null) nextImpactCheck = MonsterHits.CheckImpact(body, nextImpactCheck); // tự thoát sớm khi bay chậm < 4 m/s

        if (transform.position.y > -20f) return;
        if (body == null) body = GetComponent<Rigidbody>();
        if (body == null || body.isKinematic) return;
        PlayerMotor p = FindFirstObjectByType<PlayerMotor>();
        if (p == null) return;
        body.linearVelocity = Vector3.zero;
        body.angularVelocity = Vector3.zero;
        body.position = p.transform.position + p.transform.forward * 0.8f + Vector3.up * 1.2f;
    }

    private void Start()
    {
        if (itemId == TrashBin.BagId) TaskTell.Add(gameObject, TaskTell.Kind.Flies, () => this != null); // ruồi bay quanh túi rác
    }

    private void Awake()
    {
        // Chỉ lấy tên object nếu chưa nhập prompt trong Inspector
        if (string.IsNullOrEmpty(promptMessage))
            promptMessage = gameObject.name;
    }
}
