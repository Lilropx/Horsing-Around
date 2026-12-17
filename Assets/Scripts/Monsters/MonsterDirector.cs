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
        StartCoroutine(ApplyDarkness(gen));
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
        entryOf.Clear();
        respawns.Clear();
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

        LevelPlan.Recipe plan = LevelPlan.Active;
        RoomModule fuseRoom = FuseRoom();
        foreach (Entry e in toSpawn)
        {
            // Kiểu R.E.P.O.: 20% quái gần như không đứng chờ ở phòng neo (vài giây là đi lang thang)
            float limit = rng.NextDouble() < 0.2 ? 5f : dormantLimit;
            // Level brief: quái này canh phòng cầu dao (L4 gián trên trần cạnh cầu dao, L10 thợ mù trên đường tới cầu dao)
            if (plan != null && fuseRoom != null && plan.nearFuse == e.prefab.name && !usedRooms.Contains(fuseRoom)
                && TryPickPosition(fuseRoom, rng, out Vector3 fusePos, out Quaternion fuseRot))
            {
                SpawnOne(e, gen, parent, fuseRoom, fusePos, fuseRot, wakeRooms, limit);
                continue;
            }
            if (!TryPickRoom(gen, fromStart, wakeRooms, rng, out RoomModule room) ||
                !TryPickPosition(room, rng, out Vector3 pos, out Quaternion rot))
            {
                Debug.LogWarning($"[MonsterDirector] Không tìm được chỗ thả {e.prefab.name}.", this);
                continue;
            }

            SpawnOne(e, gen, parent, room, pos, rot, wakeRooms, limit);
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

    private void SpawnOne(Entry e, LevelGenerator gen, Transform parent, RoomModule room, Vector3 pos, Quaternion rot, int wakeRooms, float dormantLimit)
    {
        MonsterBase m = Instantiate(e.prefab, pos, rot, parent);
        m.name = e.prefab.name;
        if (m.TryGetComponent(out NavMeshAgent a)) a.Warp(pos);
        m.Init(gen, player);

        // Level brief: thời gian ân hạn của Shade (L2 dạy bóng tối: lâu hơn)
        LevelPlan.Recipe plan = LevelPlan.Active;
        if (plan != null && m is ShadeMonster shade) shade.SetStartGrace(plan.shadeGrace);

        // Báo hiệu khi ở gần: âm thanh + đèn chập chờn (Shade chỉ khi đang hiện hình / săn)
        MonsterPresence presence = m.gameObject.AddComponent<MonsterPresence>();
        presence.Setup(m is BakerCat ? 1.8f : m is ShadeMonster ? 0.6f : 0.85f, m is ShadeMonster);

        if (e.anchored)
        {
            MonsterAnchor anchor = m.gameObject.AddComponent<MonsterAnchor>();
            anchor.Setup(m, gen, player, room, wakeRooms, wakeDistance, dormantLimit);
        }

        if (!(m is ShadeMonster)) m.gameObject.AddComponent<MonsterRelocator>(); // biến mất / xuất hiện lại gần người chơi
        usedRooms.Add(room);
        spawned.Add(m);
        entryOf[m] = e;
    }

    // ================================================================ Quái bị giết -> xuất hiện lại sau (kiểu R.E.P.O.)

    private readonly Dictionary<MonsterBase, Entry> entryOf = new Dictionary<MonsterBase, Entry>();
    private readonly List<(Entry e, float at)> respawns = new List<(Entry, float)>();
    private readonly List<MonsterBase> deadBuffer = new List<MonsterBase>();

    private void Update()
    {
        if (NetSession.IsClientOnly || levelGenerator == null) return;
        HouseClock clock = HouseClock.Instance;
        bool running = clock != null && clock.Ticking && TutorialDirector.Instance == null;

        // Quái bị giết (vd. gián trúng đủ thuốc xịt): hẹn xuất hiện lại sau 3 lần thời gian bình thường
        deadBuffer.Clear();
        foreach (KeyValuePair<MonsterBase, Entry> kv in entryOf) if (kv.Key == null) deadBuffer.Add(kv.Key);
        foreach (MonsterBase dead in deadBuffer)
        {
            Entry e = entryOf[dead];
            entryOf.Remove(dead);
            if (running) respawns.Add((e, Time.time + MonsterRelocator.RespawnDelay() * 3f));
        }

        if (!running) return;
        for (int i = respawns.Count - 1; i >= 0; i--)
        {
            if (Time.time < respawns[i].at) continue;
            Entry e = respawns[i].e;
            respawns.RemoveAt(i);
            if (!MonsterRelocator.FindSpawnNearPlayer(out Vector3 pos)) { respawns.Add((e, Time.time + 10f)); continue; }
            MonsterBase m = Instantiate(e.prefab, pos, Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f),
                levelGenerator.StartRoom != null ? levelGenerator.StartRoom.transform.parent : transform);
            m.name = e.prefab.name;
            if (m.TryGetComponent(out NavMeshAgent a)) a.Warp(pos);
            m.Init(levelGenerator, player);
            m.gameObject.AddComponent<MonsterPresence>().Setup(m is BakerCat ? 1.8f : 0.85f, false);
            m.gameObject.AddComponent<MonsterRelocator>();
            spawned.Add(m);
            entryOf[m] = e;
            Debug.Log($"[MonsterDirector] {m.name} xuất hiện lại gần người chơi", this);
        }
    }

    /// <summary>
    /// Host: hết giờ ca làm mà căn nhà không có Shade -> thả một con ở phòng xa người chơi nhất rồi cho săn ngay (HouseClock).
    /// </summary>
    public void SpawnLateShade()
    {
        Entry e = monsters.Find(x => x.prefab is ShadeMonster);
        if (e == null || levelGenerator == null || levelGenerator.Rooms.Count == 0) return;
        if (player == null)
        {
            PlayerMotor motor = FindFirstObjectByType<PlayerMotor>();
            if (motor != null) player = motor.transform;
        }

        RoomModule best = null;
        float bestD = -1f;
        foreach (RoomModule r in levelGenerator.Rooms)
        {
            if (r == null || r == levelGenerator.StartRoom || MonsterBase.IsSealedRoom(r)) continue;
            float near = float.PositiveInfinity;
            foreach (PlayerTarget t in PlayerTarget.All)
                if (t != null && t.IsAlive) near = Mathf.Min(near, Vector3.Distance(t.Position, r.transform.position));
            if (float.IsInfinity(near) && player != null) near = Vector3.Distance(player.position, r.transform.position);
            if (near > bestD) { bestD = near; best = r; }
        }
        if (best == null) best = levelGenerator.Rooms[0];
        Vector3 pos = best.transform.position;
        if (NavMesh.SamplePosition(pos, out NavMeshHit hit, 4f, NavMesh.AllAreas)) pos = hit.position;

        Transform parent = levelGenerator.StartRoom != null ? levelGenerator.StartRoom.transform.parent : transform;
        MonsterBase m = Instantiate(e.prefab, pos, Quaternion.identity, parent);
        m.name = e.prefab.name;
        if (m.TryGetComponent(out NavMeshAgent a)) a.Warp(pos);
        m.Init(levelGenerator, player);
        m.gameObject.AddComponent<MonsterPresence>().Setup(0.6f, true);
        spawned.Add(m);
        if (m is ShadeMonster s) s.Unleash();
        Debug.Log($"[MonsterDirector] Hết giờ: thả Shade ở {best.name}", this);
    }

    private static RoomModule FuseRoom()
    {
        FuseBox fuse = FindFirstObjectByType<FuseBox>();
        return fuse != null ? fuse.GetComponentInParent<RoomModule>() : null;
    }

    // ================================================================ Vùng mất điện khi vào nhà (LevelPlan.darkness)

    /// <summary>
    /// Host: tắt đèn theo thiết kế level - đèn "bị phá" (giữ tắt tới khi reset cầu dao, như Shade phá), mất điện cả nhà
    /// thì ngắt cầu dao. Trạng thái điện tự đồng bộ sang client.
    /// </summary>
    private IEnumerator ApplyDarkness(LevelGenerator gen)
    {
        LevelPlan.Recipe plan = LevelPlan.Active;
        if (plan == null || plan.darkness == LevelPlan.Darkness.None) yield break;
        yield return null; // PowerSystem thu thập đèn trong cùng sự kiện Generated
        PowerSystem power = PowerSystem.Instance;
        if (power == null) yield break;
        power.Prepare(gen);

        if (plan.darkness == LevelPlan.Darkness.Blackout) yield break; // LightingDirector ngắt cầu dao + mở nhiệm vụ "Restore power"

        var dark = new HashSet<RoomModule>();
        Dictionary<RoomModule, int> depth = RoomGraph.Distances(gen.StartRoom);
        if (plan.darkness == LevelPlan.Darkness.FarHalf)
        {
            int max = 0;
            foreach (int d in depth.Values) max = Mathf.Max(max, d);
            int from = Mathf.Max(1, Mathf.CeilToInt(max * 0.5f));
            foreach (KeyValuePair<RoomModule, int> kv in depth) if (kv.Value >= from) dark.Add(kv.Key);
        }
        else // FuseZone: phòng cầu dao + các phòng kề nó
        {
            RoomModule fuse = FuseRoom();
            if (fuse != null)
                foreach (KeyValuePair<RoomModule, int> kv in RoomGraph.Distances(fuse)) if (kv.Value <= 1) dark.Add(kv.Key);
        }
        dark.Remove(gen.StartRoom);
        foreach (Light l in power.Lights)
        {
            RoomModule r = l != null ? l.GetComponentInParent<RoomModule>() : null;
            if (r != null && dark.Contains(r)) power.KillLight(l);
        }
    }

    // ================================================================ Chọn quái

    /// <summary>Quái required + phần bốc theo ngân sách (hoặc forceSpawn).</summary>
    private List<Entry> PickMonsters(float difficulty, Random rng)
    {
        var result = new List<Entry>();
        var counts = new Dictionary<Entry, int>();

        // Căn nhà cốt truyện: đúng các quái thiết kế cho level này (mỗi level 1 ý tưởng chính), bỏ qua ngân sách / required
        LevelPlan.Recipe plan = LevelPlan.Active;
        if (plan != null && plan.monsters != null)
        {
            foreach (string name in plan.monsters)
            {
                Entry e = monsters.Find(x => x.prefab != null && x.prefab.name == name);
                if (e != null) result.Add(e);
                else Debug.LogWarning($"[MonsterDirector] LevelPlan {plan.number}: không có quái '{name}' trong danh sách.", this);
            }
            return result;
        }

        // L16+: suất theo cấp kiểu R.E.P.O. (LevelPlan.TierSlots)
        if (plan != null && plan.tierSlots != null) return PickByTier(plan.tierSlots, rng);

        foreach (Entry e in monsters)
        {
            if (e.prefab == null || !e.required) continue;
            result.Add(e);
            counts[e] = 1;
        }

        if (forceSpawn.Count > 0 && plan == null) // forceSpawn chỉ để test khi mở scene thẳng
        {
            foreach (MonsterBase prefab in forceSpawn)
            {
                if (prefab == null || result.Exists(x => x.prefab == prefab)) continue;
                result.Add(FindEntry(prefab) ?? new Entry { prefab = prefab });
            }
            return result;
        }

        int budget = plan != null && plan.monsterBudget > 0 ? plan.monsterBudget // level sâu: ngân sách quái tăng dần (LevelPlan)
                   : Mathf.RoundToInt(Mathf.Lerp(budgetAtMinDifficulty, budgetAtMaxDifficulty, difficulty));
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

    /// <summary>
    /// Shade (luật bóng tối) luôn có 1 con; còn lại bốc theo suất [dễ, trung bình, khó], ưu tiên loại chưa có để căn nhà đa dạng.
    /// Mỗi suất khó có 3% đổi thành BẦY 2 quái dễ.
    /// </summary>
    /// <summary>
    /// Bộ quái đã bốc theo từng level của lượt chơi (L16+). Level kế tiếp giảm trọng số các con vừa xuất hiện (x0,35) để
    /// 2 level liền nhau ít khi ra trùng bộ quái (playtest 15/12/2026: L17 và L18 ra y hệt nhau).
    /// Tất định: chơi lại đúng căn nhà sau khi chết vẫn ra đúng bộ quái cũ (cùng seed + cùng bộ của level trước).
    /// </summary>
    private static readonly Dictionary<int, HashSet<string>> picksByLevel = new Dictionary<int, HashSet<string>>();
    private const float RepeatWeight = 0.35f;
    private HashSet<string> avoidPicks;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetPicks() => picksByLevel.Clear();

    private float PickWeight(Entry e, Dictionary<Entry, int> counts)
    {
        float w = e.weight / (1f + (counts.TryGetValue(e, out int c) ? c * 2f : 0f)); // đã có thì ít được chọn lại
        if (avoidPicks != null && avoidPicks.Contains(e.prefab.name)) w *= RepeatWeight;   // vừa có ở level trước
        return w;
    }

    private List<Entry> PickByTier(int[] slots, Random rng)
    {
        int level = GameSession.ActiveLevel;
        picksByLevel.TryGetValue(level - 1, out avoidPicks);
        List<Entry> picked = PickByTierInner(slots, rng);
        avoidPicks = null;
        if (level > 0)
        {
            var names = new HashSet<string>();
            foreach (Entry e in picked) if (!(e.prefab is ShadeMonster)) names.Add(e.prefab.name);
            picksByLevel[level] = names;
            var stale = new List<int>();
            foreach (int k in picksByLevel.Keys) if (k > level) stale.Add(k); // lượt mới bắt đầu lại từ level thấp
            foreach (int k in stale) picksByLevel.Remove(k);
        }
        return picked;
    }

    private List<Entry> PickByTierInner(int[] slots, Random rng)
    {
        var result = new List<Entry>();
        var counts = new Dictionary<Entry, int>();
        Entry shade = monsters.Find(x => x.prefab is ShadeMonster);
        if (shade != null) result.Add(shade);

        int easy = slots[0], medium = slots[1], hard = slots[2];
        for (int i = 0; i < slots[2]; i++)
            if (rng.NextDouble() < 0.032) { hard--; easy += 2; Debug.Log("[MonsterDirector] suất khó đổi thành bầy quái dễ", this); }

        PickTier(MonsterBase.MonsterTier.Easy, easy, rng, result, counts);
        PickTier(MonsterBase.MonsterTier.Medium, medium, rng, result, counts);
        PickTier(MonsterBase.MonsterTier.Hard, hard, rng, result, counts);
        return result;
    }

    private void PickTier(MonsterBase.MonsterTier tier, int count, Random rng, List<Entry> result, Dictionary<Entry, int> counts)
    {
        for (int n = 0; n < count; n++)
        {
            var options = new List<Entry>();
            float total = 0f;
            foreach (Entry e in monsters)
            {
                if (e.prefab == null || e.prefab is ShadeMonster || e.weight <= 0f || e.prefab.Tier != tier) continue;
                options.Add(e);
                total += PickWeight(e, counts);
            }
            if (options.Count == 0) return;
            double pick = rng.NextDouble() * total;
            Entry chosen = options[options.Count - 1];
            foreach (Entry e in options)
            {
                pick -= PickWeight(e, counts);
                if (pick <= 0) { chosen = e; break; }
            }
            result.Add(chosen);
            counts[chosen] = counts.TryGetValue(chosen, out int k) ? k + 1 : 1;
        }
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

        // Nới dần, GIỮ độ sâu tối thiểu lâu nhất (GDD 9.3: phòng neo cách sảnh >= 4 phòng):
        // khoảng cách giữa các quái -> phòng cầu dao -> 2 quái chung phòng sâu -> cuối cùng mới hạ độ sâu.
        // (Playtest 15/12/2026: nhà đúng số phòng thì nông hơn, bản cũ hạ độ sâu trước nên Blind Worker L6 neo ở độ sâu 3.)
        for (int relax = 0; relax < 8; relax++)
        {
            int needDepth = Mathf.Max(1, Mathf.Min(minDepth, maxDepth) - Mathf.Max(0, relax - 4));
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
