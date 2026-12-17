using System;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.Events;
using Random = System.Random;

/// <summary>
/// Sinh căn nhà bằng cách ghép các RoomModule theo seed + độ khó.
///
/// Thuật toán:
///  1. Đặt phòng Start ở vị trí của generator.
///  2. Lặp: lấy ngẫu nhiên 1 cửa còn trống, chọn phòng theo trọng số + luật (độ sâu, độ khó,
///     giới hạn số lượng, xen kẽ hành lang/phòng), thử từng cửa của phòng đó. Phòng chỉ được
///     tạo khi hộp bao không đè lên phòng nào (tính trước trên prefab, không Instantiate thử).
///  3. Đặt các phòng bắt buộc (requiredRooms) nếu còn thiếu.
///  4. Bịt đầu hành lang cụt bằng phòng có ít cửa.
///  5. Nối các cặp cửa tình cờ trùng nhau (tạo vòng, map đỡ tuyến tính).
///  6. Bịt mọi cửa còn trống, bake NavMesh, đưa người chơi tới PlayerSpawn.
///
/// Cùng seed + cùng độ khó + cùng RoomModuleSet => cùng một căn nhà (co-op sau này chỉ cần đồng bộ seed).
/// </summary>
public class LevelGenerator : MonoBehaviour
{
    [Header("Nguồn phòng")]
    [SerializeField] private RoomModuleSet roomSet;
    [Tooltip("Mỗi phòng trong danh sách này phải xuất hiện ít nhất 1 lần (vd: phòng cầu dao)")]
    [SerializeField] private List<RoomModule> requiredRooms = new List<RoomModule>();

    [Header("Seed & độ khó")]
    [SerializeField] private bool randomSeed = true;
    [SerializeField] private int seed = 12345;
    [SerializeField, Range(0f, 1f)] private float difficulty = 0.3f;

    [Header("Kích thước nhà (số phòng, KHÔNG tính hành lang bịt đầu)")]
    [Tooltip("Số phòng khi độ khó = 0")]
    [SerializeField, Min(2)] private int minRooms = 5;
    [Tooltip("Số phòng khi độ khó = 1")]
    [SerializeField, Min(2)] private int maxRooms = 10;
    [Tooltip("Cộng/trừ ngẫu nhiên vào số phòng")]
    [SerializeField, Min(0)] private int roomCountJitter = 1;

    [Header("Bố cục")]
    [Tooltip("Xác suất gắn hành lang vào cửa của PHÒNG (còn lại là phòng)")]
    [SerializeField, Range(0f, 1f)] private float corridorChanceFromRoom = 0.6f;
    [Tooltip("Xác suất gắn hành lang vào cửa của HÀNH LANG")]
    [SerializeField, Range(0f, 1f)] private float corridorChanceFromCorridor = 0.35f;
    [Tooltip("Bịt đầu hành lang cụt bằng một phòng nhỏ")]
    [SerializeField] private bool capDeadEndCorridors = true;
    [Tooltip("Nối các cặp cửa trùng vị trí để tạo vòng")]
    [SerializeField] private bool connectLoops = true;
    [Tooltip("Số lần thử lại với seed phụ nếu nhà quá nhỏ hoặc thiếu phòng bắt buộc")]
    [SerializeField, Range(1, 20)] private int maxGenerationTries = 8;
    [SerializeField, Min(10)] private int maxPlacementAttempts = 500;

    [Header("Sau khi sinh")]
    [SerializeField] private bool generateOnStart = true;
    [Tooltip("Bake NavMesh cho các phòng (để trống = bỏ qua)")]
    [SerializeField] private NavMeshSurface navMeshSurface;
    [Tooltip("Đưa người chơi tới PlayerSpawn của sảnh. Để trống = tự tìm PlayerMotor")]
    [SerializeField] private Transform player;
    [SerializeField] private bool movePlayerToSpawn = true;

    [Header("Debug")]
    [SerializeField] private bool logSummary = true;

    public UnityEvent onGenerated;
    /// <summary>
    /// Phát khi bố cục đã xong nhưng CHƯA bake NavMesh: đặt đồ đạc / vật cản tĩnh ở đây
    /// để NavMesh tính cả chúng (RenovationDirector).
    /// </summary>
    public event Action<LevelGenerator> Populate;
    /// <summary>Phát sau khi sinh xong và đã bake NavMesh (MonsterDirector, PowerSystem...).</summary>
    public event Action<LevelGenerator> Generated;

