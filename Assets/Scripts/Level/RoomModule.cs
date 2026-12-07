using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Một phòng làm sẵn (prefab) để generator ghép thành căn nhà.
///
/// Quy ước (xem RoomGrid):
/// - Pivot = tâm sàn, y = 0. Kích thước = sizeInCells * RoomGrid.CellSize.
/// - Các Doorway con nằm trên mép phòng, forward hướng ra ngoài.
/// - Các RoomSpawnPoint con là chỗ để Director đặt việc / quái / đồ vật.
/// - Chỉ xoay quanh trục Y theo bội số 90 độ.
/// </summary>
[DisallowMultipleComponent]
public class RoomModule : MonoBehaviour
{
    public enum RoomCategory
    {
        Start,     // sảnh vào, nơi người chơi xuất hiện + container rác
        Corridor,  // hành lang: nối phòng, ít việc
        Room,      // phòng thường: nhiều việc
        Special,   // phòng đặc biệt (hầm cầu dao, phòng của con ma...)
    }

    /// <summary>Chủ đề phòng: quyết định bảng màu (RoomPainter) và đồ nội thất (RoomModuleBuilder).</summary>
    public enum RoomTheme
    {
        Generic, Foyer, Hallway, LivingRoom, Bedroom, Bathroom, Kitchen, Dining, Study, Storage, Utility,
    }

    [Header("Thông tin")]
    [SerializeField] private RoomCategory category = RoomCategory.Room;
    [SerializeField] private Vector2Int sizeInCells = new Vector2Int(2, 2);
    [SerializeField, Min(1f)] private float height = RoomGrid.WallHeight;
    [SerializeField] private RoomTheme theme = RoomTheme.Generic;

    [Header("Luật sinh map")]
    [Tooltip("Trọng số khi chọn ngẫu nhiên (càng lớn càng hay xuất hiện)")]
    [SerializeField, Min(0f)] private float weight = 1f;
    [Tooltip("Khoảng cách (số phòng) tối thiểu tính từ sảnh vào")]
    [SerializeField, Min(0)] private int minDepth = 0;
    [Tooltip("Khoảng cách tối đa tính từ sảnh vào")]
    [SerializeField, Min(0)] private int maxDepth = 99;
    [Tooltip("Số lần tối đa xuất hiện trong một map. 0 = không giới hạn")]
    [SerializeField, Min(0)] private int maxPerLevel = 0;
    [Tooltip("Độ khó tối thiểu để phòng này được dùng (0..1)")]
    [SerializeField, Range(0f, 1f)] private float minDifficulty = 0f;

    [Header("Tham chiếu (bấm 'Tự tìm' trong Inspector)")]
    [SerializeField] private Doorway[] doorways = new Doorway[0];
    [SerializeField] private RoomSpawnPoint[] spawnPoints = new RoomSpawnPoint[0];
    [SerializeField] private Light[] roomLights = new Light[0];

    public RoomCategory Category => category;
    public RoomTheme Theme => theme;
    public Vector2Int SizeInCells => sizeInCells;
    public float Weight => weight;
    public int MinDepth => minDepth;
    public int MaxDepth => maxDepth;
    public int MaxPerLevel => maxPerLevel;
    public float MinDifficulty => minDifficulty;
    public IReadOnlyList<Doorway> Doorways => doorways;
    public IReadOnlyList<RoomSpawnPoint> SpawnPoints => spawnPoints;
    public IReadOnlyList<Light> Lights => roomLights;

    /// <summary>Số phòng tính từ sảnh vào (generator gán).</summary>
    public int Depth { get; set; }

    /// <summary>Kích thước thật (mét) trong không gian local.</summary>
    public Vector3 Size => new Vector3(sizeInCells.x * RoomGrid.CellSize, height, sizeInCells.y * RoomGrid.CellSize);

    /// <summary>Hộp bao trong không gian local (pivot = tâm sàn).</summary>
    public Bounds LocalBounds => new Bounds(new Vector3(0f, height * 0.5f, 0f), Size);

    private void Awake()
    {
        for (int i = 0; i < doorways.Length; i++)
        {
            if (doorways[i] != null) doorways[i].SetRoom(this);
        }
    }

    // ---------------------------------------------------------------- Ghép phòng

