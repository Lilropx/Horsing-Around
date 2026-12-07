using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Phần mở rộng PropGenerator:
///  - Đồ ném gây choáng (Resources/Throwables): gạch, lon thiếc, vịt cao su, ủng cũ.
///  - Lỗ tường nhiều hình (Resources/RepairVariants): cao, ngang, tròn, tam giác - mỗi hình 1 tấm vá riêng.
///    Màu sơn đánh dấu quanh lỗ TRÙNG màu băng keo trên tấm vá -> nhìn là biết tấm nào vào lỗ nào.
///  - Lỗ thủng lớn ở lối đi (WallBreach): đi xuyên qua được tới khi lắp tấm ván ép lớn + đóng 6 đinh.
/// </summary>
public static partial class PropGenerator
{
    private const string ThrowDir = "Assets/Resources/Throwables";
    private const string VariantDir = "Assets/Resources/RepairVariants";

    private static GameObject SaveTo(GameObject root, string dir, string fileName)
    {
        EnsureFolder(dir);
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{dir}/{fileName}.prefab");
        Object.DestroyImmediate(root);
        return prefab;
    }

    // =====================================================================
    // ĐỒ NÉM
    // =====================================================================

    private static void CreateThrowables()
    {
        Mesh cyl = GetOrCreateMesh("LP_Prism12", () => BuildPrism(12));
        Material brickMat = Mat("LP_Brick", new Color(0.6f, 0.24f, 0.15f), 0.1f);
        Material mortar = Mat("LP_Mortar", new Color(0.72f, 0.7f, 0.64f), 0.05f);
        Material tin = Mat("LP_Tin", new Color(0.72f, 0.74f, 0.77f), 0.65f, 0.9f);
        Material canLabel = Mat("LP_CanLabel", new Color(0.86f, 0.2f, 0.14f), 0.3f);
        Material canLabel2 = Mat("LP_CanLabel2", new Color(0.95f, 0.9f, 0.75f), 0.3f);
        Material duck = Mat("LP_DuckYellow", new Color(1f, 0.84f, 0.12f), 0.5f);
        Material beak = Mat("LP_DuckBeak", new Color(1f, 0.48f, 0.08f), 0.45f);
        Material leather = Mat("LP_Leather", new Color(0.32f, 0.21f, 0.12f), 0.35f);
        Material sole = Mat("LP_Sole", new Color(0.09f, 0.08f, 0.07f), 0.2f);
        Material lace = Mat("LP_Lace", new Color(0.85f, 0.8f, 0.68f), 0.1f);

        // Viên gạch: góc sứt, vữa dính
        {
            GameObject root = NewPickable("Brick", "throw_brick", "Brick (throw it!)", 2.2f, out Transform model);
            Part(model, "Brick", box, brickMat, Vector3.zero, new Vector3(0.21f, 0.065f, 0.1f));
            Part(model, "Mortar", box, mortar, new Vector3(0.03f, 0.034f, 0f), new Vector3(0.12f, 0.006f, 0.08f));
            Part(model, "Chip", box, mortar, new Vector3(-0.1f, 0.02f, 0.04f), new Vector3(0.03f, 0.03f, 0.03f), new Vector3(30f, 20f, 10f));
            Part(model, "Hole1", cyl, sole, new Vector3(-0.05f, 0.032f, 0f), new Vector3(0.03f, 0.004f, 0.03f));
            Part(model, "Hole2", cyl, sole, new Vector3(0.05f, 0.032f, 0f), new Vector3(0.03f, 0.004f, 0.03f));
            FinishThrowable(root, new Vector3(0.05f, -0.05f, 0.1f), new Vector3(10f, -20f, 5f), 2.8f);
        }
        // Lon thiếc: nhãn đỏ, nắp bật hở
        {
            GameObject root = NewPickable("TinCan", "throw_can", "Tin Can (throw it!)", 0.5f, out Transform model);
            Part(model, "Body", cyl, tin, Vector3.zero, new Vector3(0.075f, 0.11f, 0.075f));
            Part(model, "Label", cyl, canLabel, Vector3.zero, new Vector3(0.077f, 0.065f, 0.077f));
            Part(model, "LabelStripe", cyl, canLabel2, Vector3.zero, new Vector3(0.0775f, 0.018f, 0.0775f));
            Part(model, "Lid", cyl, tin, new Vector3(0.02f, 0.07f, 0f), new Vector3(0.07f, 0.004f, 0.07f), new Vector3(0f, 0f, 35f));
            FinishThrowable(root, new Vector3(0.05f, -0.04f, 0.05f), new Vector3(0f, 0f, 10f), 2.2f);
        }
        // Vịt cao su: thân + đầu + mỏ + mắt
        {
            GameObject root = NewPickable("RubberDuck", "throw_duck", "Rubber Duck (throw it!)", 0.3f, out Transform model);
            Part(model, "Body", cyl, duck, new Vector3(0f, 0f, 0f), new Vector3(0.13f, 0.08f, 0.1f));
            Part(model, "Tail", box, duck, new Vector3(-0.065f, 0.035f, 0f), new Vector3(0.04f, 0.04f, 0.05f), new Vector3(0f, 0f, 40f));
            Part(model, "Head", cyl, duck, new Vector3(0.04f, 0.075f, 0f), new Vector3(0.07f, 0.065f, 0.07f));
            Part(model, "Beak", box, beak, new Vector3(0.085f, 0.07f, 0f), new Vector3(0.04f, 0.014f, 0.035f));
            Part(model, "EyeL", box, sole, new Vector3(0.065f, 0.09f, 0.03f), new Vector3(0.008f, 0.012f, 0.004f));
            Part(model, "EyeR", box, sole, new Vector3(0.065f, 0.09f, -0.03f), new Vector3(0.008f, 0.012f, 0.004f));
            FinishThrowable(root, new Vector3(0.05f, -0.03f, 0.05f), new Vector3(0f, -60f, 0f), 1.8f);
        }
        // Ủng cũ: đế dày, cổ cao, dây buộc
        {
            GameObject root = NewPickable("OldBoot", "throw_boot", "Old Boot (throw it!)", 0.9f, out Transform model);
            Part(model, "Sole", box, sole, new Vector3(0.02f, -0.06f, 0f), new Vector3(0.26f, 0.025f, 0.09f));
            Part(model, "Foot", box, leather, new Vector3(0.03f, -0.025f, 0f), new Vector3(0.22f, 0.05f, 0.085f));
            Part(model, "Toe", cyl, leather, new Vector3(0.12f, -0.03f, 0f), new Vector3(0.08f, 0.045f, 0.085f));
            Part(model, "Shaft", box, leather, new Vector3(-0.06f, 0.06f, 0f), new Vector3(0.09f, 0.16f, 0.08f));
            for (int i = 0; i < 3; i++)
                Part(model, "Lace", box, lace, new Vector3(-0.012f, 0.01f + i * 0.035f, 0f), new Vector3(0.004f, 0.006f, 0.07f));
            FinishThrowable(root, new Vector3(0.05f, -0.06f, 0.1f), new Vector3(0f, -80f, 0f), 2.4f);
        }
    }