    public int Seed => seed;
    public float Difficulty => difficulty;
    public RoomModule StartRoom { get; private set; }
    public IReadOnlyList<RoomModule> Rooms => rooms;

    /// <summary>RNG của lần sinh hiện tại. Director dùng tiếp để kết quả vẫn theo seed.</summary>
    public Random Rng { get; private set; }

    private readonly List<RoomModule> rooms = new List<RoomModule>();
    private readonly List<Bounds> placedBounds = new List<Bounds>();
    private readonly List<Doorway> frontier = new List<Doorway>();
    private readonly Dictionary<RoomModule, int> usage = new Dictionary<RoomModule, int>(); // prefab -> số lần
    private readonly Dictionary<RoomModule, RoomModule> sourcePrefab = new Dictionary<RoomModule, RoomModule>();

    private readonly List<RoomModule> candidates = new List<RoomModule>();
    private readonly List<int> doorOrder = new List<int>();

    private Transform levelRoot;

    private const string LevelRootName = "_GeneratedLevel";

    private void Start()
    {
        if (!generateOnStart) return;
        // Online, client vừa được host kéo vào scene: chờ đọc seed của phòng rồi mới sinh (để giống hệt nhà host)
        if (NetSession.WaitingForSeed) StartCoroutine(GenerateWhenSeedKnown());
        else Generate();
    }

    private System.Collections.IEnumerator GenerateWhenSeedKnown()
    {
        float waited = 0f;
        while (NetSession.WaitingForSeed && waited < 20f)
        {
            NetSession.RefreshHouse();
            waited += Time.unscaledDeltaTime;
            yield return null;
        }
        Generate();
    }

    // ================================================================= API

    /// <summary>Sinh với seed hiện tại (hoặc seed ngẫu nhiên nếu randomSeed bật).</summary>
    public void Generate()
    {
        // Online: mọi người sinh cùng một căn nhà theo seed + độ khó của phòng
        if (Application.isPlaying && NetSession.TryGetHouse(out int netSeed, out float netDiff))
        {
            GameSession.PendingSeed = null;
            GameSession.PendingDifficulty = null;
            Generate(netSeed, netDiff);
            return;
        }

        // Restart sau khi chết: chơi lại đúng căn nhà cũ
        if (Application.isPlaying && GameSession.PendingSeed.HasValue)
        {
            int s = GameSession.PendingSeed.Value;
            float d = GameSession.PendingDifficulty ?? difficulty;
            GameSession.PendingSeed = null;
            GameSession.PendingDifficulty = null;
            Generate(s, d);
            return;
        }

        // Nhà mới (Next House): seed ngẫu nhiên nhưng độ khó do màn trước đặt
        if (Application.isPlaying && GameSession.PendingDifficulty.HasValue)
        {
            difficulty = GameSession.PendingDifficulty.Value;
            GameSession.PendingDifficulty = null;
        }

        if (randomSeed) seed = Environment.TickCount & 0x7FFFFFFF;
        Generate(seed, difficulty);
    }

    public void Generate(int newSeed, float newDifficulty)
    {
        seed = newSeed;
        difficulty = Mathf.Clamp01(newDifficulty);

        if (roomSet == null)
        {
            Debug.LogError($"{name}: chưa gán RoomModuleSet.", this);
            return;
        }

        var startPrefabs = new List<RoomModule>();
        roomSet.GetByCategory(RoomModule.RoomCategory.Start, startPrefabs);
        if (startPrefabs.Count == 0)
        {
            Debug.LogError($"{name}: RoomModuleSet không có phòng loại Start.", this);
            return;
        }

        var baseRng = new Random(seed);
        int target = Mathf.RoundToInt(Mathf.Lerp(minRooms, Mathf.Max(minRooms, maxRooms), difficulty))
                     + baseRng.Next(-roomCountJitter, roomCountJitter + 1);
        LevelPlan.Recipe plan = LevelPlan.Active;
        if (plan != null) target = plan.rooms; // căn nhà cốt truyện: số phòng cố định theo thiết kế
        target = Mathf.Max(2, target);

        // Thử lại với seed phụ (vẫn xác định theo seed gốc) nếu kết quả không đạt
        bool ok = false;
        int tries = 0;
        for (; tries < maxGenerationTries && !ok; tries++)
        {
            Rng = new Random(seed + tries * 7919);
            ok = TryGenerate(startPrefabs, target);
        }

        FinishGeneration();

        if (logSummary)
        {
            int corridors = 0;
            foreach (RoomModule r in rooms)
                if (r.Category == RoomModule.RoomCategory.Corridor) corridors++;

            Debug.Log($"[LevelGenerator] seed={seed} độ khó={difficulty:0.00} mục tiêu={target} phòng | " +
                      $"đã đặt {rooms.Count} ({rooms.Count - corridors} phòng, {corridors} hành lang) sau {tries} lần" +
                      (ok ? "" : " (KHÔNG đạt yêu cầu, dùng kết quả cuối)"), this);
        }

        onGenerated.Invoke();
        Generated?.Invoke(this);
    }

