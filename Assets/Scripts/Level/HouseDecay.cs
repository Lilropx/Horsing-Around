using System.Collections.Generic;
using UnityEngine;
using Random = System.Random;

/// <summary>
/// Làm căn nhà "hoang tàn" ngẫu nhiên theo seed mỗi lần LevelGenerator sinh nhà.
/// Độ hoang tàn tăng theo độ khó; sảnh vào nhẹ hơn.
///
/// Populate (trước khi bake NavMesh) — đụng tới đồ đạc:
///   tranh / đồng hồ / gương treo lệch hoặc rơi xuống dựa tường, ghế bị xô ngã, đèn cây đổ,
///   đồ nhỏ trên bàn bị lật, vải trắng phủ đồ (che luôn đồ trên mặt), TV cũ bật nhiễu sáng chập chờn.
/// Generated (sau khi RoomPainter tô màu) — chỉ hình ảnh, không collider:
///   tường: ố nước chảy, mốc, giấy dán tường bong, lỗ thủng lộ nan gỗ, vết cào, dấu tay kéo lê, bóng người cháy sém;
///   sàn: đống vữa vỡ, giấy vụn, ván gãy, vết loang, dấu chân bùn dẫn vào tường rồi biến mất;
///   trần: vết ố, mạng nhện ở góc, dây điện lủng lẳng.
/// </summary>
public partial class HouseDecay : MonoBehaviour
{
    [SerializeField] private LevelGenerator levelGenerator;
    [Tooltip("Chạy cả khi bấm Sinh trong Editor")]
    [SerializeField] private bool inEditMode;

    [Header("Mức độ")]
    [SerializeField, Range(0f, 1f)] private float baseIntensity = 0.55f;
    [Tooltip("Cộng thêm ở độ khó 1")]
    [SerializeField, Range(0f, 1f)] private float intensityAtMaxDifficulty = 0.45f;
    [SerializeField, Range(0f, 1f)] private float startRoomScale = 0.4f;

    [Header("Đồ đạc")]
    [SerializeField, Range(0f, 1f)] private float crookedChance = 0.6f;
    [SerializeField, Range(0f, 1f)] private float fallenFrameChance = 0.2f;
    [SerializeField, Range(0f, 1f)] private float knockChairChance = 0.4f;
    [SerializeField, Range(0f, 1f)] private float knockLampChance = 0.25f;
    [SerializeField, Range(0f, 1f)] private float tipDecorChance = 0.3f;
    [SerializeField, Range(0f, 1f)] private float dustSheetChance = 0.4f;
    [SerializeField, Range(0f, 1f)] private float tvStaticChance = 0.5f;

    [Header("Chi tiết (số lượng ở mức 1)")]
    [SerializeField] private float wallDecalsPerCell = 3f;
    [SerializeField] private float floorClutterPerCell = 1.6f;
    [SerializeField, Range(0f, 1f)] private float footprintChance = 0.3f;
    [SerializeField, Range(0f, 1f)] private float handprintChance = 0.35f;
    [SerializeField, Range(0f, 1f)] private float silhouetteChance = 0.5f; // tối đa 1 lần mỗi nhà

    [Header("Tài nguyên (để trống = tự tạo)")]
    [SerializeField] private Mesh boxMesh;
    [SerializeField] private Material opaqueTemplate;
    [SerializeField] private Material transparentTemplate;

    // Màu
    private static readonly Color Stain = new Color(0.32f, 0.25f, 0.15f);
    private static readonly Color Mold = new Color(0.1f, 0.12f, 0.07f);
    private static readonly Color Soot = new Color(0.04f, 0.035f, 0.035f);
    private static readonly Color Hole = new Color(0.03f, 0.025f, 0.02f);
    private static readonly Color Lath = new Color(0.38f, 0.26f, 0.15f);
    private static readonly Color PlasterBack = new Color(0.62f, 0.58f, 0.5f);
    private static readonly Color Blood = new Color(0.22f, 0.02f, 0.02f);
    private static readonly Color Mud = new Color(0.12f, 0.09f, 0.06f);
    private static readonly Color Paper = new Color(0.82f, 0.78f, 0.66f);
    private static readonly Color Rubble = new Color(0.68f, 0.64f, 0.56f);
    private static readonly Color Dust = new Color(0.45f, 0.43f, 0.4f);
    private static readonly Color Plank = new Color(0.3f, 0.2f, 0.12f);
    private static readonly Color Sheet = new Color(0.8f, 0.78f, 0.72f);
    private static readonly Color Wire = new Color(0.05f, 0.05f, 0.05f);
    private static readonly Color WebColor = new Color(0.85f, 0.85f, 0.85f, 0.28f);

    private readonly Dictionary<Color, Material> mats = new Dictionary<Color, Material>();

    private Random rng;
    private float intensity;
    private bool silhouetteUsed;
    private MaterialPropertyBlock mpb;
    private readonly List<RoomModule> rooms = new List<RoomModule>();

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

    private bool Allowed => Application.isPlaying || inEditMode;

    private float RoomIntensity(LevelGenerator gen, RoomModule room) =>
        room == gen.StartRoom ? intensity * startRoomScale : intensity;

    // ================================================================ Populate: đồ đạc

