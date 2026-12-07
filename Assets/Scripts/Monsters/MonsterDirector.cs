using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Random = System.Random;

/// <summary>
/// Chọn và thả quái sau khi LevelGenerator sinh nhà xong.
///
/// CHỌN QUÁI THEO ĐỘ KHÓ
///  - Số quái = ngân sách (budget) nội suy theo độ khó; mỗi loại có giá (cost), trọng số, độ khó tối thiểu, số lượng tối đa.
///  - Quái 'required' (vd. Shade) LUÔN được thả ở mọi level, không tính vào giới hạn ngân sách.
///  - forceSpawn (test) thay cho phần bốc ngẫu nhiên, quái required vẫn được thêm vào.
///
/// VỊ TRÍ + NEO
///  - Quái được đặt ở phòng cách sảnh ít nhất 'minRoomsFromStart' phòng (đếm theo cửa nối), ưu tiên phòng xa,
///    các quái ở phòng khác nhau và cách nhau ít nhất 'minRoomsBetweenMonsters' phòng.
///  - Quái 'anchored' đứng yên (MonsterAnchor) cho tới khi người chơi vào phòng cách phòng neo
///    &lt;= activationRooms phòng (hoặc lại quá gần / ngủ quá lâu).
/// </summary>
public class MonsterDirector : MonoBehaviour
{
    [Serializable]
    public class Entry
    {
        public MonsterBase prefab;
        [Tooltip("Luôn thả ở mọi level (không tốn ngân sách)")]
        public bool required;
        [Range(0f, 1f)] public float minDifficulty;
        [Min(1)] public int cost = 1;
        [Min(0f)] public float weight = 1f;
        [Min(1)] public int maxCount = 1;
        [Tooltip("Số tối đa tăng thêm 1 mỗi khi độ khó vượt ngưỡng này (1 = không tăng)")]
        [Range(0f, 1f)] public float extraCountAtDifficulty = 1f;
        [Tooltip("Đứng yên ở phòng neo cho tới khi người chơi lại gần")]
        public bool anchored = true;
    }

    [SerializeField] private LevelGenerator levelGenerator;
    [SerializeField] private Transform player;

    [Header("Quái theo độ khó")]
    [SerializeField] private List<Entry> monsters = new List<Entry>();
    [Tooltip("Ngân sách ở độ khó 0 và 1 (quái required không tính)")]
    [SerializeField] private int budgetAtMinDifficulty = 1;
    [SerializeField] private int budgetAtMaxDifficulty = 4;

    [Header("Test")]
    [Tooltip("Không rỗng = chỉ thả những con này thay cho phần bốc theo ngân sách (quái required vẫn được thả)")]
    [SerializeField] private List<MonsterBase> forceSpawn = new List<MonsterBase>();

    [Header("Vị trí (tính theo số phòng)")]
    [Tooltip("X: phòng neo quái cách sảnh ít nhất bấy nhiêu phòng (thiếu phòng thì tự nới)")]
    [SerializeField, Min(1)] private int minRoomsFromStart = 3;
    [Tooltip("Các quái neo ở phòng cách nhau ít nhất bấy nhiêu phòng")]
    [SerializeField, Min(0)] private int minRoomsBetweenMonsters = 2;
    [Tooltip("Phòng hờ: không thả quái gần người chơi hơn khoảng này (m)")]
    [SerializeField] private float minDistanceFromPlayer = 12f;

    [Header("Thức dậy")]
    [Tooltip("Y: quái thức khi người chơi vào phòng cách phòng neo <= Y phòng. x = độ khó 0, y = độ khó 1")]
    [SerializeField] private Vector2Int activationRooms = new Vector2Int(1, 2);
    [Tooltip("Người chơi lại gần trong bán kính này (m) thì quái thức luôn")]
    [SerializeField] private float wakeDistance = 4f;
    [Tooltip("Ngủ quá lâu thì tự thức (giây). x = độ khó 0, y = độ khó 1. 0 = không bao giờ")]
    [SerializeField] private Vector2 maxDormantTime = new Vector2(240f, 90f);
    [Tooltip("Chờ bao lâu sau khi vào nhà mới thả quái")]
    [SerializeField] private float spawnDelay = 1f;

    public IReadOnlyList<MonsterBase> Spawned => spawned;

    private readonly List<MonsterBase> spawned = new List<MonsterBase>();
    private readonly List<RoomModule> usedRooms = new List<RoomModule>();

    private void OnEnable()
    {
        if (levelGenerator == null) levelGenerator = FindFirstObjectByType<LevelGenerator>();
        if (levelGenerator != null) levelGenerator.Generated += OnGenerated;
    }

    private void OnDisable()
    {
        if (levelGenerator != null) levelGenerator.Generated -= OnGenerated;
    }

    private void OnGenerated(LevelGenerator gen)
    {
        if (!Application.isPlaying) return;
        StopAllCoroutines();
        DespawnAll();
        // Online: chỉ host chạy AI quái; client thấy quái của host qua NetMonsterProxy
        if (NetSession.IsClientOnly) return;
        StartCoroutine(SpawnRoutine(gen));
    }

