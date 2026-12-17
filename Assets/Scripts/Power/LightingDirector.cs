using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

/// <summary>
/// Dàn dựng ánh sáng cho căn nhà vừa sinh:
///  - Chọn vài phòng HỎNG ĐÈN (tối hẳn cả màn, công tắc vô dụng).
///  - Có thể bắt đầu màn trong tình trạng MẤT ĐIỆN toàn nhà -> nhiệm vụ quan trọng "tìm cầu dao";
///    phòng cầu dao có đèn khẩn cấp đỏ nhấp nháy để dễ tìm.
///  - Đặt công tắc đèn cạnh cửa vào của mỗi phòng (hành lang không có công tắc).
///  - Rải pin đèn pin.
///  - Mỗi khi nhà cần reset cầu dao (mất điện / quái phá đèn) -> thêm nhiệm vụ, reset xong -> hoàn thành.
/// Mật độ dùng Vector2: x = độ khó 0, y = độ khó 1.
/// </summary>
[DefaultExecutionOrder(-50)] // sau PowerSystem, trước RenovationDirector (nhiệm vụ điện hiện đầu danh sách)
public class LightingDirector : MonoBehaviour
{
    [SerializeField] private LevelGenerator levelGenerator;

    [Header("Prefab")]
    [SerializeField] private GameObject lightSwitchPrefab;
    [SerializeField] private GameObject batteryPrefab;
    public GameObject BatteryPrefab => batteryPrefab;

    [Header("Phòng tối hẳn (x = độ khó 0, y = độ khó 1)")]
    [Tooltip("Xác suất mỗi phòng thường bị hỏng đèn")]
    [SerializeField] private Vector2 darkRoomChance = new Vector2(0.15f, 0.4f);

    [Header("Mất điện đầu màn")]
    [SerializeField] private Vector2 blackoutChance = new Vector2(0.15f, 0.5f);
    [Tooltip("Test: luôn mất điện đầu màn")]
    [SerializeField] private bool forceBlackout;
    [Tooltip("Test: không bao giờ mất điện đầu màn")]
    [SerializeField] private bool neverBlackout;

    [Header("Pin đèn pin")]
    [Tooltip("Số cục pin rải trong nhà (x = độ khó 0, y = độ khó 1)")]
    [SerializeField] private Vector2 batteryCount = new Vector2(6f, 3f);

    [Header("Nhiệm vụ")]
    [SerializeField] private string powerQuestTitle = "[!] Restore power: find the fuse box";
    [SerializeField] private string resetQuestTitle = "[!] Reset the fuse box";

    public bool StartedInBlackout { get; private set; }

    private Random rng;
    private string activeQuestId;
    private int questCounter;
    private bool lastNeedsReset;
    private readonly List<RoomSpawnPoint> tmp = new List<RoomSpawnPoint>();

    private void OnEnable()
    {
        if (levelGenerator == null) levelGenerator = FindFirstObjectByType<LevelGenerator>();
        if (levelGenerator == null) return;
        levelGenerator.Populate += OnPopulate;
        levelGenerator.Generated += OnGenerated;
    }

    private void OnDisable()
    {
        if (levelGenerator == null) return;
        levelGenerator.Populate -= OnPopulate;
        levelGenerator.Generated -= OnGenerated;
    }