    private static void FinishThrowable(GameObject root, Vector3 holdOffset, Vector3 holdEuler, float stunTime)
    {
        FitCollider(root);
        HoldPose(root, holdOffset, holdEuler);
        var st = root.AddComponent<StunThrowable>();
        SetFloat(st, "stunDuration", stunTime);
        if (root.TryGetComponent(out Rigidbody rb)) rb.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        SaveTo(root, ThrowDir, root.name);
    }

    // =====================================================================
    // LỖ TƯỜNG NHIỀU HÌNH
    // =====================================================================

    private enum HoleShape { Rect, Circle, Triangle, Polygon }

    private struct SlotSpec
    {
        public string name, itemId, prompt;
        public HoleShape shape;
        public Vector2 size;   // rect: rộng x cao; circle: đường kính; triangle: cạnh
        public Color mark;     // màu sơn đánh dấu + băng keo tấm vá
        public List<Vector2> poly; // Polygon: viền chiều kim đồng hồ, tâm hộp bao ở gốc
    }

    private static void CreateSlotVariants(GameObject nailPrefab)
    {
        var specs = new[]
        {
            new SlotSpec { name = "Tall", itemId = "panel_tall", prompt = "Tall Drywall Panel", shape = HoleShape.Rect, size = new Vector2(0.55f, 1.25f), mark = new Color(0.2f, 0.5f, 1f) },
            new SlotSpec { name = "Wide", itemId = "panel_wide", prompt = "Wide Drywall Panel", shape = HoleShape.Rect, size = new Vector2(1.15f, 0.5f), mark = new Color(0.3f, 0.9f, 0.3f) },
            new SlotSpec { name = "Round", itemId = "panel_round", prompt = "Round Drywall Patch", shape = HoleShape.Circle, size = new Vector2(0.8f, 0.8f), mark = new Color(0.75f, 0.3f, 1f) },
            new SlotSpec { name = "Triangle", itemId = "panel_triangle", prompt = "Triangle Drywall Patch", shape = HoleShape.Triangle, size = new Vector2(0.95f, 0.95f), mark = new Color(1f, 0.85f, 0.1f) },
        };
        var all = new List<SlotSpec>(specs);
        all.AddRange(FreeformSpecs()); // hình tự do: sao, chữ thập, chữ L, tim, tia sét, con ma, đầu mèo...
        foreach (SlotSpec s in all)
        {
            CreateShapedPanel(s);
            CreateShapedSlot(s, nailPrefab);
        }
    }