    public void DespawnAll()
    {
        foreach (MonsterBase m in spawned)
        {
            if (m != null) Destroy(m.gameObject);
        }
        spawned.Clear();
        usedRooms.Clear();
    }

    private IEnumerator SpawnRoutine(LevelGenerator gen)
    {
        if (spawnDelay > 0f) yield return new WaitForSeconds(spawnDelay);

        if (player == null)
        {
            PlayerMotor motor = FindFirstObjectByType<PlayerMotor>();
            if (motor != null) player = motor.transform;
        }

        float difficulty = gen.Difficulty;
        var rng = new Random(gen.Seed ^ 0x5EED);
        List<Entry> toSpawn = PickMonsters(difficulty, rng);

        Dictionary<RoomModule, int> fromStart = RoomGraph.Distances(gen.StartRoom);
        Transform parent = gen.StartRoom != null ? gen.StartRoom.transform.parent : transform;
        int wakeRooms = Mathf.RoundToInt(Mathf.Lerp(activationRooms.x, activationRooms.y, difficulty));
        float dormantLimit = Mathf.Lerp(maxDormantTime.x, maxDormantTime.y, difficulty);

        foreach (Entry e in toSpawn)
        {
            if (!TryPickRoom(gen, fromStart, wakeRooms, rng, out RoomModule room) ||
                !TryPickPosition(room, rng, out Vector3 pos, out Quaternion rot))
            {
                Debug.LogWarning($"[MonsterDirector] Không tìm được chỗ thả {e.prefab.name}.", this);
                continue;
            }

            MonsterBase m = Instantiate(e.prefab, pos, rot, parent);
            m.name = e.prefab.name;
            if (m.TryGetComponent(out NavMeshAgent a)) a.Warp(pos);
            m.Init(gen, player);

            // Báo hiệu khi ở gần: âm thanh + đèn chập chờn (Shade chỉ khi đang hiện hình / săn)
            MonsterPresence presence = m.gameObject.AddComponent<MonsterPresence>();
            presence.Setup(m is BakerCat ? 1.8f : m is ShadeMonster ? 0.6f : 0.85f, m is ShadeMonster);

            if (e.anchored)
            {
                MonsterAnchor anchor = m.gameObject.AddComponent<MonsterAnchor>();
                anchor.Setup(m, gen, player, room, wakeRooms, wakeDistance, dormantLimit);
            }

            usedRooms.Add(room);
            spawned.Add(m);
        }

        var summary = new List<string>();
        foreach (MonsterBase m in spawned)
        {
            int d = 0;
            MonsterAnchor anchor = m.GetComponent<MonsterAnchor>();
            if (anchor != null) fromStart.TryGetValue(anchor.AnchorRoom, out d);
            summary.Add(anchor != null ? $"{m.name} @ {anchor.AnchorRoom.name} (cách sảnh {d} phòng)" : m.name);
        }
        Debug.Log($"[MonsterDirector] Độ khó {difficulty:0.00}: thả {spawned.Count} quái, thức khi cách {wakeRooms} phòng " +
                  $"| {string.Join(", ", summary)}", this);
    }

    // ================================================================ Chọn quái

    /// <summary>Quái required + phần bốc theo ngân sách (hoặc forceSpawn).</summary>
    private List<Entry> PickMonsters(float difficulty, Random rng)
    {
        var result = new List<Entry>();
        var counts = new Dictionary<Entry, int>();

        foreach (Entry e in monsters)
        {
            if (e.prefab == null || !e.required) continue;
            result.Add(e);
            counts[e] = 1;
        }

        if (forceSpawn.Count > 0)
        {
            foreach (MonsterBase prefab in forceSpawn)
            {
                if (prefab == null || result.Exists(x => x.prefab == prefab)) continue;
                result.Add(FindEntry(prefab) ?? new Entry { prefab = prefab });
            }
            return result;
        }

        int budget = Mathf.RoundToInt(Mathf.Lerp(budgetAtMinDifficulty, budgetAtMaxDifficulty, difficulty));
        for (int guard = 0; guard < 32 && budget > 0; guard++)
        {
            var options = new List<Entry>();
            float total = 0f;
            foreach (Entry e in monsters)
            {
                if (e.prefab == null || e.weight <= 0f || difficulty < e.minDifficulty || e.cost > budget) continue;
                int max = e.maxCount + (e.extraCountAtDifficulty < 1f && difficulty >= e.extraCountAtDifficulty ? 1 : 0);
                if (counts.TryGetValue(e, out int c) && c >= max) continue;
                options.Add(e);
                total += e.weight;
            }
            if (options.Count == 0) break;

            double pick = rng.NextDouble() * total;
            Entry chosen = options[options.Count - 1];
            foreach (Entry e in options)
            {
                pick -= e.weight;
                if (pick <= 0) { chosen = e; break; }
            }

            result.Add(chosen);
            counts[chosen] = counts.TryGetValue(chosen, out int n) ? n + 1 : 1;
            budget -= chosen.cost;
        }
        return result;
    }

    private Entry FindEntry(MonsterBase prefab)
    {
        foreach (Entry e in monsters)
        {
            if (e.prefab == prefab) return e;
        }
        return null;
    }