    /// <summary>Xoá căn nhà đã sinh.</summary>
    public void Clear()
    {
        rooms.Clear();
        placedBounds.Clear();
        frontier.Clear();
        usage.Clear();
        sourcePrefab.Clear();
        StartRoom = null;

        Transform existing = transform.Find(LevelRootName);
        if (existing != null)
        {
            // Destroy trong Play mode bị hoãn tới cuối frame: tắt + tách ra trước để
            // NavMesh bake ngay sau đó không gom nhầm phòng cũ
            foreach (QuestReportOnDestroy q in existing.GetComponentsInChildren<QuestReportOnDestroy>(true))
                q.Suppress(); // xoá nhà cũ không được tính là hoàn thành nhiệm vụ
            existing.gameObject.SetActive(false);
            existing.SetParent(null);
            DestroySafe(existing.gameObject);
        }
        levelRoot = null;

        if (navMeshSurface != null) navMeshSurface.RemoveData();
    }

    // ================================================================= Sinh

    private bool TryGenerate(List<RoomModule> startPrefabs, int targetRooms)
    {
        Clear();
        levelRoot = new GameObject(LevelRootName).transform;
        levelRoot.SetParent(transform, false);

        // 1. Sảnh vào
        RoomModule startPrefab = PickWeighted(startPrefabs);
        StartRoom = Spawn(startPrefab, transform.position, transform.rotation, 0);
        AddFrontier(StartRoom);

        // 2. Mở rộng
        int attempts = 0;
        while (CountRooms() < targetRooms && frontier.Count > 0 && attempts < maxPlacementAttempts)
        {
            attempts++;

            Doorway door = frontier[Rng.Next(frontier.Count)];
            RoomModule parent = door.Room;

            float corridorChance = parent.Category == RoomModule.RoomCategory.Corridor
                ? corridorChanceFromCorridor
                : corridorChanceFromRoom;

            // Phòng sắp hết chỗ thì ưu tiên hành lang để còn cửa mở rộng tiếp
            if (frontier.Count <= 1) corridorChance = Mathf.Max(corridorChance, 0.75f);

            RoomModule.RoomCategory wanted = Rng.NextDouble() < corridorChance
                ? RoomModule.RoomCategory.Corridor
                : RoomModule.RoomCategory.Room;

            bool placed = TryPlaceFromCategory(door, wanted, parent.Depth + 1)
                          || TryPlaceFromCategory(door, Other(wanted), parent.Depth + 1);

            // Cửa này không gắn được gì thì bỏ (sẽ bị bịt khi kết thúc)
            if (!placed) frontier.Remove(door);
        }

        // 3. Phòng bắt buộc
        bool requiredOk = PlaceRequiredRooms();

        // 4. Bịt đầu hành lang cụt
        if (capDeadEndCorridors) CapDeadEnds(targetRooms);

        int minAcceptable = Mathf.Max(2, Mathf.RoundToInt(targetRooms * 0.75f));
        return requiredOk && CountRooms() >= minAcceptable;
    }

    private void FinishGeneration()
    {
        if (connectLoops) ConnectCoincidentDoorways();

        foreach (RoomModule room in rooms) room.SealUnusedDoorways();

        Populate?.Invoke(this);

        if (navMeshSurface != null)
        {
            navMeshSurface.BuildNavMesh();
        }

        if (movePlayerToSpawn && Application.isPlaying) MovePlayerToSpawn();
    }