    /// <summary>
    /// Xoay + dời phòng này sao cho myDoor trùng vị trí với target và quay mặt vào nhau.
    /// Chưa gọi Connect: generator kiểm tra chồng lấn trước rồi mới nối.
    /// </summary>
    public void AlignTo(Doorway myDoor, Doorway target)
    {
        int index = System.Array.IndexOf(doorways, myDoor);
        if (index < 0)
        {
            Debug.LogError($"{name}: Doorway {myDoor.name} không thuộc phòng này.", this);
            return;
        }

        ComputePlacement(index, target, out Vector3 position, out Quaternion rotation);
        transform.SetPositionAndRotation(position, rotation);
    }

    /// <summary>
    /// Tính vị trí/hướng của phòng (gốc) để cửa doorIndex khớp với target, KHÔNG cần Instantiate.
    /// Gọi được trên chính prefab asset: generator dùng để thử chỗ đặt trước, đặt được mới tạo phòng.
    /// </summary>
    public void ComputePlacement(int doorIndex, Doorway target, out Vector3 position, out Quaternion rotation)
    {
        Doorway door = doorways[doorIndex];

        // Tư thế cửa trong không gian local của phòng
        Vector3 localPos = transform.InverseTransformPoint(door.transform.position);
        Vector3 localOut = transform.InverseTransformDirection(door.transform.forward);
        localOut.y = 0f;
        localOut.Normalize();

        // Xoay quanh Y để cửa của phòng này quay mặt vào target, làm tròn về bội số 90 độ
        float angle = Vector3.SignedAngle(localOut, -target.Outward, Vector3.up);
        angle = Mathf.Round(angle / 90f) * 90f;
        rotation = Quaternion.AngleAxis(angle, Vector3.up);

        position = target.transform.position - rotation * localPos;
    }

    /// <summary>Hộp bao trong không gian world (đúng với xoay bội số 90 độ quanh Y).</summary>
    public Bounds GetWorldBounds() => GetWorldBounds(transform.position, transform.rotation);

    /// <summary>Hộp bao nếu phòng được đặt ở position/rotation (dùng để thử trước khi tạo).</summary>
    public Bounds GetWorldBounds(Vector3 position, Quaternion rotation)
    {
        Bounds local = LocalBounds;
        Vector3 c = position + rotation * local.center;
        Vector3 e = local.extents;

        // Với xoay 90 độ, trục X/Z có thể đổi chỗ cho nhau
        Vector3 right = rotation * Vector3.right;
        Vector3 up = rotation * Vector3.up;
        Vector3 fwd = rotation * Vector3.forward;
        Vector3 worldExt = new Vector3(
            Mathf.Abs(right.x) * e.x + Mathf.Abs(up.x) * e.y + Mathf.Abs(fwd.x) * e.z,
            Mathf.Abs(right.y) * e.x + Mathf.Abs(up.y) * e.y + Mathf.Abs(fwd.y) * e.z,
            Mathf.Abs(right.z) * e.x + Mathf.Abs(up.z) * e.y + Mathf.Abs(fwd.z) * e.z);

        return new Bounds(c, worldExt * 2f);
    }

    /// <summary>
    /// Hai phòng có đè lên nhau không. Thu nhỏ hộp một chút để hai phòng
    /// chỉ chạm mép (dùng chung tường) không bị tính là chồng lấn.
    /// </summary>
    public bool Overlaps(RoomModule other, float shrink = 0.1f)
    {
        Bounds a = GetWorldBounds();
        Bounds b = other.GetWorldBounds();
        a.Expand(-shrink * 2f);
        b.Expand(-shrink * 2f);
        return a.Intersects(b);
    }

    public bool Overlaps(Bounds worldBounds, float shrink = 0.1f)
    {
        Bounds a = GetWorldBounds();
        a.Expand(-shrink * 2f);
        return a.Intersects(worldBounds);
    }

    /// <summary>Bịt mọi cửa chưa được nối. Gọi sau khi generator ghép xong.</summary>
    public void SealUnusedDoorways()
    {
        for (int i = 0; i < doorways.Length; i++)
        {
            if (doorways[i] != null && !doorways[i].IsConnected) doorways[i].Seal();
        }
    }

    public int IndexOf(Doorway door) => System.Array.IndexOf(doorways, door);

    public int CountFreeDoorways()
    {
        int n = 0;
        for (int i = 0; i < doorways.Length; i++)
        {
            if (doorways[i] != null && !doorways[i].IsConnected) n++;
        }
        return n;
    }