    private void OnPopulate(LevelGenerator gen)
    {
        if (!Application.isPlaying) return;
        PowerSystem power = PowerSystem.Instance;
        if (power == null) return;

        power.Prepare(gen);
        rng = new Random(gen.Seed ^ 0x11A4);
        float diff = gen.Difficulty;
        activeQuestId = null;
        lastNeedsReset = false;

        // 1. Phòng hỏng đèn
        int dark = 0;
        foreach (RoomModule room in gen.Rooms)
        {
            if (room.Category != RoomModule.RoomCategory.Room) continue;
            if (rng.NextDouble() < Mathf.Lerp(darkRoomChance.x, darkRoomChance.y, diff))
            {
                power.SetRoomBroken(room, true);
                dark++;
            }
        }

        // 2. Công tắc
        int switches = 0;
        if (lightSwitchPrefab != null)
        {
            foreach (RoomModule room in gen.Rooms)
            {
                if (room.Category == RoomModule.RoomCategory.Corridor) continue;
                if (PlaceSwitch(room)) switches++;
            }
        }

        // 3. Pin
        int batteries = PlaceBatteries(gen, Mathf.RoundToInt(Mathf.Lerp(batteryCount.x, batteryCount.y, diff)));

        // 4. Mất điện đầu màn (nhiệm vụ thêm ngay để nằm đầu danh sách)
        bool randomBlackout = !neverBlackout && (forceBlackout || rng.NextDouble() < Mathf.Lerp(blackoutChance.x, blackoutChance.y, diff));
        LevelPlan.Recipe plan = LevelPlan.Active; // level có công thức: mất điện cả nhà hay không do thiết kế quyết định, không bốc ngẫu nhiên
        StartedInBlackout = plan != null ? plan.darkness == LevelPlan.Darkness.Blackout : randomBlackout;
        if (StartedInBlackout) OpenPowerQuest(powerQuestTitle);

        // 5. Collider nội thất bám sát hình (sau khi dựng ngăn kéo / cánh tủ, trước khi bake NavMesh)
        int fitted = FurnitureColliders.Fit(gen);

        Debug.Log($"[LightingDirector] phòng tối {dark}, công tắc {switches}, pin {batteries}, mất điện đầu màn: {StartedInBlackout}, nội thất bám hình: {fitted}", this);
    }

    private void OnGenerated(LevelGenerator gen)
    {
        if (!Application.isPlaying) return;
        HouseClock.Begin(gen); // đồng hồ ca làm (mọi máy; host tính giờ)
        if (PowerSystem.Instance == null) return;

        if (StartedInBlackout)
        {
            PowerSystem.Instance.TripBreaker();
            ScreenOverlay.Instance.Toast("The power is out! Find the fuse box - follow the red light", 5f);
        }
        lastNeedsReset = PowerSystem.Instance.NeedsReset;
    }

    private void Update()
    {
        PowerSystem power = PowerSystem.Instance;
        if (power == null) return;

        bool needs = power.NeedsReset;
        if (needs == lastNeedsReset) return;
        lastNeedsReset = needs;

        if (needs) OpenPowerQuest(power.PowerOn ? resetQuestTitle : powerQuestTitle);
        else if (activeQuestId != null)
        {
            QuestLog.Instance?.Complete(activeQuestId);
            activeQuestId = null;
        }
    }

    private void OpenPowerQuest(string title)
    {
        if (activeQuestId != null || QuestLog.Instance == null) return;
        questCounter++;
        activeQuestId = questCounter == 1 ? "restore_power" : $"restore_power_{questCounter}";
        QuestLog.Instance.AddQuest(activeQuestId, title, 1);
    }

    // ================================================================ Công tắc

    /// <summary>Đặt công tắc trên tường, cạnh cửa vào phòng (cửa nối về phía sảnh).</summary>
    private bool PlaceSwitch(RoomModule room)
    {
        Doorway entrance = null;
        foreach (Doorway d in room.Doorways)
        {
            if (d == null || !d.IsConnected) continue;
            RoomModule other = d.ConnectedTo.Room;
            if (entrance == null || (other != null && other.Depth < room.Depth)) entrance = d;
        }
        if (entrance == null) return false;

        Vector3 outward = entrance.Outward;
        Vector3 along = Vector3.Cross(Vector3.up, outward).normalized;
        Vector3 pos = entrance.transform.position
                      - outward * (RoomGrid.WallThickness + 0.005f)                // mặt trong tường
                      + along * (RoomGrid.DoorWidth * 0.5f + 0.35f)                // cạnh khung cửa
                      + Vector3.up * 1.3f;

        GameObject go = Instantiate(lightSwitchPrefab, pos, Quaternion.LookRotation(outward, Vector3.up), room.transform);
        go.name = "LightSwitch";
        if (go.TryGetComponent(out LightSwitch sw)) sw.Room = room;
        return true;
    }