    private bool TryPlaceFromCategory(Doorway target, RoomModule.RoomCategory category, int depth)
    {
        GatherCandidates(category, depth, target.Type);

        // Lần lượt bốc theo trọng số, bốc rồi bỏ khỏi danh sách để không thử lại
        while (candidates.Count > 0)
        {
            RoomModule prefab = PickWeighted(candidates);
            candidates.Remove(prefab);

            if (TryPlace(prefab, target, depth)) return true;
        }
        return false;
    }

    private void GatherCandidates(RoomModule.RoomCategory category, int depth, Doorway.DoorwayType doorType)
    {
        candidates.Clear();
        IReadOnlyList<RoomModule> all = roomSet.Rooms;

        for (int i = 0; i < all.Count; i++)
        {
            RoomModule p = all[i];
            if (p == null || p.Category != category) continue;
            if (p.Weight <= 0f) continue;
            if (depth < p.MinDepth || depth > p.MaxDepth) continue;
            if (difficulty < p.MinDifficulty) continue;
            if (p.MaxPerLevel > 0 && UsageOf(p) >= p.MaxPerLevel) continue;
            if (!HasDoorType(p, doorType)) continue;

            candidates.Add(p);
        }
    }

    /// <summary>Thử mọi cửa của prefab (thứ tự ngẫu nhiên). Đặt được thì tạo phòng và nối cửa.</summary>
    private bool TryPlace(RoomModule prefab, Doorway target, int depth)
    {
        doorOrder.Clear();
        for (int i = 0; i < prefab.Doorways.Count; i++)
        {
            Doorway d = prefab.Doorways[i];
            if (d != null && d.Type == target.Type) doorOrder.Add(i);
        }
        Shuffle(doorOrder);

        foreach (int doorIndex in doorOrder)
        {
            prefab.ComputePlacement(doorIndex, target, out Vector3 pos, out Quaternion rot);
            Bounds b = prefab.GetWorldBounds(pos, rot);
            if (OverlapsAny(b)) continue;

            RoomModule room = Spawn(prefab, pos, rot, depth);
            Doorway mine = room.Doorways[doorIndex];
            mine.Connect(target);

            frontier.Remove(target);
            AddFrontier(room);
            return true;
        }
        return false;
    }

    private bool PlaceRequiredRooms()
    {
        bool allOk = true;

        foreach (RoomModule req in requiredRooms)
        {
            if (req == null || UsageOf(req) > 0) continue;

            bool placed = false;
            var doors = new List<Doorway>(frontier);
            Shuffle(doors);

            foreach (Doorway door in doors)
            {
                int depth = door.Room.Depth + 1;
                if (depth < req.MinDepth || depth > req.MaxDepth) continue;
                if (TryPlace(req, door, depth)) { placed = true; break; }
            }

            // Không đặt được thì lần sinh này bị coi là hỏng và Generate tự thử lại với seed phụ;
            // log tóm tắt cuối cùng sẽ báo nếu mọi lần thử đều thất bại
            if (!placed) allOk = false;
        }

        return allOk;
    }

