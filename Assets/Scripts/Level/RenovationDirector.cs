using System.Collections;
using System.Collections.Generic;
using Unity.AI.Navigation;
using UnityEngine;
using UnityEngine.AI;
using Random = System.Random;

/// <summary>
/// "Bày" căn nhà vừa sinh bằng các prefab có sẵn (Assets/Prefabs/Props, Obstacles):
///  - Nhiệm vụ: vết bẩn (FloorTask), cửa sổ vỡ + ô lắp tường (WallTask),
///    tường chắn cần đập (chặn lối vào một số phòng cụt).
///  - Dụng cụ + vật liệu (đủ cho số nhiệm vụ, dư spareMaterials) để ở sảnh vào.
///  - Vật cản / đồ đạc ở các điểm Prop.
///  - Tạo nhiệm vụ trên QuestLog (nếu có) và đặt chỉ tiêu tiền theo tổng giá trị.
/// Chạy ở sự kiện LevelGenerator.Populate (trước khi bake NavMesh) nên vật cản được tính vào NavMesh.
/// Mật độ dùng Vector2: x = khi độ khó 0, y = khi độ khó 1.
/// </summary>
public class RenovationDirector : MonoBehaviour
{
    [SerializeField] private LevelGenerator levelGenerator;

    [Header("Nhiệm vụ")]
    [SerializeField] private GameObject dirtPrefab;
    [SerializeField] private GameObject brokenWindowPrefab;
    [SerializeField] private GameObject wallSlotPrefab;
    [SerializeField] private GameObject breakableWallPrefab;

    [Header("Dụng cụ & vật liệu (đặt ở sảnh)")]
    [SerializeField] private GameObject hammerPrefab;
    [SerializeField] private GameObject sledgehammerPrefab;
    [SerializeField] private GameObject scrubBrushPrefab;
    [SerializeField] private GameObject plankPrefab;
    [SerializeField] private GameObject wallPanelPrefab;
    [Tooltip("Tấm kính thay cửa sổ (cạy ván xong mới lắp được)")]
    [SerializeField] private GameObject glassPanePrefab;
    [Tooltip("Giá treo dụng cụ gắn tường ở sảnh (dụng cụ treo lên thay vì rải dưới sàn)")]
    [SerializeField] private GameObject toolRackPrefab;
    [SerializeField, Min(0)] private int spareMaterials = 1;
    [Tooltip("Tầm với tối thiểu của bàn chải (m, tính từ mắt)")]
    [SerializeField] private float minCleanReach = 2.8f;
    [Tooltip("Tầm với tối thiểu của búa / búa tạ")]
    [SerializeField] private float minHammerReach = 2.5f;

    [Header("Tủ để trốn")]
    [SerializeField] private GameObject hidingSpotPrefab;
    [Tooltip("Xác suất mỗi phòng thường có tủ trốn (x = độ khó 0, y = độ khó 1)")]
    [SerializeField] private Vector2 hidingSpotChance = new Vector2(0.45f, 0.3f);
    [SerializeField, Min(0)] private int minHidingSpots = 2;
    private int hidingCount;

    [Header("Vật cản")]
    [SerializeField] private List<GameObject> obstaclePrefabs = new List<GameObject>();

    [Header("Mật độ (x = độ khó 0, y = độ khó 1)")]
    [Tooltip("Xác suất mỗi điểm FloorTask có vết bẩn")]
    [SerializeField] private Vector2 dirtChance = new Vector2(0.25f, 0.45f);
    [Tooltip("Xác suất mỗi điểm WallTask có cửa sổ vỡ")]
    [SerializeField] private Vector2 windowChance = new Vector2(0.2f, 0.35f); // chỉ tính trên tường NGOÀI
    [Tooltip("Xác suất mỗi điểm WallTask có ô lắp tường")]
    [SerializeField] private Vector2 wallSlotChance = new Vector2(0.04f, 0.1f);
    [Tooltip("Xác suất lối vào một phòng cụt bị tường chắn (cần búa tạ)")]
    [SerializeField] private Vector2 blockedRoomChance = new Vector2(0.2f, 0.45f);
    [Tooltip("Xác suất mỗi điểm Prop có vật cản")]
    [SerializeField] private Vector2 obstacleChance = new Vector2(0.35f, 0.6f);

    [Header("Tiếng ồn dụng cụ")]
    [SerializeField] private float hammerNoise = 9f;
    [SerializeField] private float sledgehammerNoise = 16f;
    [SerializeField] private float wallHitNoise = 14f;

    [Header("Tiền & nhiệm vụ")]
    [Tooltip("% công việc (theo giá trị) phải xong mới được rời nhà qua cửa chính. 1 = làm hết")]
    [SerializeField, Range(0.1f, 1f)] private float moneyGoalFraction = 1f;
    [SerializeField] private bool createQuests = true;

    private const string QuestDirt = "clean_dirt";
    private const string QuestWindows = "fix_windows";
    private const string QuestPanels = "install_panels";
    private const string QuestWalls = "break_walls";

    private Random rng;
    private float difficulty;
    private int dirtCount, windowCount, slotCount, wallCount, obstacleCount;
    private string breachInfo = "";
    private readonly List<RoomSpawnPoint> tmp = new List<RoomSpawnPoint>();
    private readonly Collider[] overlapBuffer = new Collider[8];
    private readonly List<Bounds> roomBounds = new List<Bounds>();

    private void OnEnable()
    {
        if (levelGenerator == null) levelGenerator = FindFirstObjectByType<LevelGenerator>();
        if (levelGenerator != null) levelGenerator.Populate += OnPopulate;
        Instance = this;
    }

    private void OnDisable()
    {
        if (levelGenerator != null) levelGenerator.Populate -= OnPopulate;
    }

    private float Chance(Vector2 range) => Mathf.Lerp(range.x, range.y, difficulty);

    // ================================================================ Tiến trình theo cấp đội (GameSession.JobLevel = 1 + số việc đã xong)
    // Mới vào chỉ có việc dễ; mỗi cấp mở thêm loại việc. Cấp vừa mở: ít (~50%), 2 cấp sau đủ số lượng.
    private const int UnlockDirt = 1, UnlockBulbs = 1, UnlockTrash = 2, UnlockWindows = 3, UnlockBoards = 3,
        UnlockPaint = 4, UnlockPanels = 4, UnlockShapes = 5, UnlockWalls = 5, UnlockBreach = 6;
    private int jobLevel = 1;

    [Tooltip("Xác suất có vài vật liệu dư rải rác trong nhà")]
    [SerializeField, Range(0f, 1f)] private float spareMaterialChance = 0.55f;

    private static int UnlockOf(LevelPlan.Chore c) => c switch
    {
        LevelPlan.Chore.Trash => UnlockTrash, LevelPlan.Chore.Windows => UnlockWindows, LevelPlan.Chore.Boards => UnlockBoards,
        LevelPlan.Chore.Paint => UnlockPaint, LevelPlan.Chore.Panels => UnlockPanels, LevelPlan.Chore.Shapes => UnlockShapes,
        LevelPlan.Chore.Walls => UnlockWalls, LevelPlan.Chore.Breach => UnlockBreach, LevelPlan.Chore.Bulbs => UnlockBulbs, _ => UnlockDirt,
    };

    /// <summary>Hệ số số lượng của 1 loại việc (0 = không có). Căn nhà cốt truyện: theo LevelPlan (việc mới ~60%), còn lại theo cấp đội.</summary>
    private float Ramp(LevelPlan.Chore c)
    {
        LevelPlan.Recipe plan = LevelPlan.Active;
        if (plan != null) return !plan.Has(c) ? 0f : plan.IsNew(c) ? 0.6f : 1f;
        int unlock = UnlockOf(c);
        return jobLevel < unlock ? 0f : Mathf.Min(1f, 0.5f + 0.25f * (jobLevel - unlock));
    }
    /// <summary>Level có công thức: mọi loại việc trong công thức luôn xuất hiện ít nhất 1 lần (việc mới là điều level đó dạy).</summary>
    private readonly Dictionary<LevelPlan.Chore, int> rolledTasks = new Dictionary<LevelPlan.Chore, int>();
    private static float TaskScale => LevelPlan.Active != null ? LevelPlan.Active.taskScale : 1f;

    /// <summary>
    /// Số việc tối thiểu phải ép ra bằng RollTask. Vết bẩn chỉ ép 1 (phần còn lại do EnsureMinStains rải đều khắp nhà,
    /// ép ở đây thì dồn hết vào mấy phòng được duyệt đầu tiên).
    /// </summary>
    private static int ForcedMin(LevelPlan.Chore c)
    {
        LevelPlan.Recipe plan = LevelPlan.Active;
        if (plan == null || !plan.Has(c)) return 0;
        return c == LevelPlan.Chore.Dirt ? 1 : plan.MinTasks(c);
    }

    private bool RollTask(Vector2 range, LevelPlan.Chore c)
    {
        bool hit = rng.NextDouble() < Chance(range) * Ramp(c) * TaskScale;
        int done = rolledTasks.TryGetValue(c, out int n) ? n : 0;
        if (!hit && done < ForcedMin(c)) hit = true; // mọi loại việc trong công thức đều đủ số tối thiểu (LevelPlan.MinTasks)
        if (hit) rolledTasks[c] = done + 1;
        return hit;
    }
    private int TaskCount(Vector2Int range, LevelPlan.Chore c)
    {
        int n = ChoreCount(range);
        float k = Ramp(c);
        if (k <= 0f) return 0;
        int want = Mathf.Max(1, Mathf.RoundToInt(n * k * TaskScale));
        LevelPlan.Recipe plan = LevelPlan.Active;
        return plan != null ? Mathf.Max(want, plan.MinTasks(c)) : want;
    }

    /// <summary>Tên các loại việc mở khoá ĐÚNG ở cấp này (thông báo khi vào nhà).</summary>
    public static List<string> UnlockedAt(int level)
    {
        var l = new List<string>();
        if (level == UnlockTrash) l.Add("Haul the trash");
        if (level == UnlockWindows) { l.Add("Reglaze windows"); l.Add("Squeaky floorboards"); }
        if (level == UnlockPaint) { l.Add("Repaint walls"); l.Add("Patch wall holes"); }
        if (level == UnlockShapes) { l.Add("Odd-shaped wall holes"); l.Add("Smash blocking walls"); }
        if (level == UnlockBreach) l.Add("Seal the big wall breach");
        return l;
    }

    /// <summary>Cấp sau sẽ mở thêm gì (bảng trắng trong xe tải).</summary>
    public static string NextUnlock(int level)
    {
        for (int L = level + 1; L <= UnlockBreach; L++)
        {
            List<string> u = UnlockedAt(L);
            if (u.Count > 0) return $"Level {L}: " + string.Join(", ", u);
        }
        return "All job types unlocked";
    }
    private bool Roll(Vector2 range) => rng.NextDouble() < Chance(range);

    private bool newspaperPlaced; // màn có tờ báo dán tường: không hiện dòng thông báo level

    private void OnPopulate(LevelGenerator gen)
    {
        if (!Application.isPlaying) return; // chỉ bày đồ khi chơi, không bày khi xem trước trong Editor

        rng = new Random(gen.Seed ^ 0x7A5C);
        LoadVariants();
        jobLevel = Mathf.Max(1, GameSession.JobLevel);
        panelNeeds.Clear();
        rolledTasks.Clear();
        difficulty = gen.Difficulty;
        dirtCount = windowCount = slotCount = wallCount = obstacleCount = 0;
        bulbTasks = boardTasks = bagTasks = paintTasks = 0;
        breachInfo = "";

        Physics.SyncTransforms(); // phòng vừa tạo: cần đồng bộ collider trước khi kiểm tra chồng lấn

        roomBounds.Clear();
        foreach (RoomModule r in gen.Rooms) roomBounds.Add(r.GetWorldBounds());

        hidingCount = 0;
        foreach (RoomModule room in gen.Rooms)
        {
            if (room == gen.StartRoom) continue;
            PlaceRoomTasks(room);
            if (room.Category == RoomModule.RoomCategory.Room && Roll(hidingSpotChance)) PlaceHidingSpot(room);
            PlaceObstacles(room);
        }

        // cấp thấp ít việc nhưng không quá trống trải; màn dạy lau / Dust Bunny: đủ số vết bẩn tối thiểu theo LevelPlan
        EnsureMinStains(gen, Mathf.Max(2 + jobLevel, LevelPlan.Active != null ? LevelPlan.Active.MinTasks(LevelPlan.Chore.Dirt) : 0));

        // Đảm bảo đủ số tủ tối thiểu (bỏ qua xác suất)
        if (hidingSpotPrefab != null)
        {
            foreach (RoomModule room in gen.Rooms)
            {
                if (hidingCount >= Mathf.Max(minHidingSpots, LevelPlan.Active != null ? LevelPlan.Active.minHidingSpots : 0)) break;
                if (room.Category != RoomModule.RoomCategory.Room || room.GetComponentInChildren<HidingSpot>() != null) continue;
                PlaceHidingSpot(room);
            }
        }

        PlaceBlockingWalls(gen);
        PlaceWallBreach(gen);   // lỗ thủng lớn ở lối đi: đi xuyên được tới khi vá bằng ván ép
        PlaceChores(gen);       // việc vặt: bóng đèn cháy, ván sàn kêu, túi rác, tường bong tróc
        PlaceDecoWindows(gen);  // cửa sổ lành (trang trí) ở tường ngoài: Hàng Xóm Tò Mò ló mặt, ván để dưới cửa sổ
        PlaceSpareMaterials(gen); // thỉnh thoảng vài vật liệu dư nằm rải rác trong nhà
        PlaceThrowables(gen);   // đồ ném gây choáng rải khắp nhà
        PlaceNailHazards(gen); // căn nhà cốt truyện dạy Floor Shark: đinh gỉ gây chảy máu
        // Sảnh: giá dụng cụ -> tủ trốn (bắt buộc) -> kệ vật liệu / giá dựng tấm (dùng chỗ tường còn lại)
        toolsOnRack = gen.StartRoom != null && HangToolsOnRack(gen.StartRoom);
        EnsureSafeRoomHidingSpot(gen.StartRoom); // phòng an toàn luôn có 1 tủ trốn
        PlaceSupplies(gen.StartRoom);
        PlaceDelivery(gen.StartRoom); // thùng hàng HauntMart: đồ đội mua ở xe tải
        PlaceTrashBin(gen.StartRoom); // sau cùng: tránh giá dụng cụ, kệ vật liệu, thùng hàng, tủ trốn, cửa chính
        // Vài màn cốt truyện: tờ báo cũ dán trên tường sảnh thay cho dòng thông báo level
        newspaperPlaced = LevelPlan.Active != null && WallNewspaper.TryPlace(LevelPlan.Active.number, gen.StartRoom);

        if (createQuests && QuestLog.Instance != null)
        {
            if (dirtCount > 0) QuestLog.Instance.AddQuest(QuestDirt, "Clean the stains", dirtCount);
            if (windowCount > 0) QuestLog.Instance.AddQuest(QuestWindows, "Unboard & reglaze windows", windowCount);
            if (slotCount > 0) QuestLog.Instance.AddQuest(QuestPanels, "Patch the wall holes", slotCount);
            if (wallCount > 0) QuestLog.Instance.AddQuest(QuestWalls, "Smash the blocking walls", wallCount);
            if (bulbTasks > 0) QuestLog.Instance.AddQuest(QuestBulbs, "Replace the dead light bulbs", bulbTasks);
            if (boardTasks > 0) QuestLog.Instance.AddQuest(QuestBoards, "Nail down the squeaky floorboards", boardTasks);
            if (bagTasks > 0) QuestLog.Instance.AddQuest(QuestTrash, "Haul the trash bags to the bin", bagTasks);
            if (paintTasks > 0) QuestLog.Instance.AddQuest(QuestPaint, "Repaint the peeling walls", paintTasks);
        }

        StartCoroutine(SetMoneyGoalNextFrame());
        StartCoroutine(AnnounceUnlocks());

        Debug.Log($"[RenovationDirector] vết bẩn {dirtCount}, cửa sổ {windowCount}, ô tường {slotCount}, " +
                  $"tường chắn {wallCount}, vật cản {obstacleCount}, tủ trốn {hidingCount}{breachInfo} | " +
                  $"bóng đèn {bulbTasks}, ván kêu {boardTasks}, túi rác {bagTasks}, tường sơn {paintTasks}", this);
    }