    // ================================================================ Pin

    private int PlaceBatteries(LevelGenerator gen, int count)
    {
        // Ngăn kéo / cánh tủ mở được (luôn dựng, kể cả khi không có pin)
        Physics.SyncTransforms();
        List<StorageCompartment> storage = FurnitureStorage.SetupAll(gen.Rooms);
        if (batteryPrefab == null || count <= 0) return 0;

        int placedTotal = 0;
        // 1) Khoảng nửa số pin giấu trong ngăn kéo / tủ (+1 thưởng cho người chịu lục lọi)
        var hiddenSpots = new List<StorageCompartment>();
        foreach (StorageCompartment s in storage)
            if (s != null && (gen.StartRoom == null || !s.transform.IsChildOf(gen.StartRoom.transform))) hiddenSpots.Add(s);
        for (int i = hiddenSpots.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (hiddenSpots[i], hiddenSpots[j]) = (hiddenSpots[j], hiddenSpots[i]); }
        int hidden = Mathf.Min(hiddenSpots.Count, Mathf.RoundToInt(count * 0.5f) + 1);
        for (int i = 0; i < hidden; i++)
        {
            GameObject b = Instantiate(batteryPrefab);
            b.name = "Battery";
            if (b.TryGetComponent(out BatteryPickup bp)) bp.MakeStill();
            FurnitureStorage.PutInside(hiddenSpots[i], b, rng);
            placedTotal++;
        }
        int remaining = count - Mathf.Max(0, hidden - 1);

        // 2) Khoảng 1/3 nằm trên mặt bàn, tủ đầu giường, kệ...
        var surfaces = new List<Transform>();
        foreach (RoomModule room in gen.Rooms)
            if (room != null && room != gen.StartRoom) surfaces.AddRange(FurnitureStorage.SurfacesIn(room));
        for (int i = surfaces.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (surfaces[i], surfaces[j]) = (surfaces[j], surfaces[i]); }
        int onTop = Mathf.Min(surfaces.Count, Mathf.RoundToInt(remaining * 0.45f));
        int topPlaced = 0;
        foreach (Transform s in surfaces)
        {
            if (topPlaced >= onTop) break;
            if (!FurnitureStorage.TryTopSpot(s, rng, out Vector3 top)) continue;
            GameObject b = Instantiate(batteryPrefab, top + Vector3.up * 0.01f, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f));
            b.transform.SetParent(s, true); // giữ đúng kích thước dù model nội thất có scale
            b.name = "Battery";
            if (b.TryGetComponent(out BatteryPickup bp)) bp.MakeStill();
            Physics.SyncTransforms();
            topPlaced++;
        }
        placedTotal += topPlaced;
        count = remaining - topPlaced; // 3) còn lại rải trên sàn như cũ
        if (count <= 0) return placedTotal;

        var points = new List<RoomSpawnPoint>();
        foreach (RoomModule room in gen.Rooms)
        {
            if (room == gen.StartRoom) continue;
            room.GetSpawnPoints(RoomSpawnPoint.SpawnType.FloorTask, tmp);
            points.AddRange(tmp);
            room.GetSpawnPoints(RoomSpawnPoint.SpawnType.Prop, tmp);
            points.AddRange(tmp);
        }

        for (int i = points.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (points[i], points[j]) = (points[j], points[i]);
        }

        int placed = 0;
        foreach (RoomSpawnPoint p in points)
        {
            if (placed >= count) break;
            if (p == null || p.Used) continue;

            // Lệch khỏi tâm điểm để không trùng vết bẩn / đồ đặt sau
            Vector3 pos = p.transform.position + p.transform.right * 0.45f + Vector3.up * 0.02f;
            GameObject b = Instantiate(batteryPrefab, pos, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f), p.transform.parent);
            b.name = "Battery";
            p.Used = true;
            placed++;
        }
        return placed + placedTotal;
    }
}