    /// <summary>Hành lang chỉ nối 1 phía là ngõ cụt: cố gắn 1 phòng (ưu tiên phòng ít cửa) vào đó.</summary>
    /// <summary>
    /// Đầu hành lang cụt: nhà còn thiếu phòng (so với số phòng thiết kế) thì gắn thêm phòng; đã đủ thì GỠ nhánh hành lang
    /// cụt đi (playtest 15/12/2026: L19 thiết kế 8 phòng nhưng sinh 10 phòng + 18 hành lang vì đầu cụt nào cũng được gắn phòng).
    /// </summary>
    private void CapDeadEnds(int targetRooms)
    {
        var roomPrefabs = new List<RoomModule>();
        roomSet.GetByCategory(RoomModule.RoomCategory.Room, roomPrefabs);
        roomPrefabs.Sort((a, b) => a.Doorways.Count.CompareTo(b.Doorways.Count));

        // Gỡ hết nhánh cụt khi đã đủ phòng (gỡ 1 đoạn có thể làm đoạn trước nó thành cụt -> lặp)
        for (int pass = 0; pass < 16 && CountRooms() >= targetRooms; pass++)
        {
            bool pruned = false;
            foreach (RoomModule corridor in new List<RoomModule>(rooms))
            {
                if (corridor.Category != RoomModule.RoomCategory.Corridor) continue;
                if (corridor.Doorways.Count - corridor.CountFreeDoorways() > 1) continue;
                RemoveRoom(corridor);
                pruned = true;
            }
            if (!pruned) break;
        }

        // Duyệt bản sao vì danh sách phòng thay đổi khi đặt thêm
        var snapshot = new List<RoomModule>(rooms);
        foreach (RoomModule corridor in snapshot)
        {
            if (corridor.Category != RoomModule.RoomCategory.Corridor) continue;
            if (CountRooms() >= targetRooms) break; // đủ phòng rồi: không gắn thêm

            int connected = corridor.Doorways.Count - corridor.CountFreeDoorways();
            if (connected > 1) continue;

            var free = new List<Doorway>();
            corridor.GetFreeDoorways(free);
            Shuffle(free);

            bool capped = false;
            foreach (Doorway door in free)
            {
                foreach (RoomModule p in roomPrefabs)
                {
                    if (p.MaxPerLevel > 0 && UsageOf(p) >= p.MaxPerLevel) continue;
                    if (TryPlace(p, door, corridor.Depth + 1)) { capped = true; break; }
                }
                if (capped) break;
            }
        }
    }

    /// <summary>Hai cửa trống ở cùng vị trí, quay mặt vào nhau -> nối lại thành vòng.</summary>
    private void ConnectCoincidentDoorways()
    {
        var free = new List<Doorway>();
        var tmp = new List<Doorway>();
        foreach (RoomModule r in rooms)
        {
            r.GetFreeDoorways(tmp);
            free.AddRange(tmp);
        }

        for (int i = 0; i < free.Count; i++)
        {
            Doorway a = free[i];
            if (a.IsConnected) continue;

            for (int j = i + 1; j < free.Count; j++)
            {
                Doorway b = free[j];
                if (b.IsConnected || a.Room == b.Room || a.Type != b.Type) continue;
                if ((a.transform.position - b.transform.position).sqrMagnitude > 0.01f) continue;
                if (Vector3.Dot(a.Outward, b.Outward) > -0.99f) continue;

                a.Connect(b);
                break;
            }
        }
    }

    // ================================================================= Tiện ích

    private RoomModule Spawn(RoomModule prefab, Vector3 pos, Quaternion rot, int depth)
    {
        RoomModule room = InstantiateRoom(prefab);
        room.transform.SetPositionAndRotation(pos, rot);
        room.name = $"{rooms.Count:00}_{prefab.name}";
        room.Depth = depth;

        // Awake có thể chưa chạy ở edit mode -> tự gán Room cho các cửa
        for (int i = 0; i < room.Doorways.Count; i++)
        {
            if (room.Doorways[i] != null) room.Doorways[i].SetRoom(room);
        }

        rooms.Add(room);
        placedBounds.Add(room.GetWorldBounds());
        sourcePrefab[room] = prefab;
        usage[prefab] = UsageOf(prefab) + 1;
        return room;
    }