    public void GetFreeDoorways(List<Doorway> result)
    {
        result.Clear();
        for (int i = 0; i < doorways.Length; i++)
        {
            if (doorways[i] != null && !doorways[i].IsConnected) result.Add(doorways[i]);
        }
    }

    // ---------------------------------------------------------------- Spawn point

    public void GetSpawnPoints(RoomSpawnPoint.SpawnType type, List<RoomSpawnPoint> result, bool onlyUnused = true)
    {
        result.Clear();
        for (int i = 0; i < spawnPoints.Length; i++)
        {
            RoomSpawnPoint p = spawnPoints[i];
            if (p == null || p.type != type) continue;
            if (onlyUnused && p.Used) continue;
            result.Add(p);
        }
    }

    // ---------------------------------------------------------------- Đèn

    /// <summary>Bật/tắt toàn bộ đèn phòng (cầu dao, quái sợ sáng...).</summary>
    public void SetLightsOn(bool on)
    {
        for (int i = 0; i < roomLights.Length; i++)
        {
            if (roomLights[i] != null) roomLights[i].enabled = on;
        }
    }

    public bool AnyLightOn()
    {
        for (int i = 0; i < roomLights.Length; i++)
        {
            if (roomLights[i] != null && roomLights[i].enabled) return true;
        }
        return false;
    }

#if UNITY_EDITOR
    /// <summary>Tự tìm Doorway / SpawnPoint / Light trong các object con.</summary>
    public void EditorCollectReferences()
    {
        doorways = GetComponentsInChildren<Doorway>(true);
        spawnPoints = GetComponentsInChildren<RoomSpawnPoint>(true);
        // Đèn khẩn cấp chạy pin riêng, không thuộc đèn phòng
        var list = new List<Light>(GetComponentsInChildren<Light>(true));
        list.RemoveAll(l => l.GetComponent<EmergencyBeacon>() != null);
        roomLights = list.ToArray();
    }

    public void EditorSetup(RoomCategory cat, Vector2Int cells, float weightValue, int minD, int maxD, int maxCount)
    {
        category = cat;
        sizeInCells = cells;
        height = RoomGrid.WallHeight;
        weight = weightValue;
        minDepth = minD;
        maxDepth = maxD;
        maxPerLevel = maxCount;
    }

    public void EditorSetTheme(RoomTheme value) => theme = value;

    private void OnValidate()
    {
        sizeInCells.x = Mathf.Max(1, sizeInCells.x);
        sizeInCells.y = Mathf.Max(1, sizeInCells.y);
        if (maxDepth < minDepth) maxDepth = minDepth;
    }

    private void OnDrawGizmos()
    {
        Matrix4x4 old = Gizmos.matrix;
        Gizmos.matrix = transform.localToWorldMatrix;

        Bounds b = LocalBounds;
        Gizmos.color = category switch
        {
            RoomCategory.Start => new Color(0.2f, 1f, 0.3f, 0.6f),
            RoomCategory.Corridor => new Color(0.6f, 0.6f, 0.6f, 0.6f),
            RoomCategory.Special => new Color(0.8f, 0.3f, 1f, 0.6f),
            _ => new Color(0.3f, 0.7f, 1f, 0.6f),
        };
        Gizmos.DrawWireCube(b.center, b.size);

        Gizmos.matrix = old;
    }

    private void OnDrawGizmosSelected()
    {
        // Lưới ô trên sàn
        Matrix4x4 old = Gizmos.matrix;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(1f, 1f, 1f, 0.25f);

        Vector3 s = Size;
        for (int x = 0; x <= sizeInCells.x; x++)
        {
            float px = -s.x * 0.5f + x * RoomGrid.CellSize;
            Gizmos.DrawLine(new Vector3(px, 0.02f, -s.z * 0.5f), new Vector3(px, 0.02f, s.z * 0.5f));
        }
        for (int z = 0; z <= sizeInCells.y; z++)
        {
            float pz = -s.z * 0.5f + z * RoomGrid.CellSize;
            Gizmos.DrawLine(new Vector3(-s.x * 0.5f, 0.02f, pz), new Vector3(s.x * 0.5f, 0.02f, pz));
        }

        Gizmos.matrix = old;
    }
#endif
}
