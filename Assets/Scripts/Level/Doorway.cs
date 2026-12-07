using UnityEngine;

/// <summary>
/// "Ổ cắm" cửa của một RoomModule. Generator ghép hai phòng bằng cách cho hai Doorway
/// trùng vị trí và quay mặt vào nhau.
///
/// Transform: đặt ở mép sàn (y = 0), trục Z (forward) hướng RA NGOÀI phòng.
/// Khi được nối: bật showWhenOpen (khung cửa, cánh cửa...) và tắt showWhenSealed.
/// Khi bị bịt (không nối với phòng nào): ngược lại, tấm tường bịt lỗ cửa hiện ra.
/// </summary>
public class Doorway : MonoBehaviour
{
    public enum DoorwayType { Standard, Wide }

    [Tooltip("Chỉ nối với Doorway cùng loại")]
    [SerializeField] private DoorwayType type = DoorwayType.Standard;
    [SerializeField] private Vector2 size = new Vector2(RoomGrid.DoorWidth, RoomGrid.DoorHeight);

    [Header("Trạng thái")]
    [Tooltip("Bật khi cửa được nối (khung cửa, cánh cửa...)")]
    [SerializeField] private GameObject[] showWhenOpen = new GameObject[0];
    [Tooltip("Bật khi cửa bị bịt (tấm tường lấp lỗ cửa)")]
    [SerializeField] private GameObject[] showWhenSealed = new GameObject[0];

    public DoorwayType Type => type;
    public Vector2 Size => size;
    public RoomModule Room { get; private set; }

    /// <summary>Doorway của phòng bên kia (null nếu chưa nối / đã bịt).</summary>
    public Doorway ConnectedTo { get; private set; }
    public bool IsConnected => ConnectedTo != null;

    /// <summary>Lối này bị Breakable Wall chắn -> không gắn cửa (DoorPlacer bỏ qua).</summary>
    public bool Blocked { get; private set; }

    /// <summary>Cánh cửa (DragDoor) đang gắn ở lối này (dùng chung cho cả 2 phía), null nếu không có.</summary>
    public GameObject Door { get; private set; }

    public void SetDoor(GameObject door)
    {
        Door = door;
        if (ConnectedTo != null) ConnectedTo.Door = door;
    }

    /// <summary>Đánh dấu lối bị tường chắn (cả 2 phía) và gỡ cửa nếu lỡ gắn trước đó.</summary>
    public void MarkBlocked()
    {
        Blocked = true;
        if (Door != null) Destroy(Door);
        Door = null;
        if (ConnectedTo == null) return;
        ConnectedTo.Blocked = true;
        ConnectedTo.Door = null;
    }

    /// <summary>Hướng ra ngoài phòng, đã làm phẳng trên mặt phẳng XZ.</summary>
    public Vector3 Outward
    {
        get
        {
            Vector3 f = transform.forward;
            f.y = 0f;
            return f.sqrMagnitude > 0.0001f ? f.normalized : Vector3.forward;
        }
    }

    private void Awake()
    {
        if (Room == null) Room = GetComponentInParent<RoomModule>();
    }

    internal void SetRoom(RoomModule room) => Room = room;

    public bool CanConnect(Doorway other) =>
        other != null && other != this && !IsConnected && !other.IsConnected && other.type == type;

    /// <summary>Nối hai cửa với nhau (cả hai phía).</summary>
    public void Connect(Doorway other)
    {
        if (other == null) return;

        ConnectedTo = other;
        other.ConnectedTo = this;

        ApplyState(true);
        other.ApplyState(true);
    }

    /// <summary>Huỷ nối và bịt cả hai phía (dùng khi generator phải quay lui).</summary>
    public void Disconnect()
    {
        Doorway other = ConnectedTo;
        ConnectedTo = null;
        ApplyState(false);

        if (other != null && other.ConnectedTo == this)
        {
            other.ConnectedTo = null;
            other.ApplyState(false);
        }
    }

    /// <summary>Bịt cửa không dùng tới.</summary>
    public void Seal()
    {
        if (IsConnected) Disconnect();
        else ApplyState(false);
    }

    private void ApplyState(bool open)
    {
        SetAll(showWhenOpen, open);
        SetAll(showWhenSealed, !open);
    }

    private static void SetAll(GameObject[] objects, bool active)
    {
        if (objects == null) return;
        for (int i = 0; i < objects.Length; i++)
        {
            if (objects[i] != null) objects[i].SetActive(active);
        }
    }

#if UNITY_EDITOR
    public void EditorSetup(DoorwayType doorType, Vector2 doorSize, GameObject[] open, GameObject[] sealedObjs)
    {
        type = doorType;
        size = doorSize;
        showWhenOpen = open ?? new GameObject[0];
        showWhenSealed = sealedObjs ?? new GameObject[0];
    }

    private void OnDrawGizmos()
    {
        Matrix4x4 old = Gizmos.matrix;
        Gizmos.matrix = transform.localToWorldMatrix;

        Gizmos.color = Application.isPlaying && IsConnected
            ? new Color(0.2f, 1f, 0.3f, 0.9f)
            : new Color(1f, 0.8f, 0.1f, 0.9f);

        // Khung cửa
        Gizmos.DrawWireCube(new Vector3(0f, size.y * 0.5f, 0f), new Vector3(size.x, size.y, 0.05f));

        // Mũi tên hướng ra ngoài
        Vector3 a = new Vector3(0f, 0.3f, 0f);
        Vector3 b = a + Vector3.forward * 1f;
        Gizmos.DrawLine(a, b);
        Gizmos.DrawLine(b, b + new Vector3(0.2f, 0f, -0.25f));
        Gizmos.DrawLine(b, b + new Vector3(-0.2f, 0f, -0.25f));

        Gizmos.matrix = old;
    }
#endif
}