    private RoomModule InstantiateRoom(RoomModule prefab)
    {
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            var go = (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab.gameObject, levelRoot);
            return go.GetComponent<RoomModule>();
        }
#endif
        return Instantiate(prefab, levelRoot);
    }

    private void AddFrontier(RoomModule room)
    {
        for (int i = 0; i < room.Doorways.Count; i++)
        {
            Doorway d = room.Doorways[i];
            if (d != null && !d.IsConnected) frontier.Add(d);
        }
    }

    private bool OverlapsAny(Bounds b)
    {
        b.Expand(-0.2f); // chạm mép (dùng chung tường) không tính là đè
        for (int i = 0; i < placedBounds.Count; i++)
        {
            if (placedBounds[i].Intersects(b)) return true;
        }
        return false;
    }

    /// <summary>Số phòng thường (không tính sảnh, phòng đặc biệt, hành lang) - cách GDD / LevelPlan đếm "số phòng".</summary>
    private int CountRooms()
    {
        int n = 0;
        foreach (RoomModule r in rooms)
            if (r.Category == RoomModule.RoomCategory.Room) n++;
        return n;
    }

    /// <summary>Gỡ một phòng / hành lang vừa đặt (cửa nối bị bịt lại ở cả hai phía).</summary>
    private void RemoveRoom(RoomModule room)
    {
        foreach (Doorway d in room.Doorways)
        {
            if (d == null) continue;
            if (d.IsConnected) d.Disconnect();
            frontier.Remove(d);
        }
        int idx = rooms.IndexOf(room);
        if (idx >= 0)
        {
            rooms.RemoveAt(idx);
            if (idx < placedBounds.Count) placedBounds.RemoveAt(idx);
        }
        if (sourcePrefab.TryGetValue(room, out RoomModule prefab))
        {
            usage[prefab] = Mathf.Max(0, UsageOf(prefab) - 1);
            sourcePrefab.Remove(room);
        }
        room.gameObject.SetActive(false); // NavMesh dựng cùng frame: bỏ qua ngay, không đợi Destroy
        DestroySafe(room.gameObject);
    }

    private int CountMainRooms()
    {
        int n = 0;
        foreach (RoomModule r in rooms)
            if (r.Category != RoomModule.RoomCategory.Corridor) n++;
        return n;
    }

    private int UsageOf(RoomModule prefab) => usage.TryGetValue(prefab, out int n) ? n : 0;

    private static bool HasDoorType(RoomModule prefab, Doorway.DoorwayType type)
    {
        for (int i = 0; i < prefab.Doorways.Count; i++)
        {
            if (prefab.Doorways[i] != null && prefab.Doorways[i].Type == type) return true;
        }
        return false;
    }

    private static RoomModule.RoomCategory Other(RoomModule.RoomCategory c) =>
        c == RoomModule.RoomCategory.Corridor ? RoomModule.RoomCategory.Room : RoomModule.RoomCategory.Corridor;

    private RoomModule PickWeighted(List<RoomModule> list)
    {
        float total = 0f;
        foreach (RoomModule r in list) total += Mathf.Max(0.0001f, r.Weight);

        double pick = Rng != null ? Rng.NextDouble() * total : UnityEngine.Random.value * total;
        foreach (RoomModule r in list)
        {
            pick -= Mathf.Max(0.0001f, r.Weight);
            if (pick <= 0) return r;
        }
        return list[list.Count - 1];
    }

    private void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    private void MovePlayerToSpawn()
    {
        if (StartRoom == null) return;

        if (player == null)
        {
            PlayerMotor motor = FindFirstObjectByType<PlayerMotor>();
            if (motor != null) player = motor.transform;
        }
        if (player == null) return;

        var spawns = new List<RoomSpawnPoint>();
        StartRoom.GetSpawnPoints(RoomSpawnPoint.SpawnType.PlayerSpawn, spawns);
        if (spawns.Count == 0) return;

        RoomSpawnPoint sp = spawns[0];
        sp.Used = true;

        // CharacterController ghi đè vị trí nếu không tắt trước khi dịch chuyển
        CharacterController cc = player.GetComponent<CharacterController>();
        bool ccWasEnabled = cc != null && cc.enabled;
        if (cc != null) cc.enabled = false;

        player.SetPositionAndRotation(sp.transform.position + Vector3.up * 0.1f,
            Quaternion.LookRotation(Vector3.ProjectOnPlane(sp.transform.forward, Vector3.up), Vector3.up));

        if (cc != null) cc.enabled = ccWasEnabled;
    }

    private static void DestroySafe(GameObject go)
    {
        if (Application.isPlaying) Destroy(go);
        else DestroyImmediate(go);
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        // Vẽ đồ thị phòng: đường nối tâm hai phòng qua mỗi cửa
        Gizmos.color = Color.cyan;
        foreach (RoomModule r in rooms)
        {
            if (r == null) continue;
            for (int i = 0; i < r.Doorways.Count; i++)
            {
                Doorway d = r.Doorways[i];
                if (d == null || !d.IsConnected || d.ConnectedTo.Room == null) continue;
                Gizmos.DrawLine(r.transform.position + Vector3.up * 0.5f, d.transform.position + Vector3.up * 0.5f);
            }
        }
    }
#endif
}