    // ================================================================ Chọn phòng

    private bool TryPickRoom(LevelGenerator gen, Dictionary<RoomModule, int> fromStart, int wakeRooms, Random rng, out RoomModule picked)
    {
        picked = null;
        int maxDepth = 0;
        foreach (int d in fromStart.Values) maxDepth = Mathf.Max(maxDepth, d);

        // Phòng neo phải xa hơn tầm thức dậy, không thì quái thức ngay khi vào nhà
        int minDepth = Mathf.Max(minRoomsFromStart, wakeRooms + 1);

        // Nới dần: khoảng cách giữa các quái -> độ sâu tối thiểu
        for (int relax = 0; relax < 6; relax++)
        {
            int needDepth = Mathf.Max(1, Mathf.Min(minDepth, maxDepth) - Mathf.Max(0, relax - 2));
            int needGap = relax == 0 ? minRoomsBetweenMonsters : relax == 1 ? 1 : 0;

            var candidates = new List<RoomModule>();
            foreach (RoomModule room in gen.Rooms)
            {
                if (room == null || room == gen.StartRoom) continue;
                if (MonsterBase.IsSealedRoom(room)) continue; // phòng kín sau tường chặn: quái bị nhốt, không đi ra được
                if (!fromStart.TryGetValue(room, out int depth) || depth < needDepth) continue;
                if (room.Category == RoomModule.RoomCategory.Special && relax < 3) continue; // phòng cầu dao để trống
                if (usedRooms.Contains(room) && relax < 4) continue;
                if (needGap > 0 && TooClose(room, needGap)) continue;
                candidates.Add(room);
            }
            if (candidates.Count == 0) continue;

            // Ưu tiên phòng xa: trọng số = độ sâu^2
            float total = 0f;
            foreach (RoomModule r in candidates) total += Weight(r, fromStart);
            double pick = rng.NextDouble() * total;
            foreach (RoomModule r in candidates)
            {
                pick -= Weight(r, fromStart);
                if (pick <= 0) { picked = r; break; }
            }
            if (picked == null) picked = candidates[candidates.Count - 1];
            return true;
        }
        return false;
    }

    private static float Weight(RoomModule room, Dictionary<RoomModule, int> fromStart)
    {
        float d = fromStart.TryGetValue(room, out int v) ? v : 1;
        float w = d * d;
        if (room.Category == RoomModule.RoomCategory.Corridor) w *= 0.4f; // hành lang ít chỗ đứng
        return w;
    }

    private bool TooClose(RoomModule room, int gap)
    {
        if (usedRooms.Count == 0) return false;
        Dictionary<RoomModule, int> dist = RoomGraph.Distances(room);
        foreach (RoomModule used in usedRooms)
        {
            if (dist.TryGetValue(used, out int d) && d < gap) return true;
        }
        return false;
    }

    private readonly List<RoomSpawnPoint> tmp = new List<RoomSpawnPoint>();

    private bool TryPickPosition(RoomModule room, Random rng, out Vector3 pos, out Quaternion rot)
    {
        pos = room.transform.position;
        rot = room.transform.rotation;

        var points = new List<RoomSpawnPoint>();
        room.GetSpawnPoints(RoomSpawnPoint.SpawnType.MonsterSpawn, tmp);
        points.AddRange(tmp);
        room.GetSpawnPoints(RoomSpawnPoint.SpawnType.FloorTask, tmp, false);
        points.AddRange(tmp);

        for (int pass = 0; pass < 2; pass++)
        {
            foreach (RoomSpawnPoint p in points)
            {
                if (p == null || (pass == 0 && p.Used)) continue;
                if (player != null && Vector3.Distance(p.transform.position, player.position) < minDistanceFromPlayer) continue;
                if (!NavMesh.SamplePosition(p.transform.position, out NavMeshHit hit, 1.5f, NavMesh.AllAreas)) continue;

                p.Used = true;
                pos = hit.position;
                // Quay mặt về phía cửa gần nhất: người chơi bước vào sẽ thấy nó đứng chờ
                rot = FaceNearestDoor(room, pos);
                return true;
            }
        }

        // Không có spawn point dùng được: lấy tâm phòng
        if (NavMesh.SamplePosition(room.transform.position, out NavMeshHit c, 3f, NavMesh.AllAreas))
        {
            pos = c.position;
            rot = FaceNearestDoor(room, pos);
            return true;
        }
        return false;
    }

    private static Quaternion FaceNearestDoor(RoomModule room, Vector3 pos)
    {
        Doorway best = null;
        float bestSqr = float.PositiveInfinity;
        foreach (Doorway d in room.Doorways)
        {
            if (d == null || !d.IsConnected) continue;
            float sqr = (d.transform.position - pos).sqrMagnitude;
            if (sqr < bestSqr) { bestSqr = sqr; best = d; }
        }
        Vector3 dir = best != null ? best.transform.position - pos : room.transform.position - pos;
        dir.y = 0f;
        return dir.sqrMagnitude > 0.01f ? Quaternion.LookRotation(dir) : room.transform.rotation;
    }
}