    /// <summary>Đường viền lỗ (theo chiều kim đồng hồ) trong mặt phẳng XY, tâm ở gốc.</summary>
    private static List<Vector2> Outline(SlotSpec s, int circleSteps = 24)
    {
        var pts = new List<Vector2>();
        if (s.shape == HoleShape.Polygon) return new List<Vector2>(s.poly);
        switch (s.shape)
        {
            case HoleShape.Rect:
                float w = s.size.x * 0.5f, h = s.size.y * 0.5f;
                pts.Add(new Vector2(-w, h)); pts.Add(new Vector2(w, h)); pts.Add(new Vector2(w, -h)); pts.Add(new Vector2(-w, -h));
                break;
            case HoleShape.Circle:
                for (int i = 0; i < circleSteps; i++)
                {
                    float a = -i * Mathf.PI * 2f / circleSteps + Mathf.PI * 0.5f;
                    pts.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * s.size.x * 0.5f);
                }
                break;
            case HoleShape.Triangle:
                float r = s.size.x / Mathf.Sqrt(3f); // bán kính ngoại tiếp tam giác đều
                for (int i = 0; i < 3; i++)
                {
                    float a = Mathf.PI * 0.5f - i * Mathf.PI * 2f / 3f;
                    pts.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
                }
                break;
        }
        return pts;
    }

    /// <summary>Mặt phẳng đúng hình (để làm hốc tối / bóng xem trước / tấm vá), dày 'depth' theo trục Z.</summary>
    private static Transform ShapePlate(Transform parent, string name, SlotSpec s, Material mat, float inset, float depth, float z)
    {
        if (s.shape == HoleShape.Polygon)
            return Part(parent, name, PolyMesh(s.name + "_" + Mathf.RoundToInt(inset * 1000f), InsetPoly(s.poly, inset)), mat, new Vector3(0f, 0f, z), new Vector3(1f, 1f, depth));
        switch (s.shape)
        {
            case HoleShape.Circle:
            {
                Mesh cyl = GetOrCreateMesh("LP_Prism12", () => BuildPrism(12));
                float d = s.size.x - inset * 2f;
                return Part(parent, name, cyl, mat, new Vector3(0f, 0f, z), new Vector3(d, depth, d), new Vector3(90f, 0f, 0f));
            }
            case HoleShape.Triangle:
            {
                Mesh tri = GetOrCreateMesh("LP_Prism3", () => BuildPrism(3));
                // Lăng trụ 3 cạnh: đỉnh ở +X bán kính 0.5 -> xoay để đỉnh hướng lên, scale theo bán kính ngoại tiếp
                float r = (s.size.x - inset * 2f * Mathf.Sqrt(3f)) / Mathf.Sqrt(3f);
                return Part(parent, name, tri, mat, new Vector3(0f, 0f, z), new Vector3(r * 2f, depth, r * 2f), new Vector3(90f, 0f, 0f) + new Vector3(0f, 0f, 0f));
            }
            default:
                return Part(parent, name, box, mat, new Vector3(0f, 0f, z), new Vector3(s.size.x - inset * 2f, s.size.y - inset * 2f, depth));
        }
    }

    private static void FixTriangleRotation(Transform t)
    {
        // Lăng trụ xoay X 90: vòng đỉnh nằm trên mặt XY với đỉnh đầu ở +X -> quay quanh Z thêm 90 để đỉnh hướng lên
        t.localRotation = Quaternion.Euler(0f, 0f, 90f) * t.localRotation;
    }

    private static Transform Plate(Transform parent, string name, SlotSpec s, Material mat, float inset, float depth, float z)
    {
        Transform t = ShapePlate(parent, name, s, mat, inset, depth, z);
        if (s.shape == HoleShape.Triangle) FixTriangleRotation(t);
        return t;
    }

    /// <summary>Điểm đóng đinh: lùi vào trong từ các góc (tròn: 4 điểm chéo).</summary>
    private static List<Vector2> NailSpots(SlotSpec s)
    {
        if (s.shape == HoleShape.Polygon) return PolyNailSpots(s.poly);
        var res = new List<Vector2>();
        if (s.shape == HoleShape.Circle)
        {
            float r = s.size.x * 0.5f - 0.09f;
            for (int i = 0; i < 4; i++)
            {
                float a = Mathf.PI * 0.25f + i * Mathf.PI * 0.5f;
                res.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
            }
            return res;
        }
        foreach (Vector2 p in Outline(s)) res.Add(p * (s.shape == HoleShape.Triangle ? 0.62f : 1f) - p.normalized * (s.shape == HoleShape.Triangle ? 0f : 0.09f));
        return res;
    }

    private static void CreateShapedPanel(SlotSpec s)
    {
        GameObject root = NewPickable("Panel_" + s.name, s.itemId, s.prompt, 3.5f, out Transform model);
        Material tape = Mat("LP_Tape_" + s.name, s.mark, 0.3f, 0f, false, s.mark * 0.45f);
        Plate(model, "Board", s, drywall, 0f, 0.04f, 0f);
        // Băng keo màu chạy dọc viền 2 mặt (cùng màu sơn đánh dấu quanh lỗ tương ứng)
        List<Vector2> o = Outline(s, 16);
        for (int i = 0; i < o.Count; i++)
        {
            Vector2 a = o[i], b = o[(i + 1) % o.Count];
            Vector2 mid = (a + b) * 0.5f;
            Vector2 inward = (s.shape == HoleShape.Polygon ? -OutwardCW((b - a).normalized) : -mid.normalized) * 0.04f;
            float len = Vector2.Distance(a, b) * 0.92f;
            float ang = Mathf.Atan2(b.y - a.y, b.x - a.x) * Mathf.Rad2Deg;
            foreach (float z in new[] { -0.021f, 0.021f })
                Part(model, "Tape", box, tape, new Vector3(mid.x + inward.x, mid.y + inward.y, z), new Vector3(len, 0.045f, 0.002f), new Vector3(0f, 0f, ang));
        }
        FitCollider(root);
        // Cầm chéo bên phải, mặt tấm nghiêng để không che tầm nhìn
        HoldPose(root, new Vector3(0.45f, -0.6f, 0.75f), new Vector3(22f, -52f, 10f));
        SaveTo(root, VariantDir, "Panel_" + s.name);
    }

    private static void CreateShapedSlot(SlotSpec s, GameObject nailPrefab)
    {
        GameObject root = NewRoot("WallSlot_" + s.name, layerWallSlot);
        Vector2 ext = s.shape == HoleShape.Polygon ? PolySize(s.poly) : s.shape == HoleShape.Rect ? s.size : Vector2.one * s.size.x;
        var col = root.AddComponent<BoxCollider>();
        col.isTrigger = true;
        col.size = new Vector3(ext.x + 0.1f, ext.y + 0.1f, 0.15f);

        Material insulation = Mat("LP_Insulation", new Color(0.92f, 0.58f, 0.62f), 0.05f);
        Material markPaint = Mat("LP_MarkPaint_" + s.name, s.mark, 0.3f, 0f, false, s.mark * 0.5f);
        var rnd = new System.Random(s.name.GetHashCode());
        float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);

        var holeRoot = new GameObject("HoleVisual").transform;
        holeRoot.SetParent(root.transform, false);
        Plate(holeRoot, "Cavity", s, hole, 0.03f, 0.004f, -0.003f);
        // Thanh gỗ khung bên trong + bông cách nhiệt
        // Chi tiết bên trong nằm trọn trong hình (tròn / tam giác hẹp hơn hộp bao)
        float inner = s.shape == HoleShape.Rect ? Mathf.Min(ext.x, ext.y) * 0.5f
                    : s.shape == HoleShape.Circle ? s.size.x * 0.5f
                    : s.size.x / (2f * Mathf.Sqrt(3f)); // bán kính nội tiếp tam giác đều
        if (s.shape == HoleShape.Polygon) { }
        else if (s.shape == HoleShape.Triangle)
            Part(holeRoot, "Stud", box, wood, new Vector3(0.04f, inner * 0.45f, -0.01f), new Vector3(0.06f, inner * 2.6f, 0.012f));
        else
            Part(holeRoot, "Stud", box, wood, new Vector3(0.05f, 0f, -0.01f), new Vector3(0.07f, ext.y * 0.85f, 0.012f));
        for (int i = 0; i < 5; i++)
        {
            Vector2 at = s.shape == HoleShape.Polygon ? RandomInside(s.poly, rnd, 0.1f)
                : s.shape == HoleShape.Rect
                ? new Vector2(R(-0.3f, 0.3f) * ext.x, R(-0.3f, 0.3f) * ext.y)
                : (Vector2)(Quaternion.Euler(0f, 0f, R(0f, 360f)) * Vector3.right) * R(0f, inner * 0.6f);
            float sz = s.shape == HoleShape.Polygon ? 0.12f : Mathf.Min(0.16f, inner * 0.45f);
            Part(holeRoot, "Insulation", box, insulation, new Vector3(at.x, at.y, -0.008f),
                new Vector3(R(0.6f, 1f) * sz, R(0.5f, 0.9f) * sz, 0.008f), new Vector3(0f, 0f, R(0f, 90f)));
        }

        // Mép thạch cao vỡ + vạch sơn đánh dấu dọc theo đường viền
        List<Vector2> o = Outline(s);
        float perimeter = 0f;
        for (int i = 0; i < o.Count; i++) perimeter += Vector2.Distance(o[i], o[(i + 1) % o.Count]);
        int edgeBits = Mathf.Max(14, Mathf.RoundToInt(perimeter / 0.13f));
        for (int k = 0; k < edgeBits; k++)
        {
            Vector2 p = PointOnOutline(o, k / (float)edgeBits, out Vector2 tangent);
            Vector2 outward = new Vector2(tangent.y, -tangent.x);
            if (s.shape == HoleShape.Polygon) outward = OutwardCW(tangent);
            else if (Vector2.Dot(outward, p) < 0f) outward = -outward;
            Vector2 q = p + outward * R(-0.02f, 0.03f);
            float ang = Mathf.Atan2(tangent.y, tangent.x) * Mathf.Rad2Deg;
            Part(holeRoot, "JaggedEdge", box, drywall, new Vector3(q.x, q.y, -0.006f),
                new Vector3(R(0.07f, 0.14f), R(0.04f, 0.08f), 0.012f), new Vector3(0f, 0f, ang + R(-25f, 25f)));
            if (k % 2 == 0)
            {
                Vector2 m = p + outward * 0.13f;
                Part(holeRoot, "Mark", box, markPaint, new Vector3(m.x, m.y, -0.002f), new Vector3(0.1f, 0.022f, 0.002f), new Vector3(0f, 0f, ang));
            }
        }
        for (int i = 0; i < 5; i++)
        {
            float a = R(0f, 360f);
            Vector3 d = Quaternion.Euler(0f, 0f, a) * Vector3.right;
            float len = R(0.12f, 0.3f);
            float reach = Mathf.Max(ext.x, ext.y) * 0.5f + 0.08f;
            Part(holeRoot, "Crack", box, crackMat, d * (reach + len * 0.5f) + Vector3.forward * -0.002f, new Vector3(len, 0.012f, 0.002f), new Vector3(0f, 0f, a));
        }

        Transform ghostT = Plate(root.transform, "PreviewGhost", s, ghost, 0f, 0.04f, 0f);

        var nails = new List<NailPoint>();
        foreach (Vector2 c in NailSpots(s))
        {
            var n = (GameObject)PrefabUtility.InstantiatePrefab(nailPrefab, previewScene);
            n.transform.SetParent(root.transform, false);
            n.transform.localPosition = new Vector3(c.x, c.y, -0.02f);
            nails.Add(n.GetComponent<NailPoint>());
        }

        var slot = root.AddComponent<WallSlot>();
        var so = new SerializedObject(slot);
        so.FindProperty("previewGhost").objectReferenceValue = ghostT.gameObject;
        so.FindProperty("requiredPanelId").stringValue = s.itemId;
        SerializedProperty arr = so.FindProperty("nailPoints");
        arr.arraySize = nails.Count;
        for (int i = 0; i < nails.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = nails[i];
        so.ApplyModifiedPropertiesWithoutUndo();
        UnityEditor.Events.UnityEventTools.AddBoolPersistentListener(slot.onPanelPlaced, holeRoot.gameObject.SetActive, false);

        // Nhô ra trước nẹp tường như lỗ vuông gốc
        ShiftChildren(root.transform, -0.05f);
        col.center = new Vector3(0f, 0f, -0.05f);
        var snap = new GameObject("SnapPoint").transform;
        snap.SetParent(root.transform, false);
        snap.localPosition = new Vector3(0f, 0f, -0.05f);
        var snapSo = new SerializedObject(slot);
        snapSo.FindProperty("snapPoint").objectReferenceValue = snap;
        snapSo.ApplyModifiedPropertiesWithoutUndo();

        SaveTo(root, VariantDir, "WallSlot_" + s.name);
    }

    private static Vector2 PointOnOutline(List<Vector2> pts, float t, out Vector2 tangent)
    {
        float total = 0f;
        for (int i = 0; i < pts.Count; i++) total += Vector2.Distance(pts[i], pts[(i + 1) % pts.Count]);
        float want = t * total;
        for (int i = 0; i < pts.Count; i++)
        {
            Vector2 a = pts[i], b = pts[(i + 1) % pts.Count];
            float seg = Vector2.Distance(a, b);
            if (want <= seg || i == pts.Count - 1)
            {
                tangent = (b - a).normalized;
                return Vector2.Lerp(a, b, seg > 0f ? Mathf.Clamp01(want / seg) : 0f);
            }
            want -= seg;
        }
        tangent = Vector2.right;
        return pts[0];
    }

    // =====================================================================
    // LỖ THỦNG LỚN Ở LỐI ĐI (đi xuyên qua được)
    // =====================================================================

    private static void CreateWallBreach(GameObject nailPrefab)
    {
        float w = RoomGrid.DoorWidth + 0.1f, h = RoomGrid.DoorHeight + 0.05f;
        Material plywood = Mat("LP_Plywood", new Color(0.78f, 0.62f, 0.38f), 0.2f);
        Material plyEdge = Mat("LP_PlywoodEdge", new Color(0.55f, 0.4f, 0.22f), 0.15f);
        Material markPaint = Mat("LP_MarkPaint_Breach", new Color(1f, 0.25f, 0.15f), 0.3f, 0f, false, new Color(0.7f, 0.12f, 0.06f));

        // Tấm ván ép lớn: cầm vác ngang, cạnh mỏng quay về mắt (không che tầm nhìn)
        {
            GameObject root = NewPickable("PlywoodSheet", "plywood_large", "Large Plywood Sheet", 8f, out Transform model);
            Part(model, "Sheet", box, plywood, Vector3.zero, new Vector3(w - 0.04f, h - 0.04f, 0.035f));
            Part(model, "EdgeTop", box, plyEdge, new Vector3(0f, (h - 0.04f) * 0.5f, 0f), new Vector3(w - 0.04f, 0.01f, 0.036f));
            foreach (float z in new[] { -0.019f, 0.019f })
            {
                Part(model, "StripeH", box, markPaint, new Vector3(0f, 0f, z), new Vector3(w * 0.8f, 0.06f, 0.002f));
                Part(model, "StripeV", box, markPaint, new Vector3(0f, 0f, z), new Vector3(0.06f, h * 0.7f, 0.002f));
            }
            FitCollider(root);
            HoldPose(root, new Vector3(0.75f, -0.35f, 0.9f), new Vector3(0f, 85f, 0f));
            SaveTo(root, VariantDir, "PlywoodSheet");
        }

        // Lỗ thủng: gốc ở sàn giữa lối đi (mặt phẳng giữa tường), +Z hướng như doorway
        {
            GameObject root = NewRoot("WallBreach", layerWallSlot);
            var col = root.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.center = new Vector3(0f, h * 0.5f, 0f);
            col.size = new Vector3(w, h, 0.3f);

            var rnd = new System.Random(77);
            float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
            var holeRoot = new GameObject("HoleVisual").transform;
            holeRoot.SetParent(root.transform, false);
            // Mép tường vỡ nham nhở 2 mặt + thanh khung gãy chìa ra
            foreach (float face in new[] { -1f, 1f })
            {
                float z = face * (RoomGrid.WallThickness * 0.5f + 0.01f);
                for (int k = 0; k < 26; k++)
                {
                    float t = k / 26f;
                    // Đi dọc 3 cạnh: trái (lên), trên (ngang), phải (xuống)
                    Vector2 p;
                    float ang;
                    if (t < 0.35f) { p = new Vector2(-w * 0.5f, Mathf.Lerp(0.1f, h, t / 0.35f)); ang = 90f; }
                    else if (t < 0.65f) { p = new Vector2(Mathf.Lerp(-w * 0.5f, w * 0.5f, (t - 0.35f) / 0.3f), h); ang = 0f; }
                    else { p = new Vector2(w * 0.5f, Mathf.Lerp(h, 0.1f, (t - 0.65f) / 0.35f)); ang = 90f; }
                    Part(holeRoot, "JaggedEdge", box, plaster, new Vector3(p.x + R(-0.05f, 0.05f), p.y + R(-0.04f, 0.04f), z),
                        new Vector3(R(0.12f, 0.24f), R(0.06f, 0.12f), 0.03f), new Vector3(0f, 0f, ang + R(-35f, 35f)));
                    if (k % 3 == 0)
                        Part(holeRoot, "Mark", box, markPaint, new Vector3(p.x * 1.1f, Mathf.Min(p.y * 1.04f, h + 0.12f), z + face * 0.005f),
                            new Vector3(0.14f, 0.03f, 0.002f), new Vector3(0f, 0f, ang));
                }
            }
            Part(holeRoot, "BrokenStudL", box, wood, new Vector3(-w * 0.42f, h * 0.82f, 0f), new Vector3(0.07f, 0.45f, 0.07f), new Vector3(0f, 0f, 25f));
            Part(holeRoot, "BrokenStudR", box, wood, new Vector3(w * 0.4f, h * 0.2f, 0f), new Vector3(0.07f, 0.35f, 0.07f), new Vector3(0f, 0f, -18f));
            for (int i = 0; i < 6; i++) // gạch vữa vụn dưới sàn
                Part(holeRoot, "Rubble", box, plaster, new Vector3(R(-0.7f, 0.7f), 0.02f, R(-0.35f, 0.35f)),
                    new Vector3(R(0.06f, 0.14f), 0.04f, R(0.05f, 0.12f)), new Vector3(0f, R(0f, 90f), 0f));

            Transform ghostT = Part(root.transform, "PreviewGhost", box, ghost, new Vector3(0f, h * 0.5f, 0f), new Vector3(w - 0.04f, h - 0.04f, 0.035f));

            var nails = new List<NailPoint>();
            foreach (Vector2 c in new[]
                     {
                         new Vector2(-w * 0.4f, h * 0.12f), new Vector2(w * 0.4f, h * 0.12f), new Vector2(-w * 0.4f, h * 0.5f),
                         new Vector2(w * 0.4f, h * 0.5f), new Vector2(-w * 0.4f, h * 0.88f), new Vector2(w * 0.4f, h * 0.88f),
                     })
            {
                var n = (GameObject)PrefabUtility.InstantiatePrefab(nailPrefab, previewScene);
                n.transform.SetParent(root.transform, false);
                n.transform.localPosition = new Vector3(c.x, c.y, -0.02f);
                nails.Add(n.GetComponent<NailPoint>());
            }

            // Lắp ván xong thì chặn đường quái (NavMesh khoét lỗ)
            var obstacle = root.AddComponent<NavMeshObstacle>();
            obstacle.shape = NavMeshObstacleShape.Box;
            obstacle.center = new Vector3(0f, h * 0.5f, 0f);
            obstacle.size = new Vector3(w, h, 0.35f);
            obstacle.carving = true;
            obstacle.enabled = false;

            var slot = root.AddComponent<WallSlot>();
            var so = new SerializedObject(slot);
            so.FindProperty("previewGhost").objectReferenceValue = ghostT.gameObject;
            so.FindProperty("requiredPanelId").stringValue = "plywood_large";
            SerializedProperty arr = so.FindProperty("nailPoints");
            arr.arraySize = nails.Count;
            for (int i = 0; i < nails.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = nails[i];
            var snap = new GameObject("SnapPoint").transform;
            snap.SetParent(root.transform, false);
            snap.localPosition = new Vector3(0f, h * 0.5f, 0f);
            so.FindProperty("snapPoint").objectReferenceValue = snap;
            so.ApplyModifiedPropertiesWithoutUndo();
            UnityEditor.Events.UnityEventTools.AddBoolPersistentListener(slot.onPanelPlaced, holeRoot.gameObject.SetActive, false);
            UnityEditor.Events.UnityEventTools.AddBoolPersistentListener(slot.onPanelPlaced, (UnityEngine.Events.UnityAction<bool>)System.Delegate.CreateDelegate(
                typeof(UnityEngine.Events.UnityAction<bool>), obstacle, "set_enabled"), true);

            SaveTo(root, VariantDir, "WallBreach");
        }
    }
}