    private void OnPopulate(LevelGenerator gen)
    {
        if (!Allowed) return;
        intensity = Mathf.Clamp01(baseIntensity + intensityAtMaxDifficulty * gen.Difficulty);
        rng = new Random(gen.Seed ^ 0xDECA1);
        silhouetteUsed = false;
        Sheeted.Clear();

        foreach (RoomModule room in gen.Rooms)
        {
            if (room == null) continue;
            Transform furniture = room.transform.Find("Furniture");
            if (furniture == null) continue;
            float k = RoomIntensity(gen, room);
            Transform decay = DecayRoot(room);

            var items = new List<Transform>();
            foreach (Transform t in furniture) items.Add(t);

            var sheeted = new List<Bounds>();
            foreach (Transform t in items)
            {
                string n = t.name;
                if (n.StartsWith("Painting") || n.StartsWith("Clock") || n.StartsWith("Mirror")) FrameDecay(room, t, k);
                else if (n.StartsWith("Dining_Chair") || n.StartsWith("Stool")) { if (Roll(knockChairChance * k * FurnitureBoost)) KnockOver(room, t); }
                else if (n.StartsWith("Lamp_Tall")) { if (Roll(knockLampChance * k * FurnitureBoost)) KnockOver(room, t); }
                else if (IsSheetable(n) && t.GetComponentInChildren<BatteryPickup>() == null && Roll(dustSheetChance * k)) { Sheeted.Add(t); sheeted.Add(DustSheet(decay, t)); }
                else if ((n.StartsWith("TV_Retro") || n.StartsWith("TV_Modern")) && Roll(tvStaticChance * k)) TvStatic(decay, t);
            }

            // Đồ nhỏ: nằm dưới vải phủ thì ẩn, không thì có thể bị lật
            foreach (Transform t in items)
            {
                if (t == null || !IsDecor(t.name)) continue;
                Bounds b = WorldBounds(t);
                bool covered = false;
                foreach (Bounds s in sheeted)
                {
                    if (b.center.x > s.min.x && b.center.x < s.max.x && b.center.z > s.min.z && b.center.z < s.max.z &&
                        b.min.y <= s.max.y + 0.05f) covered = true;
                }
                if (covered) t.gameObject.SetActive(false);
                else if (Roll(tipDecorChance * k * FurnitureBoost)) TipOver(t);
            }
        }
        Physics.SyncTransforms();
    }

    private static bool IsSheetable(string n) =>
        n.StartsWith("Sofa") || n.StartsWith("Armchair") || n.StartsWith("Bed_") || n.StartsWith("Dining_Table") ||
        n.StartsWith("Nightstand_") || n.StartsWith("Side_table"); // Desk / Dresser: ngăn kéo mở được, không phủ vải

    /// <summary>Nội thất đã bị phủ vải ở căn nhà hiện tại (LightingDirector không đặt pin lên mặt).</summary>
    public static readonly HashSet<Transform> Sheeted = new HashSet<Transform>();

    private static bool IsDecor(string n) =>
        n.StartsWith("Vase") || n.StartsWith("Book") || n.StartsWith("Mug") || n.StartsWith("Box_Open") ||
        n.StartsWith("Night_light") || n.StartsWith("DeskClock") || n.StartsWith("PottedPlant_Small") ||
        n.StartsWith("Newspaper") || n.StartsWith("Console") || n.StartsWith("DVD") || n.StartsWith("Gamepad") ||
        n.StartsWith("TV_remote") || n.StartsWith("Box_2") || n.StartsWith("Pillow");

    private void FrameDecay(RoomModule room, Transform t, float k)
    {
        if (Roll(fallenFrameChance * k * FurnitureBoost))
        {
            // Rơi xuống chân tường, dựa lưng vào tường
            Bounds b = WorldBounds(t);
            Vector3 into = t.forward; // mặt trước quay vào phòng
            t.position += Vector3.down * (b.min.y - room.transform.position.y - 0.01f) + into * 0.1f;
            t.RotateAround(new Vector3(b.center.x, room.transform.position.y, b.center.z) + into * 0.1f, t.right, -14f);
        }
        else if (Roll(crookedChance * k))
        {
            float a = Range(6f, 22f) * (rng.Next(2) == 0 ? -1f : 1f);
            t.Rotate(Vector3.forward, a, Space.Self);
        }
    }

    private void KnockOver(RoomModule room, Transform t)
    {
        Vector3 pos = t.position;
        Quaternion rot = t.rotation;
        Bounds before = WorldBounds(t);

        Vector3[] axes = { t.right, -t.right, t.forward, -t.forward };
        Vector3 axis = axes[rng.Next(axes.Length)];
        t.RotateAround(before.center, axis, 88f + Range(-4f, 4f));
        Bounds after = WorldBounds(t);
        t.position += Vector3.up * (room.transform.position.y + 0.005f - after.min.y);
        after = WorldBounds(t);

        // Đổ ra ngoài tường thì thôi
        Bounds inner = room.GetWorldBounds();
        inner.Expand(new Vector3(-0.45f, 0f, -0.45f));
        if (!inner.Contains(new Vector3(after.min.x, inner.center.y, after.min.z)) ||
            !inner.Contains(new Vector3(after.max.x, inner.center.y, after.max.z)))
        {
            t.SetPositionAndRotation(pos, rot);
        }
    }