    // ================================================================ Tủ để trốn

    /// <summary>Sảnh vào (phòng an toàn) luôn có 1 tủ: thử điểm đặt sẵn trước, hết chỗ thì dò dọc tường.</summary>
    private void EnsureSafeRoomHidingSpot(RoomModule room)
    {
        if (room == null || hidingSpotPrefab == null || room.GetComponentInChildren<HidingSpot>() != null) return;
        if (PlaceHidingSpot(room)) return;

        Transform bodyT = hidingSpotPrefab.transform.Find("Body");
        if (bodyT == null || !bodyT.TryGetComponent(out BoxCollider body)) return;

        // Dò dọc 4 bức tường (bước 0.2 m): mặt tường phẳng ở 2 độ cao, đủ rộng cho tủ, thân tủ không chạm gì, không chắn lối đi
        Transform rt = room.transform;
        Vector3 size = room.Size;
        float halfW = body.size.x * 0.5f + 0.1f;
        Vector3[] dirs = { Vector3.forward, Vector3.back, Vector3.right, Vector3.left };
        var spots = new List<(Vector3 pos, Quaternion rot)>();
        foreach (Vector3 dLocal in dirs)
        {
            bool ns = Mathf.Abs(dLocal.z) > 0.5f;
            float halfOut = (ns ? size.z : size.x) * 0.5f;
            float halfAlong = (ns ? size.x : size.z) * 0.5f - halfW - 0.2f;
            Vector3 alongLocal = ns ? Vector3.right : Vector3.forward;
            Vector3 dir = rt.TransformDirection(dLocal);
            Vector3 along = rt.TransformDirection(alongLocal);
            for (float a = -halfAlong; a <= halfAlong + 0.01f; a += 0.2f)
            {
                Vector3 baseInside = rt.TransformPoint(alongLocal * a + dLocal * (halfOut - 1.2f));
                float first = -1f;
                bool ok = true;
                foreach (float y in new[] { 0.6f, 1.3f })
                {
                    foreach (float s in new[] { -halfW, 0f, halfW })
                    {
                        Vector3 o = baseInside + along * s + Vector3.up * y;
                        if (!Physics.Raycast(o, dir, out RaycastHit hit, 1.6f, 1, QueryTriggerInteraction.Ignore)) { ok = false; break; }
                        Renderer r = hit.collider.GetComponent<Renderer>();
                        if (r == null || r.sharedMaterial == null || r.sharedMaterial.name != RoomPainter.WallMaterialName) { ok = false; break; }
                        if (first < 0f) first = hit.distance;
                        else if (Mathf.Abs(hit.distance - first) > 0.05f) { ok = false; break; }
                    }
                    if (!ok) break;
                }
                if (!ok) continue;

                Vector3 pos = baseInside + dir * first;
                pos.y = rt.position.y;
                pos -= dir * (body.size.z * 0.5f + body.center.z + 0.02f);
                Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);
                if (BlockedBox(body, pos, rot) || BlocksDoorwayBox(body, pos, rot, room)) continue;
                // Cửa tủ cần chỗ trống phía trước để chui vào
                if (Physics.CheckBox(pos - dir * (body.size.z * 0.5f + 0.45f) + Vector3.up * 0.9f, new Vector3(halfW - 0.1f, 0.7f, 0.3f), rot, ~0,
                        QueryTriggerInteraction.Ignore)) continue;
                spots.Add((pos, rot));
            }
        }
        if (spots.Count > 0)
        {
            var (p, q) = spots[rng.Next(spots.Count)];
            Spawn(hidingSpotPrefab, p, q, room.transform);
            Physics.SyncTransforms();
            hidingCount++;
            return;
        }
        Debug.LogWarning("[RenovationDirector] Không đặt được tủ trốn trong phòng an toàn", room);
    }

    /// <summary>Đặt tủ lưng sát tường ở một điểm WallTask còn trống, cửa quay vào phòng.</summary>
    private bool PlaceHidingSpot(RoomModule room)
    {
        if (hidingSpotPrefab == null) return false;
        Transform bodyT = hidingSpotPrefab.transform.Find("Body");
        if (bodyT == null || !bodyT.TryGetComponent(out BoxCollider body)) return false;

        room.GetSpawnPoints(RoomSpawnPoint.SpawnType.WallTask, tmp);
        for (int i = tmp.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (tmp[i], tmp[j]) = (tmp[j], tmp[i]);
        }

        foreach (RoomSpawnPoint p in tmp)
        {
            Vector3 intoWall = -p.transform.forward;
            intoWall.y = 0f;
            intoWall.Normalize();

            // Điểm WallTask cách mặt tường 5cm, cao 1.3m -> hạ xuống sàn, lùi ra bằng nửa chiều sâu tủ
            Vector3 onWall = p.transform.position + intoWall * 0.05f;
            onWall.y = room.transform.position.y;
            Vector3 pos = onWall - intoWall * (body.size.z * 0.5f + body.center.z + 0.02f);
            Quaternion rot = Quaternion.LookRotation(intoWall, Vector3.up); // +Z (lưng) vào tường

            if (BlockedBox(body, pos, rot) || BlocksDoorwayBox(body, pos, rot, room)) continue;

            Spawn(hidingSpotPrefab, pos, rot, room.transform);
            Physics.SyncTransforms();
            p.Used = true;
            hidingCount++;
            return true;
        }
        return false;
    }

    // ================================================================ Nhiệm vụ trong phòng

    private void PlaceRoomTasks(RoomModule room)
    {
        if (dirtPrefab != null)
        {
            room.GetSpawnPoints(RoomSpawnPoint.SpawnType.FloorTask, tmp);
            foreach (RoomSpawnPoint p in tmp)
            {
                if (!RollTask(dirtChance, LevelPlan.Chore.Dirt)) continue;
                GameObject dirt = Spawn(dirtPrefab, p.transform.position + Vector3.up * 0.005f,
                    Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f), room.transform);
                dirt.AddComponent<QuestReportOnDestroy>().questId = QuestDirt;
                TintDirt(dirt);
                p.Used = true;
                dirtCount++;
            }
        }

        room.GetSpawnPoints(RoomSpawnPoint.SpawnType.WallTask, tmp);
        foreach (RoomSpawnPoint p in tmp)
        {
            // Quy ước prop gắn tường: +Z hướng VÀO tường, mặt tường ở z = 0.
            // Điểm WallTask nằm cách mặt tường 5cm, forward hướng vào phòng.
            Vector3 intoWall = -p.transform.forward;
            Vector3 onWall = p.transform.position + intoWall * 0.05f;
            Quaternion rot = Quaternion.LookRotation(intoWall, Vector3.up);

            // Cửa sổ chỉ ở tường ngoài: sau tường là phòng khác thì cửa sổ nhìn vào tường, vô lý
            bool exterior = IsExteriorWall(p.transform.position + intoWall * 0.6f);
            if (exterior && brokenWindowPrefab != null && RollTask(windowChance, LevelPlan.Chore.Windows))
            {
                GameObject w = Spawn(brokenWindowPrefab, onWall, rot, room.transform);
                WindowPortals.Apply(w); // ô kính nhìn ra ngoài (Hàng Xóm Tò Mò)
                if (w.TryGetComponent(out Repairable rep))
                {
                    rep.onRepaired.AddListener(() => QuestLog.Report(QuestWindows));
                    rep.onBrokenAgain.AddListener(() => QuestLog.Instance?.Regress(QuestWindows));
                }
                p.Used = true;
                windowCount++;
            }
            else if (wallSlotPrefab != null && RollTask(wallSlotChance, LevelPlan.Chore.Panels))
            {
                // Nhiều hình dạng lỗ (mỗi hình 1 loại tấm vá); hình không vừa chỗ thì dùng lỗ vuông gốc
                GameObject slotPrefab = PickSlotPrefab(onWall, rot, room);
                GameObject s = Spawn(slotPrefab, onWall, rot, room.transform);
                if (s.TryGetComponent(out WallSlot ws)) NeedPanel(ws.RequiredPanelId);
                if (s.TryGetComponent(out WallSlot slot)) slot.onSecured.AddListener(() => QuestLog.Report(QuestPanels));
                p.Used = true;
                slotCount++;
            }
        }
    }

    /// <summary>Thêm vết bẩn ở điểm sàn còn trống cho đủ số tối thiểu.</summary>
    private void EnsureMinStains(LevelGenerator gen, int min)
    {
        if (dirtPrefab == null || dirtCount >= min) return;
        var spots = new List<(RoomSpawnPoint p, RoomModule room)>();
        foreach (RoomModule r in gen.Rooms)
        {
            if (r == null || r == gen.StartRoom) continue;
            r.GetSpawnPoints(RoomSpawnPoint.SpawnType.FloorTask, tmp);
            foreach (RoomSpawnPoint p in tmp) if (!p.Used) spots.Add((p, r));
        }
        Shuffle(spots);
        foreach (var (p, room) in spots)
        {
            if (dirtCount >= min) break;
            GameObject dirt = Spawn(dirtPrefab, p.transform.position + Vector3.up * 0.005f, Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f), room.transform);
            dirt.AddComponent<QuestReportOnDestroy>().questId = QuestDirt;
            TintDirt(dirt);
            p.Used = true;
            dirtCount++;
        }
    }

    private void PlaceObstacles(RoomModule room)
    {
        if (obstaclePrefabs.Count == 0) return;

        room.GetSpawnPoints(RoomSpawnPoint.SpawnType.Prop, tmp);
        foreach (RoomSpawnPoint p in tmp)
        {
            if (!Roll(obstacleChance)) continue;

            GameObject prefab = obstaclePrefabs[rng.Next(obstaclePrefabs.Count)];
            if (prefab == null) continue;

            // Xoay theo bội số 90 độ + lệch nhẹ cho tự nhiên
            float yaw = rng.Next(4) * 90f + ((float)rng.NextDouble() - 0.5f) * 20f;
            Quaternion rot = room.transform.rotation * Quaternion.Euler(0f, yaw, 0f);
            Vector3 pos = p.transform.position;

            if (Blocked(prefab, pos, rot) || BlocksDoorway(prefab, pos, rot, room)) continue;

            Spawn(prefab, pos, rot, room.transform);
            Physics.SyncTransforms();
            p.Used = true;
            obstacleCount++;
        }
    }

    /// <summary>Vật cản có đè lên tường / đồ khác không (dựa trên BoxCollider ở gốc prefab).</summary>
    private bool Blocked(GameObject prefab, Vector3 pos, Quaternion rot)
    {
        return prefab.TryGetComponent(out BoxCollider box) && BlockedBox(box, pos, rot);
    }

    private bool BlockedBox(BoxCollider box, Vector3 pos, Quaternion rot)
    {
        Vector3 half = box.size * 0.5f - new Vector3(0.05f, 0.05f, 0.05f);
        Vector3 center = pos + rot * box.center + Vector3.up * 0.06f; // nhấc khỏi sàn một chút
        int n = Physics.OverlapBoxNonAlloc(center, half, overlapBuffer, rot, ~0, QueryTriggerInteraction.Ignore);
        return n > 0;
    }

    [Header("Vết bẩn")]
    [Tooltip("Màu vết bẩn (đậm để nổi trên sàn màu). Alpha = 0 thì giữ màu prefab")]
    [SerializeField] private Color dirtTint = new Color(0.2f, 0.15f, 0.06f, 1f);

    private static MaterialPropertyBlock dirtMpb;

    public static RenovationDirector Instance { get; private set; }

    /// <summary>
    /// Thêm một vết bẩn mới lúc đang chơi (vd: Thợ mù để lại vết bùn). Tăng số vết cần lau của nhiệm vụ.
    /// Trả về null nếu chưa có prefab.
    /// </summary>
    public GameObject AddExtraDirt(Vector3 position, Transform parent)
    {
        if (dirtPrefab == null) return null;

        GameObject dirt = Spawn(dirtPrefab, position + Vector3.up * 0.005f,
            Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f), parent);
        dirt.AddComponent<QuestReportOnDestroy>().questId = QuestDirt;
        TintDirt(dirt, mudColor); // vết bùn của thợ mù
        NetWorld.OnRuntimeDirt(dirt, position, parent); // host: cả phòng thấy vết bùn mới

        if (QuestLog.Instance != null)
        {
            if (QuestLog.Instance.Find(QuestDirt) == null) QuestLog.Instance.AddQuest(QuestDirt, "Clean the stains", 1);
            else QuestLog.Instance.AddTarget(QuestDirt);
        }
        return dirt;
    }

    [Tooltip("Màu vết bẩn LAU ĐƯỢC (tươi, bóng ướt - khác hẳn vết trang trí khô xỉn). Mỗi vết bốc ngẫu nhiên 1 màu")]
    [SerializeField] private Color[] dirtPalette =
    {
        new Color(0.5f, 0.02f, 0.02f),   // máu tươi
        new Color(0.42f, 0.03f, 0.03f),
        new Color(0.2f, 0.27f, 0.04f),   // nhớt xanh rêu
        new Color(0.08f, 0.06f, 0.1f),   // dầu đen
    };
    [SerializeField] private Color mudColor = new Color(0.2f, 0.13f, 0.06f);

    private void TintDirt(GameObject dirt) => TintDirt(dirt, dirtPalette != null && dirtPalette.Length > 0
        ? dirtPalette[rng != null ? rng.Next(dirtPalette.Length) : UnityEngine.Random.Range(0, dirtPalette.Length)] : dirtTint);

    public static void TintDirt(GameObject dirt, Color color)
    {
        if (color.a <= 0f) return;
        if (dirtMpb == null) dirtMpb = new MaterialPropertyBlock();
        foreach (Renderer r in dirt.GetComponentsInChildren<Renderer>())
        {
            string m = r.sharedMaterial != null ? r.sharedMaterial.name : "";
            Color c;
            if (m == "LP_Dirt") c = color;                       // lõi
            else if (m == "LP_DirtRim") c = color * 0.55f;       // viền ướt, tối hơn, vẫn bóng
            else continue;                                       // đốm lấp lánh giữ nguyên
            c.a = 1f;
            r.GetPropertyBlock(dirtMpb);
            dirtMpb.SetColor("_BaseColor", c);
            r.SetPropertyBlock(dirtMpb);
        }
        if (dirt.TryGetComponent(out Dirt d)) d.TintColor = color;
    }

    [Header("Tường chắn")]
    [SerializeField] private Color demolitionMarkColor = new Color(0.85f, 0.08f, 0.05f);

    /// <summary>Dấu X sơn đỏ trên mặt tường chắn hướng về người chơi (-Z): "đập chỗ này".</summary>
    private GameObject AddDemolitionMark(GameObject wall)
    {
        Renderer source = wall.GetComponentInChildren<Renderer>();
        var root = new GameObject("DemolitionMark");
        root.transform.SetParent(wall.transform, false);

        var mpb = new MaterialPropertyBlock();
        for (int i = 0; i < 2; i++)
        {
            GameObject stroke = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(stroke.GetComponent<Collider>()); // chỉ để nhìn, không chặn búa
            stroke.name = "Stroke" + i;
            stroke.transform.SetParent(root.transform, false);
            stroke.transform.localPosition = new Vector3(0f, 1.3f, -0.085f);
            stroke.transform.localRotation = Quaternion.Euler(0f, 0f, i == 0 ? 40f : -40f);
            stroke.transform.localScale = new Vector3(1.3f, 0.09f, 0.01f);

            Renderer r = stroke.GetComponent<Renderer>();
            if (source != null) r.sharedMaterial = source.sharedMaterial;
            r.GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", demolitionMarkColor);
            r.SetPropertyBlock(mpb);
        }
        return root;
    }

    /// <summary>Điểm ngay sau tường có nằm trong phòng nào không (không = tường ngoài).</summary>
    private bool IsExteriorWall(Vector3 behindWall)
    {
        foreach (Bounds b in roomBounds)
        {
            if (b.Contains(behindWall)) return false;
        }
        return true;
    }

    /// <summary>Giữ trống ít nhất doorClearance mét trước mỗi cửa đang mở để không chặn lối đi.</summary>
    private static bool BlocksDoorway(GameObject prefab, Vector3 pos, Quaternion rot, RoomModule room)
    {
        return prefab.TryGetComponent(out BoxCollider box) && BlocksDoorwayBox(box, pos, rot, room);
    }

    private static bool BlocksDoorwayBox(BoxCollider box, Vector3 pos, Quaternion rot, RoomModule room)
    {
        const float doorClearance = 1.1f;
        Vector3 half = box.size * 0.5f;
        Quaternion inv = Quaternion.Inverse(rot);
        foreach (Doorway d in room.Doorways)
        {
            if (d == null || !d.IsConnected) continue;
            Vector3 local = inv * (d.transform.position - pos) - box.center;
            if (Mathf.Abs(local.x) < half.x + doorClearance && Mathf.Abs(local.z) < half.z + doorClearance)
                return true;
        }
        return false;
    }

    // ================================================================ Tường chắn

    private void PlaceBlockingWalls(LevelGenerator gen)
    {
        if (breakableWallPrefab == null) return;

        foreach (RoomModule room in gen.Rooms)
        {
            if (room.Category != RoomModule.RoomCategory.Room || room.Depth < 2) continue;

            // Chỉ chặn phòng cụt (đúng 1 lối vào) để không cắt đứt phần còn lại của nhà
            Doorway entrance = null;
            int connected = 0;
            foreach (Doorway d in room.Doorways)
            {
                if (d != null && d.IsConnected) { connected++; entrance = d; }
            }
            if (connected != 1 || !RollTask(blockedRoomChance, LevelPlan.Chore.Walls)) continue;

            // Mặt có vết nứt (-Z) quay ra phía người chơi đi tới (ngoài phòng bị chặn)
            Quaternion rot = Quaternion.LookRotation(-entrance.Outward, Vector3.up);
            GameObject wall = Spawn(breakableWallPrefab, entrance.transform.position, rot, room.transform);
            entrance.MarkBlocked(); // không để DoorPlacer gắn cửa vào lối này (gỡ luôn nếu đã gắn)

            // Không bake vào NavMesh (layer Hitable bị loại khỏi NavMeshSurface); dùng obstacle carve,
            // đập vỡ thì tắt để quái đi qua được
            var modifier = wall.AddComponent<NavMeshModifier>();
            modifier.ignoreFromBuild = true;

            NavMeshObstacle obstacle = wall.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            if (wall.TryGetComponent(out BoxCollider bc))
            {
                obstacle.center = bc.center;
                obstacle.size = bc.size + new Vector3(0f, 0f, 0.3f);
            }
            obstacle.carving = true;

            if (wall.TryGetComponent(out BreakableWall bw))
            {
                bw.onBroken.AddListener(() =>
                {
                    if (obstacle != null) obstacle.enabled = false;
                    QuestLog.Report(QuestWalls);
                });
                bw.onHit.AddListener(() => NoiseSystem.Emit(wall.transform.position + Vector3.up, wallHitNoise, NoiseType.Break, wall));

                GameObject mark = AddDemolitionMark(wall);
                bw.onBroken.AddListener(() => { if (mark != null) Destroy(mark); });
            }

            wallCount++;
        }
    }

    // ================================================================ Dụng cụ + vật liệu ở sảnh

    private bool toolsOnRack;

    private void PlaceSupplies(RoomModule start)
    {
        if (start == null) return;

        var props = new List<RoomSpawnPoint>();
        var floors = new List<RoomSpawnPoint>();
        start.GetSpawnPoints(RoomSpawnPoint.SpawnType.Prop, props);
        start.GetSpawnPoints(RoomSpawnPoint.SpawnType.FloorTask, floors);
        var spots = new Queue<RoomSpawnPoint>(props);
        foreach (RoomSpawnPoint f in floors) spots.Enqueue(f);

        Vector3 NextSpot()
        {
            if (spots.Count == 0) return start.transform.position + Vector3.up * 0.3f;
            RoomSpawnPoint s = spots.Dequeue();
            s.Used = true;
            return s.transform.position;
        }

        if (!toolsOnRack)
        {
            SpawnTool(hammerPrefab, NextSpot(), hammerNoise, start.transform);
            SpawnTool(scrubBrushPrefab, NextSpot(), 0f, start.transform);
            if (wallCount > 0) SpawnTool(sledgehammerPrefab, NextSpot(), sledgehammerNoise, start.transform);
        }

        // Việc vặt: hộp bóng đèn (dư 1), 2 con lăn sơn (co-op). Thùng rác đặt SAU CÙNG (PlaceTrashBin) để không che đồ
        // Kho vật liệu: kệ sắt (bóng đèn, con lăn) + giá dựng tấm (kính, tấm tường, tấm vá) + ván ép dựa tường
        var small = new List<GameObject>();
        for (int i = 0; i < (bulbTasks > 0 ? bulbTasks + 1 : 0); i++) small.Add(bulbItemPrefab);
        for (int i = 0; i < (paintTasks > 0 ? 2 : 0); i++) small.Add(rollerPrefab);
        var flat = new List<GameObject>();
        GameObject glass = glassPanePrefab != null ? glassPanePrefab : plankPrefab;
        for (int i = 0; i < (windowCount > 0 ? windowCount + spareMaterials : 0); i++) flat.Add(glass);
        int plywood = 0;
        foreach (KeyValuePair<string, int> need in panelNeeds)
        {
            GameObject prefab = PanelPrefabFor(need.Key);
            if (prefab == null) continue;
            int count = need.Value + (need.Key == "wall_panel" ? spareMaterials : 0);
            if (need.Key == "plywood_large") plywood += count;
            else for (int i = 0; i < count; i++) flat.Add(prefab);
        }
        if (StockStorage(start, small, flat, plywood)) return;

        // Không có chỗ dựng kệ: xếp đống trên sàn như cũ
        foreach (GameObject g in small) { GameObject s = Spawn(g, NextSpot() + Vector3.up * 0.15f, Quaternion.identity, start.transform); AddImpactNoise(s); }

        // Vật liệu xếp chồng
        // Cửa sổ: cạy ván bằng búa rồi lắp kính -> cấp tấm kính (không còn cần ván)
        SpawnPile(glassPanePrefab != null ? glassPanePrefab : plankPrefab, windowCount > 0 ? windowCount + spareMaterials : 0, NextSpot(), Quaternion.Euler(90f, 0f, 0f), 0.04f, start.transform);
        // Tấm vá: đúng số lượng cho từng hình lỗ (+ dư cho tấm vuông thường)
        foreach (KeyValuePair<string, int> need in panelNeeds)
        {
            GameObject prefab = PanelPrefabFor(need.Key);
            if (prefab == null) continue;
            int count = need.Value + (need.Key == "wall_panel" ? spareMaterials : 0);
            if (need.Key == "plywood_large")
                for (int i = 0; i < count; i++) Spawn(prefab, NextSpot() + Vector3.up * 0.1f, Quaternion.Euler(90f, (float)rng.NextDouble() * 360f, 0f), start.transform);
            else SpawnPile(prefab, count, NextSpot(), Quaternion.Euler(90f, 0f, 0f), 0.06f, start.transform);
        }
    }

    // ================================================================ Thùng hàng HauntMart (đồ mua ở máy tính trong xe tải)

    /// <summary>
    /// Đồ đội đã mua: dụng cụ (giữ cả ca) nằm cạnh thùng, đồ dùng 1 lần + pin nằm trong thùng. Xếp cố định (không random)
    /// -> mọi máy online sinh giống hệt nhau (danh sách mua đã đồng bộ từ xe tải). Đồ dùng 1 lần giao xong thì hết.
    /// </summary>
    private void PlaceDelivery(RoomModule start)
    {
        if (start == null) return;
        var tools = new List<GameObject>();
        var goods = new List<GameObject>();
        GameObject battery = FindFirstObjectByType<LightingDirector>()?.BatteryPrefab;
        for (int i = 0; i < ShopCatalog.Items.Length; i++)
        {
            ShopCatalog.Item it = ShopCatalog.Items[i];
            int n = CrewStore.Counts[i] * Mathf.Max(1, it.amount);
            if (n <= 0) continue;
            GameObject prefab = string.IsNullOrEmpty(it.prefab) ? (it.id == "batteries" ? battery : null) : Resources.Load<GameObject>(it.prefab);
            if (prefab == null) continue;
            for (int k = 0; k < n; k++) (it.permanent ? tools : goods).Add(prefab);
        }
        CrewStore.ClearConsumables();
        if (tools.Count == 0 && goods.Count == 0) return;

        var half = new Vector3(0.5f, 0.2f, 0.35f);
        Vector3 pos;
        Quaternion rot;
        if (!FindFloorSpot(start, half, out pos, out rot)) { pos = start.transform.TransformPoint(new Vector3(0.8f, 0f, -0.8f)); rot = start.transform.rotation; } // hết chỗ: gần giữa sảnh
        Transform crate = BuildCrate(start.transform, pos, rot);
        float floorY = pos.y + 0.04f;

        // Trong thùng: lưới 4 cột
        for (int i = 0; i < goods.Count; i++)
        {
            int col = i % 4, row = (i / 4) % 3, layer = i / 12;
            Vector3 local = new Vector3(-0.3f + col * 0.2f, 0f, -0.48f + row * 0.2f);
            GameObject g = Spawn(goods[i], crate.TransformPoint(local), rot * Quaternion.Euler(0f, 90f * (i % 2), 0f), start.transform);
            Stash(g, floorY + layer * 0.16f);
        }
        // Dụng cụ nằm sát cạnh thùng
        for (int i = 0; i < tools.Count; i++)
        {
            Vector3 local = new Vector3(-0.35f + (i % 4) * 0.25f, 0f, -0.85f - (i / 4) * 0.35f);
            GameObject t = Spawn(tools[i], crate.TransformPoint(local), rot * Quaternion.Euler(0f, 0f, 90f), start.transform);
            Stash(t, pos.y);
        }
        hasDelivery = true;
    }

    private bool hasDelivery;

    /// <summary>Thùng gỗ hở nắp (khối cơ bản, có va chạm) + nhãn "HAUNTMART".</summary>
    private static Transform BuildCrate(Transform parent, Vector3 pos, Quaternion rot)
    {
        var root = new GameObject("HauntMartCrate").transform;
        root.SetParent(parent, true);
        root.SetPositionAndRotation(pos, rot);
        Material wood = CrateMaterial();
        // Gốc ở mép sau (z = 0), thân trải về -Z
        void Slab(string n, Vector3 c, Vector3 s)
        {
            GameObject b = GameObject.CreatePrimitive(PrimitiveType.Cube);
            b.name = n;
            b.transform.SetParent(root, false);
            b.transform.localPosition = c;
            b.transform.localScale = s;
            b.GetComponent<Renderer>().sharedMaterial = wood;
        }
        Slab("Floor", new Vector3(0f, 0.02f, -0.35f), new Vector3(0.9f, 0.04f, 0.66f));
        Slab("Back", new Vector3(0f, 0.2f, -0.03f), new Vector3(0.9f, 0.36f, 0.04f));
        Slab("Front", new Vector3(0f, 0.2f, -0.67f), new Vector3(0.9f, 0.36f, 0.04f));
        Slab("Left", new Vector3(-0.43f, 0.2f, -0.35f), new Vector3(0.04f, 0.36f, 0.6f));
        Slab("Right", new Vector3(0.43f, 0.2f, -0.35f), new Vector3(0.04f, 0.36f, 0.6f));
        var label = new GameObject("Label").AddComponent<TMPro.TextMeshPro>();
        label.transform.SetParent(root, false);
        label.transform.localPosition = new Vector3(0f, 0.22f, -0.695f);
        label.transform.localRotation = Quaternion.identity;
        label.text = "<b>HAUNTMART</b>\n<size=60%>DELIVERY - CREW ORDER</size>";
        label.fontSize = 1.4f;
        label.alignment = TMPro.TextAlignmentOptions.Center;
        label.color = new Color(0.95f, 0.85f, 0.4f);
        label.rectTransform.sizeDelta = new Vector2(0.85f, 0.32f);
        return root;
    }

    private static Material crateMat;

    private static Material CrateMaterial()
    {
        if (crateMat != null) return crateMat;
        crateMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "CrateWood" };
        crateMat.SetColor("_BaseColor", new Color(0.62f, 0.45f, 0.26f));
        crateMat.SetFloat("_Smoothness", 0.15f);
        return crateMat;
    }

    // ================================================================ Kho vật liệu (kệ sắt + giá dựng tấm)

    private GameObject shelfPrefab, panelRackPrefab;

    /// <summary>
    /// Dựng kệ sắt + giá dựng tấm sát tường sảnh rồi xếp vật liệu lên gọn gàng (đồ nằm yên tới khi được nhặt).
    /// Kệ: tầng 2 bóng đèn đứng thành hàng, tầng 3 con lăn. Giá: kính / tấm tường / tấm vá dựng đứng trong khe (2 tấm / khe).
    /// Ván ép lớn dựa nghiêng vào tường. false = không đủ chỗ (người gọi xếp đống trên sàn như cũ).
    /// </summary>
    private bool StockStorage(RoomModule start, List<GameObject> small, List<GameObject> flat, int plywood)
    {
        if (shelfPrefab == null || panelRackPrefab == null) return false;
        if (small.Count == 0 && flat.Count == 0 && plywood == 0) return true;

        GameObject shelf = null, rack = null;
        if (small.Count > 0)
        {
            if (!FindWallSpot(start, 1.14f, out Vector3 sp, out Quaternion sr, deep: true) && !FindFloorSpot(start, new Vector3(0.6f, 0.65f, 0.25f), out sp, out sr)) return false;
            shelf = Spawn(shelfPrefab, sp, sr, start.transform);
            Physics.SyncTransforms();
        }
        if (flat.Count > 0)
        {
            if (FindWallSpot(start, 1.34f, out Vector3 rp, out Quaternion rr, deep: true) || FindFloorSpot(start, new Vector3(0.7f, 0.32f, 0.3f), out rp, out rr))
            {
                rack = Spawn(panelRackPrefab, rp, rr, start.transform); // sát tường, hết chỗ thì đứng giữa sàn như xe đẩy
                Physics.SyncTransforms();
            }
        }

        // Kệ: mỗi loại 1 tầng, xếp hàng từ trái sang
        if (shelf != null)
        {
            var byType = new List<List<GameObject>>();
            foreach (GameObject g in small)
            {
                if (g == null) continue;
                List<GameObject> row = byType.Find(l => l[0] == g);
                if (row == null) byType.Add(row = new List<GameObject>());
                row.Add(g);
            }
            int level = 1;
            foreach (List<GameObject> row in byType)
            {
                Transform lv = shelf.transform.Find("Level" + Mathf.Min(level, 3));
                level++;
                if (lv == null) continue;
                float step = Mathf.Min(0.24f, 0.96f / Mathf.Max(1, row.Count));
                bool lying = row[0] == rollerPrefab;
                for (int i = 0; i < row.Count; i++)
                {
                    float x = -0.48f + step * (i + 0.5f);
                    Quaternion rot = shelf.transform.rotation * (lying ? Quaternion.Euler(0f, 90f, 90f) : Quaternion.identity);
                    GameObject item = Spawn(row[i], lv.position + shelf.transform.right * x, rot, start.transform);
                    Stash(item, lv.position.y);
                }
            }
        }

        // Giá: dựng đứng trong khe, mặt song song tường
        int placed = 0;
        if (rack != null)
        {
            for (int i = 0; i < flat.Count; i++)
            {
                Transform slot = rack.transform.Find("Slot" + (i % 5));
                if (slot == null || i >= 10) break;
                float nudge = i >= 5 ? -0.045f : 0f; // khe thứ 2 trong cùng 1 rãnh
                GameObject item = Spawn(flat[i], slot.position - rack.transform.forward * nudge, rack.transform.rotation, start.transform);
                Stash(item, slot.position.y);
                placed++;
            }
        }
        // Tấm thừa (hiếm) + ván ép lớn: KHÔNG thả giữa sảnh nữa -> dựa nghiêng vào tường phòng kho (ngẫu nhiên),
        // không có kho thì tường sảnh, rồi phòng gần sảnh. Không còn chỗ nào mới để sát chân tường sảnh.
        for (int i = placed; i < flat.Count; i++)
            if (!LeanLargeItem(flat[i], start, 1.0f)) DropAgainstStartWall(flat[i], start);
        GameObject ply = PanelPrefabFor("plywood_large");
        for (int i = 0; i < plywood && ply != null; i++)
            if (!LeanLargeItem(ply, start, 1.8f)) DropAgainstStartWall(ply, start);
        return true;
    }

    /// <summary>
    /// Đồ to (ván ép lớn, tấm vật liệu thừa) dựng nghiêng vào tường như đồ để trong kho: ưu tiên phòng Storage của căn nhà
    /// (chọn ngẫu nhiên), không có thì tường sảnh, rồi các phòng thường cách sảnh ≤ 3 cửa. Bỏ qua phòng bị tường chặn kín.
    /// </summary>
    private bool LeanLargeItem(GameObject prefab, RoomModule start, float width)
    {
        if (prefab == null) return true;
        LevelGenerator gen = levelGenerator != null ? levelGenerator : FindFirstObjectByType<LevelGenerator>();
        var order = new List<RoomModule>();
        if (gen != null)
        {
            var storage = new List<RoomModule>();
            foreach (RoomModule r in gen.Rooms)
                if (r != null && r != start && r.name.Contains("Storage") && !MonsterBase.IsSealedRoom(r)) storage.Add(r);
            Shuffle(storage);
            order.AddRange(storage);
        }
        order.Add(start);
        if (gen != null && start != null)
        {
            Dictionary<RoomModule, int> dist = RoomGraph.Distances(start);
            var near = new List<RoomModule>();
            foreach (RoomModule r in gen.Rooms)
                if (r != null && r != start && !order.Contains(r) && r.Category == RoomModule.RoomCategory.Room && !MonsterBase.IsSealedRoom(r)
                    && dist.TryGetValue(r, out int d) && d <= 3) near.Add(r);
            Shuffle(near);
            order.AddRange(near);
        }
        foreach (RoomModule room in order)
        {
            Physics.SyncTransforms();
            if (!FindWallSpot(room, width, out Vector3 wp, out Quaternion wr, deep: true)) continue;
            Quaternion rot = wr * Quaternion.Euler(9f, 0f, 0f); // đỉnh ngả vào tường
            GameObject g = Spawn(prefab, wp - (wr * Vector3.forward) * 0.25f, rot, room.transform);
            Stash(g, wp.y + 0.01f);
            Physics.SyncTransforms();
            return true;
        }
        return false;
    }

    /// <summary>Chỗ cuối cùng: dựng sát chân một bức tường sảnh (không bao giờ nằm giữa phòng chắn lối).</summary>
    private void DropAgainstStartWall(GameObject prefab, RoomModule start)
    {
        if (prefab == null || start == null) return;
        Transform rt = start.transform;
        Vector3 c = rt.position + Vector3.up * 1f;
        Vector3 best = rt.position + rt.right * 1.2f;
        Quaternion bestRot = rt.rotation;
        float bestD = float.MaxValue;
        foreach (Vector3 d in new[] { rt.forward, -rt.forward, rt.right, -rt.right })
        {
            if (!Physics.Raycast(c, d, out RaycastHit h, 8f, ~0, QueryTriggerInteraction.Ignore) || h.distance >= bestD) continue;
            bestD = h.distance;
            best = new Vector3(h.point.x, rt.position.y, h.point.z) - d * 0.3f;
            bestRot = Quaternion.LookRotation(d, Vector3.up);
        }
        GameObject g = Spawn(prefab, best, bestRot * Quaternion.Euler(9f, 0f, 0f), rt);
        Stash(g, rt.position.y + 0.01f);
    }

    /// <summary>Thùng rác ở sảnh: đặt sau cùng, vào GÓC phòng, không chắn lối đi / cửa / tủ / kệ / đồ; sảnh chật thì nới khoảng cách đồ nhỏ.</summary>
    private void PlaceTrashBin(RoomModule start)
    {
        if (start == null || bagTasks <= 0 || binPrefab == null) return;
        Physics.SyncTransforms();
        if (!FindBinBesideExit(start, out Vector3 p, out Quaternion rot) &&
            !FindBinSpot(start, out p, out rot) && !FindBinSpot(start, out p, out rot, 0.9f))
        {
            Debug.LogWarning("[RenovationDirector] Sảnh không còn chỗ trống cho thùng rác, đặt ở giữa sảnh.");
            p = start.transform.position;
            rot = start.transform.rotation;
        }
        GameObject bin = Spawn(binPrefab, p, rot, start.transform);
        if (bin.TryGetComponent(out TrashBin tb))
        {
            tb.SetGoal(bagTasks, trashReward);
            tb.questId = QuestTrash;
        }
        Physics.SyncTransforms();
    }

    private static Bounds AllBounds(GameObject g)
    {
        var rs = g.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(g.transform.position, Vector3.zero);
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    /// <summary>
    /// Chỗ đặt thùng rác có bánh xe như ngoài đời: dồn vào GÓC phòng (lưng + 1 bên hông sát tường).
    /// Dò lưới 0.3 m trên sàn phòng, 4 hướng; loại chỗ: chạm vật cản (thể tích thật của model: thân 0.84 x 0.69,
    /// nắp mở dựng sau lưng tới z = +0.57, cao 1.24 m), cách ô cửa &lt; 2 m, sát tủ trốn / cửa chính / kệ / giá / đồ nhặt được.
    /// </summary>
    public static bool FindBinSpot(RoomModule room, out Vector3 pos, out Quaternion rot, float itemClear = 1.4f)
    {
        pos = default;
        rot = Quaternion.identity;
        var center = new Vector3(0f, 0.68f, 0.1f);       // tâm khối bao (local thùng)
        var half = new Vector3(0.47f, 0.56f, 0.49f);     // + khe hở 3 cm mỗi bên
        Physics.SyncTransforms();

        // Khoảng cách đo tới MÉP gần nhất của khối bao (kệ dài, tủ to), không phải tâm
        var keepClear = new List<(Bounds b, float r)>();
        foreach (HidingSpot hs in room.GetComponentsInChildren<HidingSpot>()) keepClear.Add((AllBounds(hs.gameObject), 1.4f));
        foreach (ExitDoor ex in room.GetComponentsInChildren<ExitDoor>()) keepClear.Add((AllBounds(ex.gameObject), 1.6f));
        foreach (Interactable it in room.GetComponentsInChildren<Interactable>())
            if (!(it is HidingSpot) && !(it is ExitDoor) && !(it is TrashBin)) keepClear.Add((new Bounds(it.transform.position, Vector3.zero), itemClear));
        foreach (Transform tr in room.transform)
        {
            string nm = tr.name;
            if (nm.Contains("Rack") || nm.Contains("Shelf") || nm.Contains("Stand") || nm.Contains("Crate") || nm.Contains("Delivery"))
                keepClear.Add((AllBounds(tr.gameObject), itemClear - 0.4f));
        }

        Transform rt = room.transform;
        Vector3 size = room.Size;
        float best = float.MaxValue;
        bool found = false;
        for (float x = -size.x * 0.5f + 0.45f; x <= size.x * 0.5f - 0.45f; x += 0.3f)
        {
            for (float z = -size.z * 0.5f + 0.45f; z <= size.z * 0.5f - 0.45f; z += 0.3f)
            {
                Vector3 at = rt.TransformPoint(new Vector3(x, 0f, z));
                at.y = rt.position.y;
                for (int k = 0; k < 4; k++)
                {
                    Quaternion q = rt.rotation * Quaternion.Euler(0f, k * 90f, 0f);
                    Vector3 c = at + q * center;
                    if (Physics.CheckBox(c, half, q, ~0, QueryTriggerInteraction.Ignore)) continue;
                    // Phải có sàn bên dưới (không lọt ra ngoài phòng hình chữ L)
                    if (!Physics.Raycast(c, Vector3.down, out RaycastHit floor, 1f, ~0, QueryTriggerInteraction.Ignore) || floor.point.y > rt.position.y + 0.1f) continue;
                    if (TooCloseToDoor(room, c, 2f)) continue;
                    if (Blocks(keepClear, c)) continue;
                    // Điểm góc: khoảng hở sau lưng + khoảng hở bên hông gần hơn (càng nhỏ càng sát góc)
                    float back = Gap(c, q * Vector3.forward, half.z);
                    float side = Mathf.Min(Gap(c, q * Vector3.right, half.x), Gap(c, q * Vector3.left, half.x));
                    float score = back * 1.5f + side;
                    if (back > 0.5f) continue; // lưng phải dựa tường, không đứng chơ vơ giữa phòng
                    if (score < best)
                    {
                        best = score;
                        pos = at;
                        rot = q;
                        found = true;
                    }
                }
            }
        }
        if (!found) return false;
        // Dồn sát tường sau lưng và bên hông, vẫn chừa 3 cm
        Vector3 c0 = pos + rot * center;
        float b0 = Gap(c0, rot * Vector3.forward, half.z);
        Vector3 shifted = pos + rot * Vector3.forward * Mathf.Max(0f, b0 - 0.03f);
        if (!Physics.CheckBox(shifted + rot * center, half, rot, ~0, QueryTriggerInteraction.Ignore)) pos = shifted;
        c0 = pos + rot * center;
        float gl = Gap(c0, rot * Vector3.left, half.x), gr = Gap(c0, rot * Vector3.right, half.x);
        Vector3 sideDir = gl < gr ? rot * Vector3.left : rot * Vector3.right;
        float gs = Mathf.Min(gl, gr);
        if (gs < 0.6f)
        {
            shifted = pos + sideDir * Mathf.Max(0f, gs - 0.03f);
            Vector3 cs = shifted + rot * center;
            if (!Physics.CheckBox(cs, half, rot, ~0, QueryTriggerInteraction.Ignore) && !TooCloseToDoor(room, cs, 2f) && !Blocks(keepClear, cs)) pos = shifted;
        }
        return true;
    }

    /// <summary>
    /// Ưu tiên số 1: thùng đứng sát tường ngay bên trái / phải cửa ra (ExitDoor), lưng dựa tường, mặt quay vào sảnh.
    /// Mang túi rác về là thấy ngay, vị trí cố định dễ nhớ. Chừa 30 cm mép cửa; bên nào bị chắn thì thử bên kia.
    /// </summary>
    public static bool FindBinBesideExit(RoomModule room, out Vector3 pos, out Quaternion rot)
    {
        LastBinDebug = "";
        pos = default;
        rot = Quaternion.identity;
        ExitDoor exit = room.GetComponentInChildren<ExitDoor>();
        if (exit == null) return false;
        Physics.SyncTransforms();
        Transform rt = room.transform;
        // Cánh cửa ra = renderer to nhất của ExitDoor (nhóm FrontDoor có thể kèm thảm, đèn hiên... lệch khỏi tường)
        Renderer leaf = null;
        foreach (Renderer r in exit.GetComponentsInChildren<Renderer>())
            if (leaf == null || r.bounds.size.y * Mathf.Max(r.bounds.size.x, r.bounds.size.z) > leaf.bounds.size.y * Mathf.Max(leaf.bounds.size.x, leaf.bounds.size.z)) leaf = r;
        Vector3 doorAt = leaf != null ? leaf.bounds.center : exit.transform.position;

        // Hướng vào phòng: từ cửa về tâm phòng, bám theo trục của phòng
        Vector3 toCenter = rt.position - doorAt;
        toCenter.y = 0f;
        Vector3 ax = rt.right, az = rt.forward;
        Vector3 into = Mathf.Abs(Vector3.Dot(toCenter, ax)) > Mathf.Abs(Vector3.Dot(toCenter, az))
            ? ax * Mathf.Sign(Vector3.Dot(toCenter, ax)) : az * Mathf.Sign(Vector3.Dot(toCenter, az));
        Vector3 side = Vector3.Cross(Vector3.up, into);
        // Mặt tường chứa cửa: bắn tia từ trong phòng ra phía cửa, lệch sang 2 bên khung cửa để trúng tường
        float wallDist = float.MaxValue;
        Vector3 probeFrom = new Vector3(doorAt.x, rt.position.y + 1.2f, doorAt.z) + into * 2f;
        foreach (float s in new[] { 1.3f, -1.3f })
            if (Physics.Raycast(probeFrom + side * s, -into, out RaycastHit wh, 4f, ~0, QueryTriggerInteraction.Ignore)) wallDist = Mathf.Min(wallDist, wh.distance);
        if (wallDist == float.MaxValue) { LastBinDebug = "no wall beside exit"; return false; }
        Vector3 wallLine = probeFrom - into * wallDist; // điểm trên mặt tường, thẳng hàng cửa
        float doorHalf = leaf != null ? Mathf.Abs(Vector3.Dot(leaf.bounds.extents, new Vector3(Mathf.Abs(side.x), 0f, Mathf.Abs(side.z)))) : 0.5f;
        doorHalf = Mathf.Clamp(doorHalf, 0.4f, 0.9f);

        var center = new Vector3(0f, 0.68f, 0.1f);
        var half = new Vector3(0.47f, 0.56f, 0.49f);
        Quaternion q = Quaternion.LookRotation(-into, Vector3.up); // +Z (lưng, phía nắp) quay vào tường
        Vector3 wallFoot = new Vector3(wallLine.x, rt.position.y, wallLine.z);

        var keepClear = new List<(Bounds b, float r)>();
        foreach (HidingSpot hs in room.GetComponentsInChildren<HidingSpot>()) keepClear.Add((AllBounds(hs.gameObject), 1.2f));
        var spawnPts = new List<RoomSpawnPoint>();
        room.GetSpawnPoints(RoomSpawnPoint.SpawnType.PlayerSpawn, spawnPts);
        foreach (RoomSpawnPoint sp in spawnPts) keepClear.Add((new Bounds(sp.transform.position, Vector3.zero), 1.2f)); // chỗ người chơi xuất hiện
        foreach (Interactable it in room.GetComponentsInChildren<Interactable>())
            if (!(it is HidingSpot) && !(it is ExitDoor) && !(it is TrashBin)) keepClear.Add((new Bounds(it.transform.position, Vector3.zero), 1.1f));
        foreach (Transform tr in room.transform)
        {
            string nm = tr.name;
            if (nm.Contains("Rack") || nm.Contains("Shelf") || nm.Contains("Stand") || nm.Contains("Crate") || nm.Contains("Delivery"))
                keepClear.Add((AllBounds(tr.gameObject), 0.8f));
        }

        foreach (float s in new[] { 1f, -1f })
        {
            // Tâm khối bao thùng: cạnh cửa 30 cm, lùi khỏi tường đủ cho nắp mở
            Vector3 c = wallFoot + side * s * (doorHalf + 0.3f + half.x) + into * (half.z + 0.05f) + Vector3.up * center.y;
            Vector3 p = c - q * center;
            p.y = rt.position.y;
            c = p + q * center;
            // Dồn sát tường (tường có thể không thẳng hàng với khung cửa)
            float back = Gap(c, -into, half.z);
            if (back < 1f) { p -= into * Mathf.Max(0f, back - 0.03f); c = p + q * center; }
            string side0 = s > 0 ? "R" : "L";
            var hitCols = Physics.OverlapBox(c, half, q, ~0, QueryTriggerInteraction.Ignore);
            if (hitCols.Length > 0) { LastBinDebug += $"{side0}:hit {hitCols[0].name}; "; continue; }
            if (!Physics.Raycast(c, Vector3.down, out RaycastHit floor, 1f, ~0, QueryTriggerInteraction.Ignore) || floor.point.y > rt.position.y + 0.1f) { LastBinDebug += $"{side0}:no floor; "; continue; }
            if (TooCloseToDoor(room, c, 1.6f)) { LastBinDebug += $"{side0}:doorway; "; continue; } // ô cửa thông sang phòng khác
            if (Blocks(keepClear, c)) { LastBinDebug += $"{side0}:keepclear; "; continue; }
            pos = p;
            rot = q;
            LastBinDebug += $"{side0}:ok";
            return true;
        }
        return false;
    }

    /// <summary>Lý do lần đặt thùng gần nhất (kiểm thử).</summary>
    public static string LastBinDebug = "";

    private static float Gap(Vector3 c, Vector3 dir, float halfExtent) =>
        Physics.Raycast(c + Vector3.up * 0.2f, dir, out RaycastHit hit, 3f, ~0, QueryTriggerInteraction.Ignore) ? Mathf.Max(0f, hit.distance - halfExtent) : 3f;

    private static bool TooCloseToDoor(RoomModule room, Vector3 c, float minDist)
    {
        foreach (Doorway dw in room.Doorways)
        {
            if (dw == null || !dw.IsConnected) continue; // ô cửa đã bịt = tường, không tính
            Vector3 dd = dw.transform.position - c;
            dd.y = 0f;
            if (dd.magnitude < minDist) return true;
        }
        return false;
    }

    private static bool Blocks(List<(Bounds b, float r)> keepClear, Vector3 c)
    {
        foreach (var (kb, rad) in keepClear)
        {
            Vector3 dk = kb.ClosestPoint(new Vector3(c.x, kb.center.y, c.z)) - c;
            dk.y = 0f;
            if (dk.magnitude < rad) return true;
        }
        return false;
    }

    /// <summary>Chỗ trống trên sàn sảnh cho giá dựng tấm đứng tự do (không chồng đồ, cách xa lối cửa).</summary>
    private bool FindFloorSpot(RoomModule room, Vector3 half, out Vector3 pos, out Quaternion rot)
    {
        var pts = new List<RoomSpawnPoint>();
        room.GetSpawnPoints(RoomSpawnPoint.SpawnType.Prop, tmp);
        pts.AddRange(tmp);
        room.GetSpawnPoints(RoomSpawnPoint.SpawnType.FloorTask, tmp);
        pts.AddRange(tmp);
        foreach (RoomSpawnPoint p in pts)
        {
            if (p == null || p.Used) continue;
            for (int k = 0; k < 4; k++)
            {
                Quaternion q = room.transform.rotation * Quaternion.Euler(0f, k * 90f, 0f);
                // Gốc giá ở mép sau (z = 0), thân trải về -Z: tâm hộp lùi 0.3 m
                Vector3 o = p.transform.position + q * new Vector3(0f, 0f, half.z);
                Vector3 center = o + q * new Vector3(0f, half.y + 0.05f, -half.z);
                if (Physics.CheckBox(center, half + new Vector3(0.1f, 0f, 0.15f), q, ~0, QueryTriggerInteraction.Ignore)) continue;
                bool nearDoor = false;
                foreach (Doorway dw in room.Doorways)
                {
                    if (dw == null || !dw.IsConnected) continue;
                    Vector3 dd = dw.transform.position - center;
                    dd.y = 0f;
                    if (dd.magnitude < 2.2f) { nearDoor = true; break; }
                }
                if (nearDoor) continue;
                p.Used = true;
                pos = o;
                rot = q;
                return true;
            }
        }
        pos = default;
        rot = Quaternion.identity;
        return false;
    }

    /// <summary>Đặt món đồ đứng ngay trên mặt 'floorY' và giữ yên (kinematic) tới khi có người nhặt.</summary>
    private static void Stash(GameObject item, float floorY)
    {
        Physics.SyncTransforms();
        var b = new Bounds(item.transform.position, Vector3.zero);
        bool any = false;
        foreach (Collider c in item.GetComponentsInChildren<Collider>())
        {
            if (c.isTrigger) continue;
            if (!any) { b = c.bounds; any = true; }
            else b.Encapsulate(c.bounds);
        }
        if (any) item.transform.position += Vector3.up * (floorY - b.min.y + 0.003f);
        if (item.TryGetComponent(out Rigidbody rb))
        {
            rb.position = item.transform.position;
            rb.rotation = item.transform.rotation;
            rb.isKinematic = true;  // nhặt lên rồi thả ra thì có vật lý bình thường
            rb.useGravity = false;
        }
        AddImpactNoise(item);
    }

    /// <summary>Thỉnh thoảng vài vật liệu dư nằm rải rác trong nhà (ít hơn kho ở sảnh): kính, tấm tường, bóng đèn, ván gỗ.</summary>
    private void PlaceSpareMaterials(LevelGenerator gen)
    {
        var pool = new List<GameObject>();
        if (windowCount > 0 && glassPanePrefab != null) pool.Add(glassPanePrefab);
        if (panelNeeds.ContainsKey("wall_panel") && wallPanelPrefab != null) pool.Add(wallPanelPrefab);
        if (bulbTasks > 0 && bulbItemPrefab != null) pool.Add(bulbItemPrefab);
        if (plankPrefab != null) pool.Add(plankPrefab); // ván gỗ vụn (đồ ném / chặn cửa)
        if (pool.Count == 0 || rng.NextDouble() > spareMaterialChance) return;

        var spots = new List<(RoomSpawnPoint p, RoomModule room)>();
        foreach (RoomModule r in gen.Rooms)
        {
            if (r == null || r == gen.StartRoom) continue;
            r.GetSpawnPoints(RoomSpawnPoint.SpawnType.FloorTask, tmp);
            foreach (RoomSpawnPoint p in tmp) if (!p.Used) spots.Add((p, r));
        }
        Shuffle(spots);
        int n = Mathf.Min(spots.Count, 1 + rng.Next(2));
        for (int i = 0; i < n; i++)
        {
            var (p, room) = spots[i];
            GameObject prefab = pool[rng.Next(pool.Count)];
            // Bóng đèn: trên mặt bàn / trong ngăn kéo. Ván, kính, tấm tường: nằm sát tường dưới cửa sổ. Hết chỗ: nằm phẳng trên sàn.
            bool placed = prefab == bulbItemPrefab ? PlaceOnSurface(prefab, room, drawers: true) : PlaceUnderWindow(prefab, room);
            if (placed) continue;
            GameObject go = Spawn(prefab, p.transform.position, LieFlat(prefab, (float)rng.NextDouble() * 360f), room.transform);
            Stash(go, p.transform.position.y);
            p.Used = true;
        }
    }

    /// <summary>
    /// Phòng chưa có cửa sổ (cửa sổ vỡ = nhiệm vụ) thì thường có 1 cửa sổ lành ở tường ngoài: dựng từ prefab cửa sổ vỡ,
    /// bỏ ván + kính vỡ, hiện kính lành, gỡ tương tác. Chạy giống hệt trên mọi máy (cùng rng) nên không cần đồng bộ.
    /// </summary>
    private void PlaceDecoWindows(LevelGenerator gen)
    {
        if (brokenWindowPrefab == null) return;
        foreach (RoomModule room in gen.Rooms)
        {
            if (room == null || room.Category != RoomModule.RoomCategory.Room) continue;
            if (room.GetComponentInChildren<Repairable>() != null || rng.NextDouble() > decoWindowChance) continue;
            room.GetSpawnPoints(RoomSpawnPoint.SpawnType.WallTask, tmp);
            var walls = new List<RoomSpawnPoint>(tmp);
            Shuffle(walls);
            foreach (RoomSpawnPoint p in walls)
            {
                if (p.Used) continue;
                Vector3 intoWall = -p.transform.forward;
                if (!IsExteriorWall(p.transform.position + intoWall * 0.6f)) continue;
                Vector3 onWall = p.transform.position + intoWall * 0.05f;
                Quaternion rot = Quaternion.LookRotation(intoWall, Vector3.up);
                // Trước cửa sổ phải trống (không bị tủ sách, tủ lạnh che)
                if (Physics.CheckBox(onWall - intoWall * 0.15f, new Vector3(0.65f, 0.7f, 0.1f), rot, ~0, QueryTriggerInteraction.Ignore)) continue;
                GameObject w = Spawn(brokenWindowPrefab, onWall, rot, room.transform);
                w.name = "WindowDeco";
                foreach (MonoBehaviour mb in w.GetComponentsInChildren<MonoBehaviour>(true)) DestroyImmediate(mb);
                foreach (Collider c in w.GetComponentsInChildren<Collider>(true)) DestroyImmediate(c);
                foreach (string n in new[] { "BrokenVisual", "Boards" }) { Transform t = w.transform.Find(n); if (t != null) DestroyImmediate(t.gameObject); }
                Transform ok = w.transform.Find("RepairedVisual");
                if (ok != null) ok.gameObject.SetActive(true);
                WindowPortals.Apply(w);
                p.Used = true;
                break;
            }
        }
    }

    [Tooltip("Xác suất một phòng (chưa có cửa sổ vỡ) có cửa sổ lành trang trí")]
    [SerializeField, Range(0f, 1f)] private float decoWindowChance = 0.75f;

    // ================================================================ Đặt đồ rời cho hợp lý (nằm phẳng, trên bàn, dưới cửa sổ)

    /// <summary>Hướng xoay để món đồ NẰM (trục mỏng nhất hướng lên) với góc quay 'yaw' quanh trục đứng.</summary>
    private static Quaternion LieFlat(GameObject prefab, float yaw)
    {
        Vector3 s = LocalSize(prefab);
        Quaternion lay = Quaternion.identity;
        if (s.x < s.y && s.x <= s.z) lay = Quaternion.Euler(0f, 0f, 90f);
        else if (s.z < s.y && s.z < s.x) lay = Quaternion.Euler(90f, 0f, 0f);
        return Quaternion.Euler(0f, yaw, 0f) * lay;
    }

    /// <summary>Kích thước va chạm của prefab (hệ trục prefab, chưa xoay).</summary>
    private static Vector3 LocalSize(GameObject prefab)
    {
        Bounds b = default;
        bool any = false;
        foreach (Collider c in prefab.GetComponentsInChildren<Collider>(true))
        {
            if (c.isTrigger) continue;
            Vector3 scale = c.transform.lossyScale;
            Bounds cb;
            if (c is BoxCollider bc) cb = new Bounds(prefab.transform.InverseTransformPoint(c.transform.TransformPoint(bc.center)), Vector3.Scale(bc.size, scale));
            else if (c is SphereCollider sc) cb = new Bounds(prefab.transform.InverseTransformPoint(c.transform.TransformPoint(sc.center)), Vector3.one * sc.radius * 2f * scale.x);
            else if (c is CapsuleCollider cc) cb = new Bounds(prefab.transform.InverseTransformPoint(c.transform.TransformPoint(cc.center)), Vector3.one * cc.height * scale.y);
            else if (c is MeshCollider mc && mc.sharedMesh != null) cb = new Bounds(mc.sharedMesh.bounds.center, Vector3.Scale(mc.sharedMesh.bounds.size, scale));
            else continue;
            if (!any) { b = cb; any = true; } else b.Encapsulate(cb);
        }
        return any ? b.size : Vector3.one * 0.2f;
    }

    /// <summary>Đặt món đồ trên mặt bàn / tủ đầu giường trong phòng; drawers = hết mặt bàn thì cho vào một ngăn kéo.</summary>
    private bool PlaceOnSurface(GameObject prefab, RoomModule room, bool drawers)
    {
        List<Transform> surfaces = FurnitureStorage.SurfacesIn(room);
        Shuffle(surfaces);
        foreach (Transform s in surfaces)
        {
            if (!FurnitureStorage.TryTopSpot(s, rng, out Vector3 top)) continue;
            Quaternion rot = prefab == bulbItemPrefab ? Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f) : LieFlat(prefab, (float)rng.NextDouble() * 360f);
            GameObject go = Spawn(prefab, top, rot, room.transform);
            Stash(go, top.y);
            return true;
        }
        if (!drawers) return false;
        var list = new List<StorageCompartment>();
        foreach (StorageCompartment c in room.GetComponentsInChildren<StorageCompartment>())
            if (c.Type == StorageCompartment.Kind.Drawer) list.Add(c);
        if (list.Count == 0) return false;
        GameObject item = Spawn(prefab, room.transform.position, Quaternion.identity, room.transform);
        if (item.TryGetComponent(out Rigidbody rb)) { rb.isKinematic = true; rb.useGravity = false; }
        FurnitureStorage.PutInside(list[rng.Next(list.Count)], item, rng);
        AddImpactNoise(item);
        return true;
    }

    /// <summary>Tấm phẳng / ván dài: nằm sát chân tường ngay dưới một cửa sổ của phòng, cạnh dài song song tường.</summary>
    private bool PlaceUnderWindow(GameObject prefab, RoomModule room)
    {
        var windows = new List<Transform>();
        foreach (Repairable r in room.GetComponentsInChildren<Repairable>()) windows.Add(r.transform);
        Shuffle(windows);
        // Neo: cửa sổ trước (đồ để sửa cửa sổ nằm ngay dưới), rồi các mảng chân tường trống (điểm WallTask chưa dùng)
        var anchors = new List<(Vector3 pos, Vector3 inward)>();
        foreach (Transform w in windows) anchors.Add((w.position, -w.forward)); // cửa sổ: +Z hướng vào tường
        room.GetSpawnPoints(RoomSpawnPoint.SpawnType.WallTask, tmp);
        var walls = new List<RoomSpawnPoint>(tmp);
        Shuffle(walls);
        foreach (RoomSpawnPoint p in walls) if (!p.Used) anchors.Add((p.transform.position, p.transform.forward));
        if (anchors.Count == 0) return false;

        Vector3 size = LocalSize(prefab);
        float thin = Mathf.Min(size.x, Mathf.Min(size.y, size.z));
        float longest = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
        float across = size.x + size.y + size.z - thin - longest; // chiều sâu tính từ chân tường ra
        Bounds rb = room.GetWorldBounds();
        Quaternion flat = LieFlat(prefab, 0f);
        // Trục dài của món đồ (thế giới) khi đã nằm
        Vector3 longLocal = size.x >= size.y && size.x >= size.z ? Vector3.right : size.z >= size.y ? Vector3.forward : Vector3.up;
        Vector3 longFlat = Vector3.ProjectOnPlane(flat * longLocal, Vector3.up);
        foreach ((Vector3 anchor, Vector3 dir) in anchors)
        {
            Vector3 inward = Vector3.ProjectOnPlane(dir, Vector3.up);
            if (inward.sqrMagnitude < 0.01f) continue;
            inward = Mathf.Abs(inward.x) > Mathf.Abs(inward.z) ? new Vector3(Mathf.Sign(inward.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(inward.z));
            Vector3 along = Vector3.Cross(Vector3.up, inward);
            for (int k = 0; k < 3; k++)
            {
                float slide = (k == 0 ? 0f : k == 1 ? 0.35f : -0.35f) + ((float)rng.NextDouble() - 0.5f) * 0.2f;
                Vector3 probe = new Vector3(anchor.x, rb.min.y + 1.2f, anchor.z) + inward * (across * 0.5f + 0.14f) + along * slide;
                if (!Physics.Raycast(probe, Vector3.down, out RaycastHit hit, 3f, ~0, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.9f) continue;
                if (!rb.Contains(hit.point + Vector3.up * 0.1f) || hit.point.y > rb.min.y + 0.3f) continue; // phải là sàn phòng
                float yaw = Vector3.SignedAngle(longFlat, along, Vector3.up) + ((float)rng.NextDouble() - 0.5f) * 8f;
                Vector3 half = new Vector3(longest * 0.5f, thin * 0.5f + 0.02f, across * 0.5f);
                if (Physics.CheckBox(hit.point + Vector3.up * (half.y + 0.04f), half, Quaternion.LookRotation(inward), ~0, QueryTriggerInteraction.Ignore))
                    continue; // vướng nội thất / tường
                GameObject go = Spawn(prefab, hit.point, Quaternion.Euler(0f, yaw, 0f) * flat, room.transform);
                Stash(go, hit.point.y);
                return true;
            }
        }
        return false;
    }

    /// <summary>Gắn giá treo lên một mảng tường trống của sảnh và treo dụng cụ lên. false nếu không tìm được chỗ.</summary>
    private bool HangToolsOnRack(RoomModule start)
    {
        if (toolRackPrefab == null || !FindWallSpot(start, 2.3f, out Vector3 pos, out Quaternion rot)) return false;

        GameObject rack = Spawn(toolRackPrefab, pos, rot, start.transform);
        Physics.SyncTransforms();
        Hang(hammerPrefab, rack.transform.Find("Slot_Hammer"), hammerNoise, start.transform);
        Hang(scrubBrushPrefab, rack.transform.Find("Slot_Mop"), 0f, start.transform);
        if (wallCount > 0) Hang(sledgehammerPrefab, rack.transform.Find("Slot_Sledgehammer"), sledgehammerNoise, start.transform);
        return true;
    }

    private void Hang(GameObject prefab, Transform slot, float noiseRadius, Transform parent)
    {
        if (prefab == null || slot == null) return;
        GameObject tool = SpawnTool(prefab, slot.position, noiseRadius, parent);
        if (tool == null) return;
        tool.transform.SetPositionAndRotation(slot.position, slot.rotation);
        if (tool.TryGetComponent(out Rigidbody body))
        {
            body.position = slot.position; // tránh nội suy kéo về tư thế lúc spawn
            body.rotation = slot.rotation;
        }
        // Treo cố định tới khi được nhặt (nhặt lên rồi thả ra thì có vật lý bình thường)
        if (tool.TryGetComponent(out Rigidbody rb))
        {
            rb.isKinematic = true;
            rb.useGravity = false;
        }
    }

    /// <summary>
    /// Tìm mảng tường trống trong phòng: rộng 'width', từ sàn tới 2.2m; mọi tia bắn vào phải trúng vật liệu tường
    /// ở cùng khoảng cách (không có cửa, cột ốp), phía trước không có đồ đạc / tranh treo. Trả về điểm chân tường + hướng (+Z vào tường).
    /// </summary>
    public static bool FindWallSpot(RoomModule room, float width, out Vector3 pos, out Quaternion rot, bool deep = false)
    {
        pos = default;
        rot = Quaternion.identity;
        Vector3 size = room.Size;
        Transform rt = room.transform;
        var decor = new List<Bounds>();
        foreach (Transform group in new[] { rt.Find("Furniture"), rt.Find("FrontDoor"), rt.Find("Fireplace") })
        {
            if (group == null) continue;
            foreach (Renderer r in group.GetComponentsInChildren<Renderer>()) decor.Add(r.bounds);
        }

        Vector3[] dirs = { Vector3.forward, Vector3.back, Vector3.right, Vector3.left };
        foreach (Vector3 dLocal in dirs)
        {
            bool ns = Mathf.Abs(dLocal.z) > 0.5f;
            float halfOut = (ns ? size.z : size.x) * 0.5f;
            float halfAlong = (ns ? size.x : size.z) * 0.5f - width * 0.5f - 0.35f;
            Vector3 alongLocal = ns ? Vector3.right : Vector3.forward;
            for (float a = -halfAlong; a <= halfAlong + 0.01f; a += 0.4f)
            {
                Vector3 dir = rt.TransformDirection(dLocal);
                Vector3 along = rt.TransformDirection(alongLocal);
                Vector3 baseInside = rt.TransformPoint(alongLocal * a + dLocal * (halfOut - 1.1f));

                float first = -1f;
                bool ok = true;
                foreach (float y in new[] { 0.95f, 1.5f, 2.05f })
                {
                    foreach (float s in new[] { -0.5f, 0f, 0.5f })
                    {
                        Vector3 o = baseInside + along * (s * width) + Vector3.up * y;
                        if (!Physics.Raycast(o, dir, out RaycastHit hit, 1.4f, 1, QueryTriggerInteraction.Ignore)) { ok = false; break; }
                        Renderer r = hit.collider.GetComponent<Renderer>();
                        if (r == null || r.sharedMaterial == null || r.sharedMaterial.name != RoomPainter.WallMaterialName) { ok = false; break; }
                        if (first < 0f) first = hit.distance;
                        else if (Mathf.Abs(hit.distance - first) > 0.03f) { ok = false; break; }
                    }
                    if (!ok) break;
                }
                if (!ok) continue;

                Vector3 wallPoint = baseInside + dir * first;
                wallPoint.y = rt.position.y;
                // Không đặt trong vùng cánh cửa quét (cửa gắn sau, lúc này chưa có collider)
                bool nearDoor = false;
                foreach (Doorway dw in room.Doorways)
                {
                    if (dw == null || !dw.IsConnected) continue;
                    Vector3 dd = dw.transform.position - wallPoint;
                    dd.y = 0f;
                    // Đồ sâu (kệ) tránh cả vùng cánh cửa mở quét; đồ mỏng sát tường (giá treo) chỉ cần không che ô cửa
                    float clear = deep ? RoomGrid.DoorWidth + 0.25f : 0.25f;
                    if (dd.magnitude < width * 0.5f + RoomGrid.DoorWidth * 0.5f + clear) { nearDoor = true; break; }
                }
                if (nearDoor) continue;
                // Chỗ trống phía trước: không đồ đạc (collider) và không tranh / đồ treo (renderer)
                Vector3 c = wallPoint - dir * 0.3f + Vector3.up * 1.1f;
                Vector3 half = new Vector3(width * 0.5f, 1.0f, 0.26f);
                Quaternion q = Quaternion.LookRotation(dir);
                if (Physics.CheckBox(c, half, q, ~0, QueryTriggerInteraction.Ignore)) continue;
                var area = new Bounds(c, new Vector3(width + Mathf.Abs(dir.z) * 0f, 2f, 0.6f));
                area.size = ns ? new Vector3(width, 2f, 0.6f) : new Vector3(0.6f, 2f, width);
                bool blocked = false;
                foreach (Bounds b in decor) if (b.Intersects(area)) { blocked = true; break; }
                if (blocked) continue;

                pos = wallPoint;
                rot = q;
                return true;
            }
        }
        return false;
    }

    private GameObject SpawnTool(GameObject prefab, Vector3 pos, float noiseRadius, Transform parent)
    {
        if (prefab == null) return null;

        GameObject tool = Spawn(prefab, pos + Vector3.up * 0.3f, Quaternion.Euler(0f, 0f, 90f), parent);
        AddImpactNoise(tool);

        // Tầm với tính từ mắt (~1.6m): 2m chỉ chạm được vết bẩn ngay dưới chân -> nới ra
        if (tool.TryGetComponent(out UsableItem usable))
            usable.useRange = Mathf.Max(usable.useRange, usable is CleaningTool ? minCleanReach : minHammerReach);

        if (noiseRadius > 0f && tool.TryGetComponent(out HammerTool hammer))
        {
            var emitter = tool.AddComponent<NoiseEmitter>();
            emitter.radius = noiseRadius;
            emitter.type = NoiseType.Tool;
            hammer.onHit.AddListener(emitter.Emit);
        }
        return tool;
    }

    private void SpawnPile(GameObject prefab, int count, Vector3 pos, Quaternion baseRot, float step, Transform parent)
    {
        if (prefab == null) return;
        for (int i = 0; i < count; i++)
        {
            Quaternion rot = Quaternion.Euler(0f, i % 2 == 0 ? 0f : 12f, 0f) * baseRot;
            GameObject item = Spawn(prefab, pos + Vector3.up * (0.15f + i * step), rot, parent);
            AddImpactNoise(item);
        }
    }

    // ================================================================ Biến thể sửa chữa + đồ ném

    [Header("Biến thể (Resources/RepairVariants, Resources/Throwables)")]
    [Tooltip("Tỉ lệ lỗ tường dùng hình khác hình vuông")]
    [SerializeField, Range(0f, 1f)] private float slotVariantChance = 0.6f;
    [Tooltip("Xác suất có lỗ thủng lớn ở lối đi (dễ -> khó)")]
    [SerializeField] private Vector2 breachChance = new Vector2(0.5f, 0.8f);
    [SerializeField] private Vector2Int throwableCount = new Vector2Int(4, 7);

    private readonly List<GameObject> slotVariants = new List<GameObject>();
    private readonly Dictionary<string, GameObject> panelPrefabs = new Dictionary<string, GameObject>();
    private readonly List<GameObject> throwablePrefabs = new List<GameObject>();
    private readonly Dictionary<string, int> panelNeeds = new Dictionary<string, int>();
    private GameObject breachPrefab;

    /// <summary>Nạp prefab theo thứ tự tên (giống nhau trên mọi máy -> nhà online vẫn trùng khớp).</summary>
    private void LoadVariants()
    {
        slotVariants.Clear();
        panelPrefabs.Clear();
        throwablePrefabs.Clear();
        breachPrefab = null;

        GameObject[] all = Resources.LoadAll<GameObject>("RepairVariants");
        System.Array.Sort(all, (a, b) => string.CompareOrdinal(a.name, b.name));
        foreach (GameObject g in all)
        {
            if (g.name == "WallBreach") breachPrefab = g;
            else if (g.name.StartsWith("WallSlot_")) slotVariants.Add(g);
            else if (g.TryGetComponent(out PickableItem p)) panelPrefabs[p.itemId] = g;
        }
        if (wallPanelPrefab != null && wallPanelPrefab.TryGetComponent(out PickableItem wp)) panelPrefabs[wp.itemId] = wallPanelPrefab;

        shelfPrefab = Resources.Load<GameObject>("Supplies/SupplyShelf");
        panelRackPrefab = Resources.Load<GameObject>("Supplies/PanelRack");
        bulbItemPrefab = Resources.Load<GameObject>("Chores/LightBulb");
        trashBagPrefab = Resources.Load<GameObject>("Chores/TrashBag");
        rollerPrefab = Resources.Load<GameObject>("Chores/PaintRoller");
        binPrefab = Resources.Load<GameObject>("Chores/TrashBin");
        boardPrefab = Resources.Load<GameObject>("Chores/SqueakyBoard");
        paintPrefab = Resources.Load<GameObject>("Chores/PaintPatch");

        GameObject[] th = Resources.LoadAll<GameObject>("Throwables");
        System.Array.Sort(th, (a, b) => string.CompareOrdinal(a.name, b.name));
        throwablePrefabs.AddRange(th);
    }

    private GameObject PanelPrefabFor(string itemId) => panelPrefabs.TryGetValue(itemId, out GameObject g) ? g : null;

    private void NeedPanel(string itemId)
    {
        if (string.IsNullOrEmpty(itemId)) return;
        panelNeeds.TryGetValue(itemId, out int n);
        panelNeeds[itemId] = n + 1;
    }

    /// <summary>Chọn hình lỗ tường; hình không vừa chỗ (chạm cửa, lòi khỏi tường) thì dùng lỗ vuông gốc.</summary>
    private GameObject PickSlotPrefab(Vector3 onWall, Quaternion rot, RoomModule room)
    {
        if (slotVariants.Count == 0 || rng.NextDouble() >= slotVariantChance || Ramp(LevelPlan.Chore.Shapes) <= 0f) return wallSlotPrefab;
        GameObject v = slotVariants[rng.Next(slotVariants.Count)];
        if (!v.TryGetComponent(out BoxCollider bc)) return wallSlotPrefab;
        float half = bc.size.y * 0.5f;
        float local = onWall.y - room.transform.position.y;
        if (local - half < 0.12f || local + half > room.Size.y - 0.15f) return wallSlotPrefab;
        if (BlocksDoorwayBox(bc, onWall, rot, room)) return wallSlotPrefab;
        return v;
    }

    /// <summary>
    /// Lỗ thủng lớn ở 1 lối đi giữa 2 phòng (không phải sảnh): người chơi + quái đi xuyên qua được tới khi lắp tấm ván ép
    /// và đóng 6 đinh. Chỉ chọn lối mà bịt lại vẫn đi được tới mọi phòng (không cắt đôi căn nhà).
    /// </summary>
    /// <summary>
    /// Lỗ thủng lớn (cỡ cửa đi) ở lối dẫn vào một nhánh nhỏ cuối nhà (1-3 phòng). Đi xuyên qua được tới khi vá bằng ván ép.
    /// Nhà sinh dạng cây nên vá lại = chặn nhánh phía sau -> chỉ cho vá khi nhánh đó đã xong việc và không còn ai ở trong
    /// (không bao giờ bị kẹt / mất nhiệm vụ). Lỗ đứng ở lối có vòng (hiếm) thì vá lúc nào cũng được.
    /// </summary>
    private void PlaceWallBreach(LevelGenerator gen)
    {
        if (breachPrefab == null || gen.StartRoom == null || !RollTask(breachChance, LevelPlan.Chore.Breach)) return;
        var candidates = new List<(Doorway door, List<RoomModule> behind)>();
        var seen = new HashSet<Doorway>();
        foreach (RoomModule room in gen.Rooms)
        {
            if (room == null) continue;
            foreach (Doorway d in room.Doorways)
            {
                if (d == null || !d.IsConnected || seen.Contains(d)) continue;
                seen.Add(d);
                seen.Add(d.ConnectedTo);
                if (d.Blocked || d.ConnectedTo.Blocked) continue;
                if (d.Room == gen.StartRoom || d.ConnectedTo.Room == gen.StartRoom) continue;
                List<RoomModule> behind = CutOffRooms(gen, d);
                if (behind.Count <= 3) candidates.Add((d, behind));
            }
        }
        if (candidates.Count == 0) return;

        var (pick, cutOff) = candidates[rng.Next(candidates.Count)];
        breachInfo = $" | lỗ thủng ở lối vào {(cutOff.Count > 0 ? cutOff[0].name : pick.Room.name)} (sau lỗ: {cutOff.Count} phòng)";
        GameObject b = Spawn(breachPrefab, pick.transform.position, pick.transform.rotation, pick.transform.parent);
        pick.MarkBlocked(); // không gắn cửa vào lối này
        if (b.TryGetComponent(out WallSlot ws))
        {
            ws.onSecured.AddListener(() => QuestLog.Report(QuestPanels));
            NeedPanel(ws.RequiredPanelId);
            if (cutOff.Count > 0)
            {
                var areas = new List<Bounds>();
                foreach (RoomModule r in cutOff) areas.Add(r.GetWorldBounds());
                ws.SealBlocker = () => BreachBlockReason(areas, ws);
            }
        }
        slotCount++;
    }

    /// <summary>Lý do chưa vá được lỗ thủng: còn người / còn việc trong các phòng phía sau (null = vá được).</summary>
    private static string BreachBlockReason(List<Bounds> areas, WallSlot self)
    {
        bool Inside(Vector3 p)
        {
            foreach (Bounds b in areas) if (b.Contains(p)) return true;
            return false;
        }

        foreach (PlayerTarget t in PlayerTarget.All)
            if (t != null && t.IsAlive && Inside(t.Position + Vector3.up * 0.3f)) return "Someone is still on the other side!";

        foreach (Dirt d in FindObjectsByType<Dirt>(FindObjectsSortMode.None))
            if (d != null && Inside(d.transform.position + Vector3.up * 0.1f)) return "Finish the rooms behind this hole first";
        foreach (Repairable r in FindObjectsByType<Repairable>(FindObjectsSortMode.None))
            if (r != null && !r.IsRepaired && Inside(r.transform.position)) return "Finish the rooms behind this hole first";
        foreach (WallSlot s in FindObjectsByType<WallSlot>(FindObjectsSortMode.None))
            if (s != null && s != self && s.State != WallSlot.SlotState.Secured && Inside(s.transform.position)) return "Finish the rooms behind this hole first";
        foreach (ChoreTask c in ChoreTask.All)
            if (c != null && !c.IsDone && Inside(c.transform.position + Vector3.up * 0.1f)) return "Finish the rooms behind this hole first";
        foreach (PickableItem it in FindObjectsByType<PickableItem>(FindObjectsSortMode.None))
            if (it != null && it.itemId == TrashBin.BagId && Inside(it.transform.position)) return "There's still trash to haul out back there";
        return null;
    }

    /// <summary>Các phòng bị tách khỏi sảnh nếu lối 'cut' bị chặn (rỗng = vẫn nối, có vòng).</summary>
    private static List<RoomModule> CutOffRooms(LevelGenerator gen, Doorway cut)
    {
        var visited = new HashSet<RoomModule> { gen.StartRoom };
        var queue = new Queue<RoomModule>();
        queue.Enqueue(gen.StartRoom);
        while (queue.Count > 0)
        {
            RoomModule r = queue.Dequeue();
            foreach (Doorway d in r.Doorways)
            {
                if (d == null || !d.IsConnected || d == cut || d == cut.ConnectedTo) continue;
                RoomModule next = d.ConnectedTo.Room;
                if (next != null && visited.Add(next)) queue.Enqueue(next);
            }
        }
        var result = new List<RoomModule>();
        foreach (RoomModule r in gen.Rooms) if (r != null && !visited.Contains(r)) result.Add(r);
        return result;
    }

    /// <summary>Rải đồ ném (gạch, lon, vịt cao su, ủng) trên sàn các phòng.</summary>
    private void PlaceThrowables(LevelGenerator gen)
    {
        if (throwablePrefabs.Count == 0) return;
        var rooms = new List<RoomModule>();
        foreach (RoomModule r in gen.Rooms)
            if (r != null && r != gen.StartRoom && r.Category == RoomModule.RoomCategory.Room) rooms.Add(r);
        if (rooms.Count == 0) return;

        int count = throwableCount.x + rng.Next(Mathf.Max(1, throwableCount.y - throwableCount.x + 1));
        for (int i = 0; i < count; i++)
        {
            RoomModule room = rooms[rng.Next(rooms.Count)];
            room.GetSpawnPoints(RoomSpawnPoint.SpawnType.FloorTask, tmp);
            RoomSpawnPoint spot = null;
            foreach (RoomSpawnPoint p in tmp) if (!p.Used) { spot = p; break; }
            if (spot == null) continue;
            GameObject prefab = throwablePrefabs[rng.Next(throwablePrefabs.Count)];
            if (rng.NextDouble() < 0.45 && PlaceOnSurface(prefab, room, drawers: false)) continue; // gần nửa số đồ ném nằm trên mặt bàn
            spot.Used = true;
            GameObject go = Spawn(prefab, spot.transform.position + Vector3.up * 0.25f,
                Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f), room.transform);
            AddImpactNoise(go);
        }
    }

    private static void AddImpactNoise(GameObject go)
    {
        if (go.GetComponent<Rigidbody>() != null && go.GetComponent<ImpactNoise>() == null)
            go.AddComponent<ImpactNoise>();
    }

    // ================================================================ Việc vặt

    [Header("Việc vặt (Resources/Chores) - số lượng x = độ khó 0, y = độ khó 1")]
    [SerializeField] private Vector2Int bulbCount = new Vector2Int(1, 3);
    [SerializeField] private Vector2Int squeakyCount = new Vector2Int(2, 4);
    [SerializeField] private Vector2Int trashCount = new Vector2Int(2, 4);
    [SerializeField] private Vector2Int paintCount = new Vector2Int(1, 3);
    [SerializeField] private int bulbReward = 20, boardReward = 15, trashReward = 10, paintReward = 20;
    [Tooltip("Đáy vùng với tới đèn trần (m tính từ sàn) - người chơi cao ~1m")]
    [SerializeField] private float bulbReachBottom = 1.7f;

    private const string QuestBulbs = "replace_bulbs";
    private const string QuestBoards = "fix_floorboards";
    private const string QuestTrash = "haul_trash";
    private const string QuestPaint = "repaint_walls";

    private GameObject bulbItemPrefab, trashBagPrefab, rollerPrefab, binPrefab, boardPrefab, paintPrefab;
    private int bulbTasks, boardTasks, bagTasks, paintTasks;

    private int ChoreCount(Vector2Int range)
    {
        int n = Mathf.RoundToInt(Mathf.Lerp(range.x, range.y, difficulty)) + rng.Next(3) - 1;
        return Mathf.Clamp(n, range.x, range.y);
    }

    private void Shuffle<T>(List<T> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }
    }

    private void PlaceChores(LevelGenerator gen)
    {
        var rooms = new List<RoomModule>();
        foreach (RoomModule r in gen.Rooms) if (r != null && r != gen.StartRoom) rooms.Add(r);
        if (rooms.Count == 0) return;

        // ----- Ván sàn kêu: điểm sàn trống ở mọi loại phòng (hành lang cũng được - đúng chỗ hay đi qua)
        if (boardPrefab != null)
        {
            var spots = new List<(RoomSpawnPoint p, RoomModule room)>();
            foreach (RoomModule r in rooms)
            {
                r.GetSpawnPoints(RoomSpawnPoint.SpawnType.FloorTask, tmp);
                foreach (RoomSpawnPoint p in tmp) if (!p.Used) spots.Add((p, r));
            }
            Shuffle(spots);
            int want = TaskCount(squeakyCount, LevelPlan.Chore.Boards);
            foreach (var (p, room) in spots)
            {
                if (boardTasks >= want) break;
                Quaternion rot = room.transform.rotation * Quaternion.Euler(0f, rng.Next(2) * 90f, 0f);
                Vector3 pos = p.transform.position;
                if (Physics.CheckBox(pos + Vector3.up * 0.3f, new Vector3(0.3f, 0.22f, 0.72f), rot, ~0, QueryTriggerInteraction.Ignore)) continue;
                GameObject b = Spawn(boardPrefab, pos, rot, room.transform);
                if (b.TryGetComponent(out SqueakyBoard sb)) { sb.questId = QuestBoards; sb.SetReward(boardReward); }
                Physics.SyncTransforms();
                p.Used = true;
                boardTasks++;
            }
        }

        // ----- Tường bong tróc: điểm WallTask còn trống, mặt tường phẳng phía sau
        if (paintPrefab != null && paintPrefab.TryGetComponent(out BoxCollider paintBox))
        {
            var spots = new List<(RoomSpawnPoint p, RoomModule room)>();
            foreach (RoomModule r in rooms)
            {
                if (r.Category == RoomModule.RoomCategory.Room || r.Category == RoomModule.RoomCategory.Corridor)
                {
                    r.GetSpawnPoints(RoomSpawnPoint.SpawnType.WallTask, tmp);
                    foreach (RoomSpawnPoint p in tmp) if (!p.Used) spots.Add((p, r));
                }
            }
            Shuffle(spots);
            int want = TaskCount(paintCount, LevelPlan.Chore.Paint);
            foreach (var (p, room) in spots)
            {
                if (paintTasks >= want) break;
                Vector3 intoWall = -p.transform.forward;
                intoWall.y = 0f;
                intoWall.Normalize();
                Vector3 onWall = p.transform.position + intoWall * 0.05f;
                onWall.y = room.transform.position.y + 0.95f;
                Quaternion rot = Quaternion.LookRotation(intoWall, Vector3.up);
                if (!FlatWallBehind(onWall - intoWall * 0.4f, intoWall, rot * Vector3.right, paintBox.size.x * 0.5f, paintBox.size.y * 0.5f)) continue;
                if (BlocksDoorwayBox(paintBox, onWall, rot, room)) continue;
                GameObject g = Spawn(paintPrefab, onWall, rot, room.transform);
                if (g.TryGetComponent(out PaintPatch pp)) { pp.questId = QuestPaint; pp.SetReward(paintReward); }
                p.Used = true;
                paintTasks++;
            }
        }

        // ----- Túi rác: sàn các phòng thường
        if (trashBagPrefab != null && binPrefab != null)
        {
            var spots = new List<(RoomSpawnPoint p, RoomModule room)>();
            foreach (RoomModule r in rooms)
            {
                if (r.Category != RoomModule.RoomCategory.Room) continue;
                r.GetSpawnPoints(RoomSpawnPoint.SpawnType.FloorTask, tmp);
                foreach (RoomSpawnPoint p in tmp) if (!p.Used) spots.Add((p, r));
            }
            Shuffle(spots);
            int want = TaskCount(trashCount, LevelPlan.Chore.Trash);
            foreach (var (p, room) in spots)
            {
                if (bagTasks >= want) break;
                GameObject bag = Spawn(trashBagPrefab, p.transform.position + Vector3.up * 0.3f,
                    Quaternion.Euler(0f, (float)rng.NextDouble() * 360f, 0f), room.transform);
                AddImpactNoise(bag);
                p.Used = true;
                bagTasks++;
            }
        }

        // ----- Bóng đèn cháy: đèn trần ở các phòng (không phải sảnh)
        if (bulbItemPrefab != null)
        {
            var lamps = new List<(Light l, RoomModule room)>();
            foreach (RoomModule r in rooms)
            {
                foreach (Light l in r.Lights)
                    if (l != null && l.transform.position.y - r.transform.position.y > bulbReachBottom + 0.4f) lamps.Add((l, r));
            }
            Shuffle(lamps);
            int want = TaskCount(bulbCount, LevelPlan.Chore.Bulbs);
            for (int i = 0; i < lamps.Count && bulbTasks < want; i++)
            {
                var (l, room) = lamps[i];
                var go = new GameObject("BulbSocket");
                go.layer = LayerMask.NameToLayer("Interactable");
                go.transform.SetParent(room.transform, false);
                float floorY = room.transform.position.y;
                float top = l.transform.position.y + 0.1f, bottom = floorY + bulbReachBottom;
                go.transform.SetPositionAndRotation(new Vector3(l.transform.position.x, (top + bottom) * 0.5f, l.transform.position.z), Quaternion.identity);
                var col = go.AddComponent<BoxCollider>();
                col.isTrigger = true; // không chặn đồ ném, chỉ để tia tương tác bắt được
                col.size = new Vector3(0.7f, top - bottom, 0.7f);
                var socket = go.AddComponent<BulbSocket>();
                socket.Setup(l, bulbReward);
                socket.questId = QuestBulbs;
                bulbTasks++;
            }
        }
    }

    /// <summary>Phía trước (theo 'dir') là mặt tường phẳng, đúng vật liệu tường, rộng 2*halfW, cao 2*halfH quanh 'center'.</summary>
    private static bool FlatWallBehind(Vector3 center, Vector3 dir, Vector3 right, float halfW, float halfH)
    {
        float first = -1f;
        foreach (float y in new[] { -halfH * 0.8f, halfH * 0.8f })
        {
            foreach (float s in new[] { -halfW, 0f, halfW })
            {
                Vector3 o = center + right * s + Vector3.up * y;
                if (!Physics.Raycast(o, dir, out RaycastHit hit, 0.8f, 1, QueryTriggerInteraction.Ignore)) return false;
                Renderer r = hit.collider.GetComponent<Renderer>();
                if (r == null || r.sharedMaterial == null || r.sharedMaterial.name != RoomPainter.WallMaterialName) return false;
                if (first < 0f) first = hit.distance;
                else if (Mathf.Abs(hit.distance - first) > 0.05f) return false;
            }
        }
        return true;
    }

    // ================================================================ Khác

    private static GameObject Spawn(GameObject prefab, Vector3 pos, Quaternion rot, Transform parent)
    {
        GameObject go = Instantiate(prefab, pos, rot, parent);
        go.name = prefab.name;
        return go;
    }

    /// <summary>Vào nhà ở cấp vừa mở loại việc mới: báo cho người chơi.</summary>
    private IEnumerator AnnounceUnlocks()
    {
        LevelPlan.Recipe plan = LevelPlan.Active;
        if (plan != null)
        {
            // Level statement: người chơi biết ngay căn nhà này "về" điều gì
            yield return new WaitForSeconds(1.5f);
            if (!newspaperPlaced)
                ScreenOverlay.Instance?.Toast($"Level {plan.number}: {plan.house ?? GameSession.HouseName(FindFirstObjectByType<LevelGenerator>()?.Seed ?? 0)}\n{plan.statement}", 7f);
            if (plan.moneyGoal < 1f)
            {
                yield return new WaitForSeconds(7.5f);
                ScreenOverlay.Instance?.Toast("Reach the goal to leave - every extra job you finish is bonus pay.", 5f);
            }
        }
        if (hasDelivery)
        {
            yield return new WaitForSeconds(2.5f);
            ScreenOverlay.Instance?.Toast("Your HauntMart order is in the crate in the foyer.", 4f);
        }
        if (plan != null) yield break; // căn nhà cốt truyện: statement ở trên đã nói điều mới
        List<string> fresh = UnlockedAt(jobLevel);
        if (fresh.Count == 0) yield break;
        yield return new WaitForSeconds(4f);
        ScreenOverlay.Instance?.Toast($"Crew level {jobLevel} - new job: {string.Join(", ", fresh)}", 5f);
    }

    /// <summary>Đinh gỉ chĩa lên từ ván sàn (LevelPlan.nailHazards): giẫm phải mất ít máu và bắt đầu chảy máu.</summary>
    private void PlaceNailHazards(LevelGenerator gen)
    {
        LevelPlan.Recipe plan = LevelPlan.Active;
        if (plan == null || plan.nailHazards <= 0) return;
        var rooms = new List<RoomModule>();
        foreach (RoomModule r in gen.Rooms) if (r != null && r != gen.StartRoom && !IsSealedRoomSafe(r)) rooms.Add(r);
        if (rooms.Count == 0) return;
        int placed = 0;
        for (int attempt = 0; attempt < plan.nailHazards * 6 && placed < plan.nailHazards; attempt++)
        {
            RoomModule room = rooms[rng.Next(rooms.Count)];
            Vector3 size = room.Size;
            Vector3 local = new Vector3((float)(rng.NextDouble() - 0.5) * size.x * 0.6f, 0f, (float)(rng.NextDouble() - 0.5) * size.z * 0.6f);
            // NavMesh chưa dựng lúc bày đồ: bắn tia xuống tìm sàn, tránh chỗ có đồ đạc chắn
            Vector3 top = room.transform.TransformPoint(local) + Vector3.up * 1.6f;
            if (!Physics.Raycast(top, Vector3.down, out RaycastHit hit, 3f, 1, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.9f) continue;
            if (Physics.CheckBox(hit.point + Vector3.up * 0.3f, new Vector3(0.4f, 0.25f, 0.4f), Quaternion.identity, 1, QueryTriggerInteraction.Ignore)) continue;
            NailHazard.Create(hit.point, (float)rng.NextDouble() * 360f, room.transform);
            placed++;
        }
    }

    private static bool IsSealedRoomSafe(RoomModule r) => MonsterBase.IsSealedRoom(r);

    private IEnumerator SetMoneyGoalNextFrame()
    {
        yield return null; // các nhiệm vụ tự đăng ký giá trị trong Start()
        RenovationManager m = RenovationManager.Instance;
        if (m != null && m.TotalValue > 0)
            m.SetMoneyGoal(Mathf.CeilToInt(m.TotalValue * (LevelPlan.Active != null ? LevelPlan.Active.moneyGoal : moneyGoalFraction))); // < 1: phần còn lại là việc tùy chọn (thưởng thêm)
    }
}