    private void TipOver(Transform t)
    {
        Bounds before = WorldBounds(t);
        Vector3 axis = Quaternion.Euler(0f, rng.Next(4) * 90f + Range(-20f, 20f), 0f) * Vector3.right;
        t.RotateAround(before.center, axis, 90f);
        Bounds after = WorldBounds(t);
        t.position += Vector3.up * (before.min.y - after.min.y);
    }

    private Bounds DustSheet(Transform parent, Transform furniture)
    {
        Bounds b = WorldBounds(furniture);
        b.Expand(new Vector3(0.08f, 0f, 0.08f));
        float floorY = b.min.y;
        var root = new GameObject("DustSheet").transform;
        root.SetParent(parent, true);

        // Khối vải trùm + phần vải dồn dưới sàn + vài nếp gấp
        float top = b.max.y + 0.03f;
        Box(root, new Vector3(b.center.x, (floorY + 0.03f + top) * 0.5f, b.center.z),
            new Vector3(b.size.x, top - floorY - 0.03f, b.size.z), Quaternion.identity, Sheet);
        Box(root, new Vector3(b.center.x, floorY + 0.012f, b.center.z),
            new Vector3(b.size.x + 0.3f, 0.024f, b.size.z + 0.3f), Quaternion.Euler(0f, Range(-6f, 6f), 0f), Sheet * 0.95f);
        int folds = 2 + rng.Next(3);
        for (int i = 0; i < folds; i++)
        {
            var p = new Vector3(b.center.x + Range(-0.35f, 0.35f) * b.size.x, top + 0.015f, b.center.z + Range(-0.35f, 0.35f) * b.size.z);
            Box(root, p, new Vector3(Range(0.2f, 0.6f), 0.04f, Range(0.06f, 0.15f)), Quaternion.Euler(0f, Range(0f, 180f), 0f), Sheet * 0.92f);
        }
        b.max = new Vector3(b.max.x, top, b.max.z);
        return b;
    }

    private void TvStatic(Transform parent, Transform tv)
    {
        Bounds b = WorldBounds(tv);
        Vector3 front = tv.forward;
        float depth = Mathf.Abs(Vector3.Dot(b.extents, new Vector3(Mathf.Abs(front.x), 0f, Mathf.Abs(front.z))));
        Vector3 pos = new Vector3(b.center.x, b.center.y + b.size.y * 0.05f, b.center.z) + front * (depth + 0.012f);
        float w = Mathf.Max(b.size.x, b.size.z) * 0.62f;

        var go = new GameObject("TvStatic");
        go.transform.SetParent(parent, true);
        go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(-front, Vector3.up));
        Transform screen = Box(go.transform, pos, new Vector3(w, b.size.y * 0.55f, 0.004f), go.transform.rotation, new Color(0.7f, 0.75f, 0.8f), emissive: true);

        var light = new GameObject("Glow").AddComponent<Light>();
        light.transform.SetParent(go.transform, false);
        light.transform.localPosition = new Vector3(0f, 0f, -0.5f);
        light.type = LightType.Point;
        light.color = new Color(0.65f, 0.75f, 1f);
        light.range = 5f;
        light.intensity = 0.8f;
        light.shadows = LightShadows.None;
        var tvs = go.AddComponent<TvStaticFlicker>();
        tvs.Setup(light, screen.GetComponent<Renderer>());
    }

    // ================================================================ Generated: decal

    private void OnGenerated(LevelGenerator gen)
    {
        if (!Allowed) return;
        if (rng == null) OnPopulateFallback(gen);
        Physics.SyncTransforms();
        if (mpb == null) mpb = new MaterialPropertyBlock();

        foreach (RoomModule room in gen.Rooms)
        {
            if (room == null) continue;
            float k = RoomIntensity(gen, room);
            Transform decay = DecayRoot(room);
            int cells = room.SizeInCells.x * room.SizeInCells.y;
            bool corridor = room.Category == RoomModule.RoomCategory.Corridor;

            int wallCount = Count(wallDecalsPerCell * cells * k * (corridor ? 0.7f : 1f));
            var holes = new List<(Vector3 pos, Vector3 normal)>();
            for (int i = 0; i < wallCount; i++)
            {
                if (!TryWallPoint(room, out RaycastHit hit, 1.15f, 2.65f)) continue;
                int kind = rng.Next(100);
                if (kind < 24) WaterStain(decay, hit);
                else if (kind < 40) MoldPatch(decay, hit);
                else if (kind < 60) PeelingPaper(decay, hit);
                else if (kind < 76) { WallHole(decay, hit); holes.Add((hit.point, hit.normal)); }
                else if (kind < 90) Scratches(decay, hit);
                else WaterStain(decay, hit);
            }

            if (!corridor || Roll(0.4f))
            {
                if (Roll(handprintChance * k) && TryWallPoint(room, out RaycastHit hh, 1.2f, 1.7f)) Handprints(decay, hh);
            }
            if (!silhouetteUsed && room != gen.StartRoom && room.Category != RoomModule.RoomCategory.Corridor &&
                Roll(silhouetteChance * k * 0.35f) && TryWallPoint(room, out RaycastHit sh, 1.5f, 1.5f))
            {
                Silhouette(decay, sh);
                silhouetteUsed = true;
            }

            // Sàn: vữa vỡ dưới lỗ tường + đồ vụn rải rác
            foreach (var h in holes) RubblePile(decay, room, h.pos + h.normal * 0.35f);
            int clutter = Count(floorClutterPerCell * cells * k);
            for (int i = 0; i < clutter; i++)
            {
                if (!TryFloorPoint(room, 0.35f, out Vector3 p)) continue;
                int kind = rng.Next(100);
                if (kind < 35) Papers(decay, room, p);
                else if (kind < 55) BrokenPlanks(decay, room, p);
                else if (kind < 80) FloorStain(decay, p);
                else RubblePile(decay, room, p);
            }
            if (Roll(footprintChance * k)) Footprints(decay, room);
            Vandalize(decay, room, k, corridor, cells); // chữ phun sơn, hình vẽ bậy, lỗ đấm, rác, cháy sém

            // Trần
            CeilingStains(decay, room, Count(cells * 0.8f * k));
            Cobwebs(decay, room, k);
            if (!corridor && Roll(0.25f * k)) HangingWire(decay, room);
        }
    }

    /// <summary>Generated tới mà Populate chưa chạy (vd. bật component sau): khởi tạo rng.</summary>
    private void OnPopulateFallback(LevelGenerator gen)
    {
        intensity = Mathf.Clamp01(baseIntensity + intensityAtMaxDifficulty * gen.Difficulty);
        rng = new Random(gen.Seed ^ 0xDECA1);
    }

    // ---------------------------------------------------------------- Tường

    /// <summary>Chọn điểm ngẫu nhiên trên mặt trong của tường (bắn tia từ trong phòng, phải trúng vật liệu Room_Wall).</summary>
    private bool TryWallPoint(RoomModule room, out RaycastHit hit, float yMin, float yMax)
    {
        Vector3 size = room.Size;
        for (int attempt = 0; attempt < 6; attempt++)
        {
            int edge = rng.Next(4);
            bool ns = edge < 2;
            float half = (ns ? size.x : size.z) * 0.5f - 0.6f;
            float along = Range(-half, half);
            float outHalf = (ns ? size.z : size.x) * 0.5f;
            Vector3 dir = edge switch { 0 => Vector3.forward, 1 => Vector3.back, 2 => Vector3.right, _ => Vector3.left };
            Vector3 alongAxis = ns ? Vector3.right : Vector3.forward;
            Vector3 local = alongAxis * along + dir * (outHalf - 0.9f) + Vector3.up * Range(yMin, yMax);

            Vector3 origin = room.transform.TransformPoint(local);
            Vector3 wdir = room.transform.TransformDirection(dir);
            if (!Physics.Raycast(origin, wdir, out hit, 1.2f, 1, QueryTriggerInteraction.Ignore)) continue;
            if (hit.distance < 0.4f || !hit.collider.transform.IsChildOf(room.transform)) continue;
            Renderer r = hit.collider.GetComponent<Renderer>();
            if (r == null || r.sharedMaterial == null || r.sharedMaterial.name != RoomPainter.WallMaterialName) continue;
            return true;
        }
        hit = default;
        return false;
    }

    /// <summary>Hệ trục trên mặt tường: right, up nằm trên tường, out = pháp tuyến.</summary>
    private static Quaternion WallRot(RaycastHit h) => Quaternion.LookRotation(-h.normal, Vector3.up);

    private void WaterStain(Transform p, RaycastHit h)
    {
        Quaternion r = WallRot(h);
        Vector3 right = r * Vector3.right, o = h.normal * 0.004f;
        Vector3 top = h.point + Vector3.up * Range(0.2f, 0.5f);
        float w = Range(0.35f, 0.8f);
        Box(p, top + o, new Vector3(w, Range(0.25f, 0.45f), 0.004f), r * Quaternion.Euler(0, 0, Range(-8f, 8f)), Stain);
        Box(p, top + o * 1.2f + right * Range(-0.15f, 0.15f) + Vector3.down * 0.1f, new Vector3(w * 0.6f, 0.2f, 0.004f), r, Stain * 0.85f);
        int drips = 2 + rng.Next(4);
        for (int i = 0; i < drips; i++)
        {
            float len = Range(0.3f, 1.1f);
            Vector3 x = top + right * Range(-w * 0.45f, w * 0.45f) + Vector3.down * (len * 0.5f + 0.1f);
            Box(p, x + o, new Vector3(Range(0.025f, 0.06f), len, 0.004f), r, Stain * Range(0.8f, 1f));
        }
    }

    private void MoldPatch(Transform p, RaycastHit h)
    {
        Quaternion r = WallRot(h);
        Vector3 right = r * Vector3.right;
        int n = 5 + rng.Next(6);
        for (int i = 0; i < n; i++)
        {
            Vector3 x = h.point + right * Range(-0.35f, 0.35f) + Vector3.up * Range(-0.25f, 0.25f) + h.normal * (0.004f + i * 0.0004f);
            float s = Range(0.06f, 0.22f);
            Box(p, x, new Vector3(s, s * Range(0.6f, 1.2f), 0.004f), r * Quaternion.Euler(0, 0, Range(0f, 90f)), Mold * Range(0.7f, 1.3f));
        }
    }

    private void PeelingPaper(Transform p, RaycastHit h)
    {
        Quaternion r = WallRot(h);
        Vector3 right = r * Vector3.right;
        Renderer wall = h.collider.GetComponent<Renderer>();
        int strips = 1 + rng.Next(3);
        float x0 = Range(-0.3f, 0.1f);
        for (int i = 0; i < strips; i++)
        {
            float w = Range(0.16f, 0.32f), len = Range(0.4f, 0.9f);
            Vector3 topPt = h.point + right * (x0 + i * (w + 0.02f)) + Vector3.up * 0.4f;
            // Mảng tường lộ ra phía sau
            Box(p, topPt + Vector3.down * len * 0.5f + h.normal * 0.004f, new Vector3(w, len, 0.004f), r, PlasterBack);
            // Dải giấy (cùng màu tường) cong ra ngoài từ mép trên
            var pivot = new GameObject("Peel").transform;
            pivot.SetParent(p, true);
            pivot.SetPositionAndRotation(topPt + h.normal * 0.008f, r * Quaternion.Euler(Range(6f, 20f), 0f, Range(-6f, 6f))); // mép dưới cong RA khỏi tường
            Transform strip = Box(pivot, Vector3.zero, new Vector3(w, len * Range(0.5f, 0.85f), 0.005f), pivot.rotation, Color.white,
                material: wall != null ? wall.sharedMaterial : null);
            strip.localPosition = new Vector3(0f, -strip.localScale.y * 0.5f, 0f);
            if (wall != null)
            {
                wall.GetPropertyBlock(mpb);
                strip.GetComponent<Renderer>().SetPropertyBlock(mpb);
            }
        }
    }

    private void WallHole(Transform p, RaycastHit h)
    {
        Quaternion r = WallRot(h);
        Vector3 right = r * Vector3.right, o = h.normal;
        float w = Range(0.3f, 0.6f), hh = Range(0.25f, 0.5f);
        Box(p, h.point + o * 0.004f, new Vector3(w, hh, 0.004f), r * Quaternion.Euler(0, 0, Range(-15f, 15f)), Hole);
        Box(p, h.point + o * 0.0045f + right * w * 0.2f, new Vector3(w * 0.7f, hh * 0.8f, 0.004f), r * Quaternion.Euler(0, 0, Range(20f, 50f)), Hole);
        // Nan gỗ (lath) lộ ra
        for (float y = -hh * 0.35f; y <= hh * 0.35f; y += 0.09f)
            Box(p, h.point + o * 0.008f + Vector3.up * y, new Vector3(w * Range(0.7f, 1.05f), 0.035f, 0.006f), r * Quaternion.Euler(0, 0, Range(-3f, 3f)), Lath);
        // Mép vữa nham nhở
        for (int i = 0; i < 6; i++)
        {
            float a = i / 6f * Mathf.PI * 2f + Range(-0.3f, 0.3f);
            Vector3 e = right * Mathf.Cos(a) * w * 0.55f + Vector3.up * Mathf.Sin(a) * hh * 0.55f;
            Box(p, h.point + e + o * 0.01f, new Vector3(Range(0.05f, 0.12f), Range(0.04f, 0.09f), 0.012f), r * Quaternion.Euler(0, 0, Range(0f, 90f)), PlasterBack);
        }
    }

    private void Scratches(Transform p, RaycastHit h)
    {
        Quaternion r = WallRot(h) * Quaternion.Euler(0, 0, Range(-35f, 35f));
        Vector3 right = r * Vector3.right;
        int n = 3 + rng.Next(2);
        float len = Range(0.4f, 0.8f);
        for (int i = 0; i < n; i++)
        {
            Vector3 x = h.point + right * (i - n * 0.5f) * 0.05f + h.normal * 0.004f;
            Box(p, x, new Vector3(0.012f, len * Range(0.75f, 1f), 0.004f), r, Soot);
        }
    }

    private void Handprints(Transform p, RaycastHit h)
    {
        Quaternion r = WallRot(h);
        Vector3 right = r * Vector3.right;
        int n = 2 + rng.Next(3);
        for (int i = 0; i < n; i++)
        {
            // Mỗi dấu tay trượt xuống + kéo lê một vệt
            Vector3 c = h.point + right * (i * 0.22f) + Vector3.down * (i * 0.12f) + h.normal * 0.004f;
            Quaternion hr = r * Quaternion.Euler(0, 0, Range(-15f, 15f));
            Box(p, c, new Vector3(0.09f, 0.1f, 0.004f), hr, Blood);
            for (int f = 0; f < 4; f++)
                Box(p, c + hr * new Vector3(-0.033f + f * 0.022f, 0.085f + (f == 1 || f == 2 ? 0.012f : 0f), 0f),
                    new Vector3(0.016f, 0.07f, 0.004f), hr, Blood);
            Box(p, c + hr * new Vector3(0.06f, 0.02f, 0f), new Vector3(0.016f, 0.05f, 0.004f), hr * Quaternion.Euler(0, 0, -40f), Blood);
            Box(p, c + Vector3.down * 0.25f, new Vector3(0.06f, 0.38f, 0.004f), r, Blood * 0.8f);
        }
    }

    private void Silhouette(Transform p, RaycastHit h)
    {
        // Bóng người cháy sém in trên tường, cao ~1.7m, chân chạm sàn
        Quaternion r = WallRot(h);
        Vector3 baseP = new Vector3(h.point.x, h.point.y - 1.5f, h.point.z) + h.normal * 0.004f;
        Box(p, baseP + Vector3.up * 1.58f, new Vector3(0.22f, 0.26f, 0.004f), r, Soot);                   // đầu
        Box(p, baseP + Vector3.up * 1.1f, new Vector3(0.42f, 0.66f, 0.004f), r, Soot);                    // thân
        Box(p, baseP + Vector3.up * 0.42f + r * Vector3.right * 0.1f, new Vector3(0.14f, 0.8f, 0.004f), r, Soot);
        Box(p, baseP + Vector3.up * 0.42f - r * Vector3.right * 0.1f, new Vector3(0.14f, 0.8f, 0.004f), r, Soot);
        Box(p, baseP + Vector3.up * 1.15f + r * Vector3.right * 0.3f, new Vector3(0.11f, 0.62f, 0.004f), r * Quaternion.Euler(0, 0, 12f), Soot);
        Box(p, baseP + Vector3.up * 1.45f - r * Vector3.right * 0.36f, new Vector3(0.11f, 0.62f, 0.004f), r * Quaternion.Euler(0, 0, -150f), Soot); // tay giơ lên
        Box(p, baseP + Vector3.up * 0.9f, new Vector3(0.75f, 1.9f, 0.003f), r, Soot * 2.2f + new Color(0.05f, 0.04f, 0.03f)); // quầng khói mờ
    }

    // ---------------------------------------------------------------- Sàn

    private bool TryFloorPoint(RoomModule room, float radius, out Vector3 point)
    {
        Vector3 size = room.Size;
        for (int attempt = 0; attempt < 8; attempt++)
        {
            var local = new Vector3(Range(-0.5f, 0.5f) * (size.x - 1f), 0f, Range(-0.5f, 0.5f) * (size.z - 1f));
            point = room.transform.TransformPoint(local);
            if (Physics.CheckBox(point + Vector3.up * 0.2f, new Vector3(radius, 0.15f, radius), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                continue;
            return true;
        }
        point = default;
        return false;
    }

    private void RubblePile(Transform p, RoomModule room, Vector3 c)
    {
        float y = room.transform.position.y;
        Box(p, new Vector3(c.x, y + 0.003f, c.z), new Vector3(Range(0.5f, 0.9f), 0.006f, Range(0.4f, 0.8f)), Quaternion.Euler(0, Range(0f, 180f), 0), Dust);
        int n = 5 + rng.Next(8);
        for (int i = 0; i < n; i++)
        {
            float s = Range(0.03f, 0.14f);
            Vector3 x = c + new Vector3(Range(-0.35f, 0.35f), 0f, Range(-0.3f, 0.3f));
            x.y = y + s * 0.35f;
            Box(p, x, new Vector3(s, s * Range(0.4f, 0.8f), s * Range(0.6f, 1.2f)),
                Quaternion.Euler(Range(-20f, 20f), Range(0f, 360f), Range(-20f, 20f)), Rubble * Range(0.75f, 1.05f));
        }
    }

    private void Papers(Transform p, RoomModule room, Vector3 c)
    {
        int n = 3 + rng.Next(6);
        for (int i = 0; i < n; i++)
        {
            Vector3 x = c + new Vector3(Range(-0.7f, 0.7f), 0f, Range(-0.7f, 0.7f));
            x.y = room.transform.position.y + 0.003f + i * 0.0015f;
            Box(p, x, new Vector3(0.21f, 0.002f, 0.29f), Quaternion.Euler(Range(-3f, 3f), Range(0f, 360f), 0f), Paper * Range(0.75f, 1f));
        }
    }

    private void BrokenPlanks(Transform p, RoomModule room, Vector3 c)
    {
        int n = 1 + rng.Next(3);
        for (int i = 0; i < n; i++)
        {
            float len = Range(0.5f, 1.1f);
            Vector3 x = c + new Vector3(Range(-0.4f, 0.4f), 0f, Range(-0.4f, 0.4f));
            x.y = room.transform.position.y + 0.015f + i * 0.026f;
            Box(p, x, new Vector3(0.1f, 0.025f, len), Quaternion.Euler(Range(-4f, 4f), Range(0f, 360f), 0f), Plank * Range(0.8f, 1.1f));
        }
    }

    private void FloorStain(Transform p, Vector3 c)
    {
        // Vết KHÔ, xỉn, không bóng (khác vết lau được: tươi, bóng ướt, lấp lánh) -> không bao giờ dùng đỏ máu
        Color col = new Color(0.25f, 0.22f, 0.18f) * Range(0.65f, 1f);
        int n = 2 + rng.Next(3);
        for (int i = 0; i < n; i++)
        {
            Vector3 x = c + new Vector3(Range(-0.25f, 0.25f), 0.002f + i * 0.0008f, Range(-0.25f, 0.25f));
            Box(p, x, new Vector3(Range(0.2f, 0.6f), 0.002f, Range(0.15f, 0.45f)), Quaternion.Euler(0, Range(0f, 180f), 0), col * Range(0.8f, 1.1f));
        }
    }

    private void Footprints(Transform p, RoomModule room)
    {
        // Dấu chân bùn đi từ một cửa vào phòng rồi dừng sát tường... như thể đi xuyên qua
        Doorway door = null;
        foreach (Doorway d in room.Doorways)
        {
            if (d != null && d.IsConnected) { door = d; break; }
        }
        if (door == null || !TryWallPoint(room, out RaycastHit wallHit, 0.2f, 0.3f)) return;

        float y = room.transform.position.y + 0.003f;
        Vector3 start = door.transform.position - door.Outward * 0.6f;
        Vector3 end = wallHit.point + wallHit.normal * 0.25f;
        start.y = end.y = y;
        Vector3 dir = end - start;
        float dist = dir.magnitude;
        if (dist < 1.5f) return;
        dir /= dist;
        Vector3 side = Vector3.Cross(Vector3.up, dir);
        Quaternion r = Quaternion.LookRotation(dir);
        int i = 0;
        for (float s = 0f; s < dist; s += 0.38f, i++)
        {
            Vector3 x = start + dir * s + side * ((i % 2 == 0) ? 0.1f : -0.1f);
            Box(p, x, new Vector3(0.09f, 0.002f, 0.24f), r * Quaternion.Euler(0, (i % 2 == 0) ? 6f : -6f, 0), Mud);
        }
    }

    // ---------------------------------------------------------------- Trần

    private void CeilingStains(Transform p, RoomModule room, int count)
    {
        Vector3 size = room.Size;
        float y = room.transform.position.y + room.Size.y - 0.004f;
        for (int i = 0; i < count; i++)
        {
            var local = new Vector3(Range(-0.4f, 0.4f) * size.x, 0f, Range(-0.4f, 0.4f) * size.z);
            Vector3 c = room.transform.TransformPoint(local);
            bool nearLight = false;
            foreach (Light l in room.Lights)
            {
                if (l == null) continue;
                Vector3 d = l.transform.position - c;
                d.y = 0f;
                if (d.magnitude < 0.8f) nearLight = true;
            }
            if (nearLight) continue;
            c.y = y;
            int n = 2 + rng.Next(3);
            for (int j = 0; j < n; j++)
                Box(p, c + new Vector3(Range(-0.3f, 0.3f), -j * 0.0006f, Range(-0.3f, 0.3f)),
                    new Vector3(Range(0.3f, 0.9f), 0.003f, Range(0.3f, 0.8f)), Quaternion.Euler(0, Range(0f, 180f), 0), Stain * Range(0.8f, 1.1f));
        }
    }

    private void Cobwebs(Transform p, RoomModule room, float k)
    {
        Vector3 size = room.Size;
        float inset = RoomGrid.WallThickness + 0.09f;
        float hx = size.x * 0.5f - inset, hz = size.z * 0.5f - inset;
        float top = size.y - 0.18f;
        for (int cx = -1; cx <= 1; cx += 2)
        for (int cz = -1; cz <= 1; cz += 2)
        {
            if (!Roll(0.55f * k)) continue;
            Vector3 corner = new Vector3(cx * hx, top, cz * hz);
            float a = Range(0.4f, 0.9f), b = Range(0.4f, 0.9f), d = Range(0.4f, 0.8f);
            Vector3 pa = corner - new Vector3(cx * a, 0f, 0f);
            Vector3 pb = corner - new Vector3(0f, 0f, cz * b);
            Vector3 pc = corner + Vector3.down * d;
            Web(p, room.transform.TransformPoint(pa), room.transform.TransformPoint(pb), room.transform.TransformPoint(pc));
            if (Roll(0.5f))
                Web(p, room.transform.TransformPoint(Vector3.Lerp(corner, pa, 0.6f)), room.transform.TransformPoint(Vector3.Lerp(corner, pb, 0.6f)),
                    room.transform.TransformPoint(corner + Vector3.down * d * 0.6f));
        }
    }

    private void HangingWire(Transform p, RoomModule room)
    {
        Vector3 size = room.Size;
        Vector3 c = room.transform.TransformPoint(new Vector3(Range(-0.3f, 0.3f) * size.x, size.y, Range(-0.3f, 0.3f) * size.z));
        float len = Range(0.5f, 1.1f);
        Box(p, c + Vector3.down * 0.004f, new Vector3(0.25f, 0.003f, 0.2f), Quaternion.identity, Hole);
        Quaternion r = Quaternion.Euler(Range(-12f, 12f), Range(0f, 360f), Range(-12f, 12f));
        Box(p, c + r * Vector3.down * (len * 0.5f), new Vector3(0.012f, len, 0.012f), r, Wire);
        Box(p, c + r * Vector3.down * len, new Vector3(0.05f, 0.07f, 0.05f), r, new Color(0.25f, 0.24f, 0.2f)); // đui đèn vỡ
    }

    // ================================================================ Dựng hình

    private Transform DecayRoot(RoomModule room)
    {
        Transform t = room.transform.Find("Decay");
        if (t != null) return t;
        t = new GameObject("Decay").transform;
        t.SetParent(room.transform, false);
        return t;
    }

    private Transform Box(Transform parent, Vector3 worldPos, Vector3 size, Quaternion worldRot, Color color,
        bool emissive = false, Material material = null)
    {
        var go = new GameObject("D");
        go.transform.SetParent(parent, false);
        go.transform.SetPositionAndRotation(worldPos, worldRot);
        go.transform.localScale = size;
        go.AddComponent<MeshFilter>().sharedMesh = GetBox();
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = material != null ? material : GetMat(color, emissive);
        mr.shadowCastingMode = size.x < 0.02f || size.y < 0.02f || size.z < 0.02f
            ? UnityEngine.Rendering.ShadowCastingMode.Off : UnityEngine.Rendering.ShadowCastingMode.On;
        return go.transform;
    }

    private void Web(Transform parent, Vector3 a, Vector3 b, Vector3 c)
    {
        var go = new GameObject("Cobweb");
        go.transform.SetParent(parent, true);
        var mf = go.AddComponent<MeshFilter>();
        var mesh = new Mesh { name = "CobwebTri" };
        // Hai mặt với đỉnh RIÊNG (dùng chung đỉnh thì pháp tuyến triệt tiêu = 0 -> NaN -> chói trắng khi bloom)
        Vector3 la = go.transform.InverseTransformPoint(a), lb = go.transform.InverseTransformPoint(b), lc = go.transform.InverseTransformPoint(c);
        Vector3 nrm = Vector3.Cross(lb - la, lc - la).normalized;
        mesh.SetVertices(new List<Vector3> { la, lb, lc, la, lb, lc });
        mesh.SetNormals(new List<Vector3> { nrm, nrm, nrm, -nrm, -nrm, -nrm });
        mesh.SetTriangles(new[] { 0, 1, 2, 3, 5, 4 }, 0);
        mesh.RecalculateBounds();
        mf.sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = GetMat(WebColor, false, true);
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    private Mesh GetBox()
    {
        if (boxMesh != null) return boxMesh;
        GameObject tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        boxMesh = tmp.GetComponent<MeshFilter>().sharedMesh;
        DestroyImmediate(tmp);
        return boxMesh;
    }

    private Material GetMat(Color c, bool emissive, bool transparent = false)
    {
        // Gom màu gần nhau để ít material (SRP Batcher)
        var key = new Color(Mathf.Round(c.r * 40f) / 40f, Mathf.Round(c.g * 40f) / 40f, Mathf.Round(c.b * 40f) / 40f,
            transparent ? Mathf.Round(c.a * 20f) / 20f : (emissive ? 2f : 1f));
        if (mats.TryGetValue(key, out Material m) && m != null) return m;

        Material template = transparent ? transparentTemplate : opaqueTemplate;
        m = template != null ? new Material(template) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.name = transparent ? "Decay_Web" : "Decay";
        Color baseCol = new Color(key.r, key.g, key.b, transparent ? c.a : 1f);
        m.SetColor("_BaseColor", baseCol);
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.15f);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
        if (emissive)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", new Color(0.8f, 0.85f, 1f) * 1.2f);
        }
        else if (!transparent)
        {
            m.DisableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", Color.black);
        }
        mats[key] = m;
        return m;
    }

    private bool Roll(float chance) => rng.NextDouble() < chance;
    private float Range(float a, float b) => a + (float)rng.NextDouble() * (b - a);

    private int Count(float expected)
    {
        int n = Mathf.FloorToInt(expected);
        if (rng.NextDouble() < expected - n) n++;
        return n;
    }

    private static Bounds WorldBounds(Transform t)
    {
        Renderer[] rs = t.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(t.position, Vector3.zero);
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        return b;
    }
}

/// <summary>TV cũ bật màn hình nhiễu: ánh sáng xanh trắng chập chờn ngẫu nhiên.</summary>
public class TvStaticFlicker : MonoBehaviour
{
    [SerializeField] private Light glow;
    [SerializeField] private Renderer screen;
    private MaterialPropertyBlock mpb;
    private float timer;
    private float baseIntensity;

    public void Setup(Light l, Renderer r)
    {
        glow = l;
        screen = r;
        baseIntensity = l.intensity;
    }

    private void Update()
    {
        if (glow == null) return;
        timer -= Time.deltaTime;
        if (timer > 0f) return;
        timer = UnityEngine.Random.Range(0.03f, 0.12f);

        bool blackout = UnityEngine.Random.value < 0.06f; // thỉnh thoảng tắt phụt
        float k = blackout ? 0f : UnityEngine.Random.Range(0.45f, 1.15f);
        glow.intensity = baseIntensity * k;
        if (screen != null)
        {
            if (mpb == null) mpb = new MaterialPropertyBlock();
            screen.GetPropertyBlock(mpb);
            mpb.SetColor("_EmissionColor", new Color(0.8f, 0.85f, 1f) * (1.4f * k));
            screen.SetPropertyBlock(mpb);
        }
    }
}
