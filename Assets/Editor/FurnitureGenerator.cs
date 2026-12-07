using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Dựng tạm các đồ nội thất mà LowPolyLivingRoomPack còn thiếu (giường, toilet, bồn tắm, bếp...),
/// ghép từ LP_Box / LP_Prism6 theo kích thước thật (mét). Lưu vào Assets/Prefabs/Furniture.
///
/// Quy ước (giống prefab của pack): gốc ở giữa đáy, MẶT TRƯỚC hướng +Z, lưng ở -Z (dựa tường).
/// Root có một BoxCollider bao toàn bộ (layer Default -> NavMesh tránh đồ).
/// Muốn thay bằng model thật: tạo prefab cùng tên trong Assets/Prefabs/Furniture theo quy ước trên
/// rồi dựng lại phòng (Tools > Horsing Around > Rooms > Build Sample Room Modules).
/// </summary>
public static class FurnitureGenerator
{
    public const string Folder = "Assets/Prefabs/Furniture";
    private const string MeshDir = "Assets/Art/Lowpoly/Meshes";
    private const string MatDir = "Assets/Art/Lowpoly/Materials";

    private static Mesh box, prism;
    private static Material wood, darkWood, porcelain, linen, blanket, pillow, steel, chrome, counterTop,
        cabinet, black, glass, fabric, metal, cushion;
    private static Scene scene;

    [MenuItem("Tools/Horsing Around/Rooms/Generate Missing Furniture")]
    private static void Menu()
    {
        int n = GenerateAll();
        EditorUtility.DisplayDialog("Furniture", $"Đã tạo {n} prefab nội thất trong {Folder}.", "OK");
    }

    /// <summary>Tạo (ghi đè, giữ GUID) toàn bộ đồ nội thất tự dựng. Trả về số prefab.</summary>
    public static int GenerateAll()
    {
        box = AssetDatabase.LoadAssetAtPath<Mesh>(MeshDir + "/LP_Box.asset");
        prism = AssetDatabase.LoadAssetAtPath<Mesh>(MeshDir + "/LP_Prism6.asset");
        if (box == null || prism == null)
        {
            Debug.LogError("[Furniture] Thiếu LP_Box / LP_Prism6 trong " + MeshDir);
            return 0;
        }

        wood = Mat("LP_Wood", new Color(0.55f, 0.36f, 0.2f), 0.2f, keep: true);
        darkWood = Mat("LP_DarkWood", new Color(0.28f, 0.18f, 0.11f), 0.15f, keep: true);
        metal = Mat("LP_Metal", new Color(0.42f, 0.44f, 0.47f), 0.55f, 0.8f, keep: true);
        black = Mat("LP_Black", new Color(0.06f, 0.06f, 0.07f), 0.3f, keep: true);
        glass = Mat("LP_Glass", new Color(0.6f, 0.75f, 0.8f), 0.9f, keep: true);
        fabric = Mat("LP_Fabric", new Color(0.36f, 0.22f, 0.2f), 0.05f, keep: true);
        porcelain = Mat("LP_Porcelain", new Color(0.93f, 0.93f, 0.9f), 0.75f);
        linen = Mat("LP_Linen", new Color(0.9f, 0.88f, 0.82f), 0.05f);
        blanket = Mat("LP_Blanket", new Color(0.42f, 0.5f, 0.62f), 0.05f);
        pillow = Mat("LP_Pillow", new Color(0.96f, 0.95f, 0.92f), 0.05f);
        steel = Mat("LP_Appliance", new Color(0.82f, 0.83f, 0.84f), 0.55f, 0.3f);
        chrome = Mat("LP_Chrome", new Color(0.78f, 0.8f, 0.82f), 0.9f, 1f);
        counterTop = Mat("LP_CounterTop", new Color(0.32f, 0.31f, 0.3f), 0.6f);
        cabinet = Mat("LP_Cabinet", new Color(0.86f, 0.82f, 0.7f), 0.25f);
        cushion = Mat("LP_Cushion", new Color(0.55f, 0.28f, 0.22f), 0.05f);

        EnsureFolder(Folder);
        int count = 0;
        scene = EditorSceneManager.NewPreviewScene();
        try
        {
            Save(BedDouble()); count++;
            Save(BedSingle()); count++;
            Save(Dresser()); count++;
            Save(Toilet()); count++;
            Save(Bathtub()); count++;
            Save(SinkPedestal()); count++;
            Save(TowelRack()); count++;
            Save(Counter("Kitchen_Counter", false)); count++;
            Save(Counter("Kitchen_Sink", true)); count++;
            Save(Stove()); count++;
            Save(Fridge()); count++;
            Save(UpperCabinet()); count++;
            Save(DiningTable()); count++;
            Save(DiningChair()); count++;
            Save(Desk()); count++;
            Save(MetalShelf()); count++;
            Save(WashingMachine()); count++;
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"[Furniture] Đã tạo {count} prefab trong {Folder}.");
        return count;
    }

    public static GameObject Load(string name) => AssetDatabase.LoadAssetAtPath<GameObject>($"{Folder}/{name}.prefab");

    // ================================================================ Phòng ngủ

    private static GameObject Bed(string name, float width)
    {
        GameObject root = Root(name);
        Transform t = root.transform;
        const float len = 2.05f;
        float hz = len * 0.5f;

        // Chân + khung
        foreach (float sx in new[] { -1f, 1f })
        foreach (float sz in new[] { -1f, 1f })
            P(t, darkWood, new Vector3(sx * (width * 0.5f - 0.06f), 0.06f, sz * (hz - 0.06f)), new Vector3(0.08f, 0.12f, 0.08f));
        P(t, wood, new Vector3(0f, 0.25f, 0f), new Vector3(width, 0.26f, len));
        // Đệm, chăn, gối
        P(t, linen, new Vector3(0f, 0.49f, 0.02f), new Vector3(width - 0.08f, 0.22f, len - 0.1f));
        P(t, blanket, new Vector3(0f, 0.6f, 0.3f), new Vector3(width - 0.02f, 0.04f, len * 0.62f));
        P(t, blanket, new Vector3(0f, 0.45f, hz - 0.06f), new Vector3(width - 0.02f, 0.32f, 0.03f)); // chăn rủ xuống chân giường
        int pillows = width > 1.2f ? 2 : 1;
        float pw = (width - 0.2f) / pillows;
        for (int i = 0; i < pillows; i++)
        {
            float x = -width * 0.5f + 0.1f + pw * (i + 0.5f);
            P(t, pillow, new Vector3(x, 0.66f, -hz + 0.32f), new Vector3(pw - 0.08f, 0.13f, 0.38f), new Vector3(-12f, 0f, 0f));
        }
        // Đầu giường (lưng dựa tường) + chân giường thấp
        P(t, darkWood, new Vector3(0f, 0.6f, -hz - 0.03f), new Vector3(width + 0.1f, 1.2f, 0.07f));
        P(t, darkWood, new Vector3(0f, 1.22f, -hz - 0.03f), new Vector3(width + 0.16f, 0.06f, 0.11f));
        P(t, darkWood, new Vector3(0f, 0.32f, hz + 0.02f), new Vector3(width + 0.06f, 0.5f, 0.05f));
        return Finish(root);
    }

    private static GameObject BedDouble() => Bed("Bed_Double", 1.6f);
    private static GameObject BedSingle() => Bed("Bed_Single", 1.0f);

    private static GameObject Dresser()
    {
        GameObject root = Root("Dresser");
        Transform t = root.transform;
        P(t, darkWood, new Vector3(0f, 0.05f, 0f), new Vector3(1.1f, 0.1f, 0.46f));
        P(t, wood, new Vector3(0f, 0.48f, 0f), new Vector3(1.2f, 0.76f, 0.5f));
        P(t, darkWood, new Vector3(0f, 0.88f, 0f), new Vector3(1.26f, 0.04f, 0.54f));
        for (int i = 0; i < 3; i++)
        {
            float y = 0.22f + i * 0.24f;
            P(t, wood, new Vector3(0f, y, 0.255f), new Vector3(1.1f, 0.2f, 0.02f));
            P(t, chrome, new Vector3(-0.25f, y, 0.275f), new Vector3(0.12f, 0.025f, 0.025f));
            P(t, chrome, new Vector3(0.25f, y, 0.275f), new Vector3(0.12f, 0.025f, 0.025f));
        }
        return Finish(root);
    }

    // ================================================================ Phòng tắm

    private static GameObject Toilet()
    {
        GameObject root = Root("Toilet");
        Transform t = root.transform;
        P(t, porcelain, new Vector3(0f, 0.15f, 0.02f), new Vector3(0.26f, 0.3f, 0.36f));          // chân
        P(t, porcelain, new Vector3(0f, 0.34f, 0.08f), new Vector3(0.4f, 0.12f, 0.5f));            // bồn
        P(t, porcelain, new Vector3(0f, 0.42f, 0.08f), new Vector3(0.42f, 0.04f, 0.52f));          // nắp
        P(t, porcelain, new Vector3(0f, 0.62f, -0.24f), new Vector3(0.44f, 0.4f, 0.2f));           // két nước
        P(t, porcelain, new Vector3(0f, 0.84f, -0.24f), new Vector3(0.46f, 0.04f, 0.22f));
        P(t, chrome, new Vector3(0.16f, 0.76f, -0.13f), new Vector3(0.06f, 0.02f, 0.03f));         // cần gạt
        return Finish(root);
    }

    private static GameObject Bathtub()
    {
        GameObject root = Root("Bathtub");
        Transform t = root.transform;
        const float w = 1.7f, d = 0.78f, h = 0.56f, wall = 0.09f;
        P(t, porcelain, new Vector3(0f, 0.08f, 0f), new Vector3(w, 0.16f, d));
        P(t, porcelain, new Vector3(0f, h * 0.5f, -d * 0.5f + wall * 0.5f), new Vector3(w, h, wall));
        P(t, porcelain, new Vector3(0f, h * 0.5f, d * 0.5f - wall * 0.5f), new Vector3(w, h, wall));
        P(t, porcelain, new Vector3(-w * 0.5f + wall * 0.5f, h * 0.5f, 0f), new Vector3(wall, h, d - wall * 2f));
        P(t, porcelain, new Vector3(w * 0.5f - wall * 0.5f, h * 0.5f, 0f), new Vector3(wall, h, d - wall * 2f));
        // Vòi + tay sen
        P(t, chrome, new Vector3(w * 0.5f - 0.12f, h + 0.06f, -d * 0.5f + 0.06f), new Vector3(0.04f, 0.12f, 0.04f));
        P(t, chrome, new Vector3(w * 0.5f - 0.12f, h + 0.11f, -d * 0.5f + 0.13f), new Vector3(0.04f, 0.03f, 0.16f));
        P(t, chrome, new Vector3(w * 0.5f - 0.2f, 1.3f, -d * 0.5f + 0.02f), new Vector3(0.025f, 1.4f, 0.025f));
        P(t, chrome, new Vector3(w * 0.5f - 0.2f, 2.0f, -d * 0.5f + 0.12f), new Vector3(0.16f, 0.03f, 0.16f));
        return Finish(root);
    }

    private static GameObject SinkPedestal()
    {
        GameObject root = Root("Sink_Pedestal");
        Transform t = root.transform;
        P(t, porcelain, new Vector3(0f, 0.38f, -0.06f), new Vector3(0.2f, 0.76f, 0.2f));
        const float w = 0.56f, d = 0.44f, y0 = 0.74f, h = 0.16f, wall = 0.05f;
        P(t, porcelain, new Vector3(0f, y0 + 0.025f, 0f), new Vector3(w, 0.05f, d));
        P(t, porcelain, new Vector3(0f, y0 + h * 0.5f, -d * 0.5f + wall * 0.5f), new Vector3(w, h, wall));
        P(t, porcelain, new Vector3(0f, y0 + h * 0.5f, d * 0.5f - wall * 0.5f), new Vector3(w, h, wall));
        P(t, porcelain, new Vector3(-w * 0.5f + wall * 0.5f, y0 + h * 0.5f, 0f), new Vector3(wall, h, d - wall * 2f));
        P(t, porcelain, new Vector3(w * 0.5f - wall * 0.5f, y0 + h * 0.5f, 0f), new Vector3(wall, h, d - wall * 2f));
        P(t, chrome, new Vector3(0f, y0 + h + 0.07f, -d * 0.5f + 0.03f), new Vector3(0.035f, 0.14f, 0.035f));
        P(t, chrome, new Vector3(0f, y0 + h + 0.13f, -d * 0.5f + 0.09f), new Vector3(0.03f, 0.025f, 0.12f));
        return Finish(root);
    }

    private static GameObject TowelRack()
    {
        GameObject root = Root("TowelRack");
        Transform t = root.transform;
        P(t, chrome, new Vector3(-0.3f, 1.2f, -0.02f), new Vector3(0.03f, 0.08f, 0.06f));
        P(t, chrome, new Vector3(0.3f, 1.2f, -0.02f), new Vector3(0.03f, 0.08f, 0.06f));
        P(t, chrome, new Vector3(0f, 1.2f, 0.02f), new Vector3(0.64f, 0.025f, 0.025f));
        P(t, blanket, new Vector3(0f, 0.98f, 0.035f), new Vector3(0.42f, 0.46f, 0.03f));
        P(t, blanket, new Vector3(0f, 0.98f, 0.005f), new Vector3(0.42f, 0.46f, 0.03f));
        return Finish(root, collider: false);
    }

    // ================================================================ Bếp

    private static GameObject Counter(string name, bool sink)
    {
        GameObject root = Root(name);
        Transform t = root.transform;
        const float w = 1.0f, d = 0.6f;
        P(t, black, new Vector3(0f, 0.05f, -0.04f), new Vector3(w, 0.1f, d - 0.08f));             // chân đế lùi vào
        P(t, cabinet, new Vector3(0f, 0.47f, -0.01f), new Vector3(w, 0.74f, d - 0.02f));
        for (int i = 0; i < 2; i++)
        {
            float x = (i == 0 ? -1f : 1f) * 0.25f;
            P(t, cabinet, new Vector3(x, 0.44f, d * 0.5f - 0.01f), new Vector3(0.47f, 0.62f, 0.02f));
            P(t, chrome, new Vector3(x - Mathf.Sign(x) * 0.18f, 0.68f, d * 0.5f + 0.01f), new Vector3(0.025f, 0.12f, 0.025f));
        }
        P(t, cabinet, new Vector3(0f, 0.81f, d * 0.5f - 0.01f), new Vector3(0.96f, 0.08f, 0.02f)); // ngăn kéo trên

        const float top = 0.88f, th = 0.04f;
        if (!sink)
        {
            P(t, counterTop, new Vector3(0f, top, 0f), new Vector3(w + 0.02f, th, d + 0.02f));
        }
        else
        {
            // Mặt đá chừa lỗ chậu rửa
            const float hw = 0.56f, hd = 0.38f;
            float side = (w + 0.02f - hw) * 0.5f;
            P(t, counterTop, new Vector3(-(hw + side) * 0.5f, top, 0f), new Vector3(side, th, d + 0.02f));
            P(t, counterTop, new Vector3((hw + side) * 0.5f, top, 0f), new Vector3(side, th, d + 0.02f));
            float front = (d + 0.02f - hd) * 0.5f;
            P(t, counterTop, new Vector3(0f, top, -(hd + front) * 0.5f), new Vector3(hw, th, front));
            P(t, counterTop, new Vector3(0f, top, (hd + front) * 0.5f), new Vector3(hw, th, front));
            P(t, metal, new Vector3(0f, top - 0.18f, 0f), new Vector3(hw, 0.02f, hd));
            P(t, metal, new Vector3(0f, top - 0.09f, -hd * 0.5f), new Vector3(hw, 0.18f, 0.01f));
            P(t, metal, new Vector3(0f, top - 0.09f, hd * 0.5f), new Vector3(hw, 0.18f, 0.01f));
            P(t, metal, new Vector3(-hw * 0.5f, top - 0.09f, 0f), new Vector3(0.01f, 0.18f, hd));
            P(t, metal, new Vector3(hw * 0.5f, top - 0.09f, 0f), new Vector3(0.01f, 0.18f, hd));
            P(t, chrome, new Vector3(0f, top + 0.14f, -d * 0.5f + 0.06f), new Vector3(0.04f, 0.28f, 0.04f));
            P(t, chrome, new Vector3(0f, top + 0.27f, -d * 0.5f + 0.16f), new Vector3(0.035f, 0.035f, 0.22f));
        }
        return Finish(root);
    }

    private static GameObject Stove()
    {
        GameObject root = Root("Kitchen_Stove");
        Transform t = root.transform;
        const float w = 0.72f, d = 0.6f;
        P(t, steel, new Vector3(0f, 0.45f, 0f), new Vector3(w, 0.9f, d));
        P(t, black, new Vector3(0f, 0.42f, d * 0.5f + 0.005f), new Vector3(w - 0.12f, 0.42f, 0.01f));   // cửa lò
        P(t, glass, new Vector3(0f, 0.44f, d * 0.5f + 0.012f), new Vector3(w - 0.26f, 0.22f, 0.005f));
        P(t, chrome, new Vector3(0f, 0.68f, d * 0.5f + 0.03f), new Vector3(w - 0.2f, 0.025f, 0.025f));  // tay nắm
        P(t, black, new Vector3(0f, 0.905f, 0f), new Vector3(w - 0.04f, 0.01f, d - 0.04f));             // mặt bếp
        foreach (float sx in new[] { -0.17f, 0.17f })
        foreach (float sz in new[] { -0.13f, 0.13f })
            P(t, black, new Vector3(sx, 0.92f, sz), new Vector3(0.2f, 0.02f, 0.2f));
        P(t, steel, new Vector3(0f, 1.0f, -d * 0.5f + 0.04f), new Vector3(w, 0.2f, 0.08f));            // bảng núm vặn
        for (int i = 0; i < 4; i++)
            P(t, black, new Vector3(-0.24f + i * 0.16f, 1.0f, -d * 0.5f + 0.09f), new Vector3(0.04f, 0.04f, 0.03f));
        return Finish(root);
    }

    private static GameObject Fridge()
    {
        GameObject root = Root("Fridge");
        Transform t = root.transform;
        const float w = 0.74f, d = 0.7f, h = 1.85f;
        P(t, steel, new Vector3(0f, h * 0.5f, 0f), new Vector3(w, h, d));
        P(t, black, new Vector3(0f, 1.22f, d * 0.5f + 0.003f), new Vector3(w - 0.02f, 0.015f, 0.006f)); // khe cửa
        P(t, chrome, new Vector3(-w * 0.5f + 0.08f, 1.5f, d * 0.5f + 0.03f), new Vector3(0.03f, 0.4f, 0.03f));
        P(t, chrome, new Vector3(-w * 0.5f + 0.08f, 0.9f, d * 0.5f + 0.03f), new Vector3(0.03f, 0.4f, 0.03f));
        P(t, black, new Vector3(0f, 0.04f, d * 0.5f - 0.02f), new Vector3(w - 0.06f, 0.06f, 0.02f));
        return Finish(root);
    }

    private static GameObject UpperCabinet()
    {
        GameObject root = Root("Kitchen_UpperCabinet");
        Transform t = root.transform;
        const float w = 1.0f, d = 0.34f, h = 0.7f;
        P(t, cabinet, new Vector3(0f, h * 0.5f, 0f), new Vector3(w, h, d));
        for (int i = 0; i < 2; i++)
        {
            float x = (i == 0 ? -1f : 1f) * 0.25f;
            P(t, cabinet, new Vector3(x, h * 0.5f, d * 0.5f + 0.01f), new Vector3(0.47f, h - 0.06f, 0.02f));
            P(t, chrome, new Vector3(x - Mathf.Sign(x) * 0.18f, 0.12f, d * 0.5f + 0.03f), new Vector3(0.025f, 0.12f, 0.025f));
        }
        return Finish(root);
    }

    private static GameObject DiningTable()
    {
        GameObject root = Root("Dining_Table");
        Transform t = root.transform;
        const float w = 1.5f, d = 0.85f, h = 0.76f;
        P(t, wood, new Vector3(0f, h - 0.025f, 0f), new Vector3(w, 0.05f, d));
        P(t, darkWood, new Vector3(0f, h - 0.09f, 0f), new Vector3(w - 0.12f, 0.08f, d - 0.12f));
        foreach (float sx in new[] { -1f, 1f })
        foreach (float sz in new[] { -1f, 1f })
            P(t, darkWood, new Vector3(sx * (w * 0.5f - 0.09f), (h - 0.05f) * 0.5f, sz * (d * 0.5f - 0.09f)), new Vector3(0.07f, h - 0.05f, 0.07f));
        return Finish(root);
    }

    private static GameObject DiningChair()
    {
        GameObject root = Root("Dining_Chair");
        Transform t = root.transform;
        const float s = 0.44f, seat = 0.46f;
        foreach (float sx in new[] { -1f, 1f })
        foreach (float sz in new[] { -1f, 1f })
            P(t, darkWood, new Vector3(sx * (s * 0.5f - 0.03f), seat * 0.5f, sz * (s * 0.5f - 0.03f)), new Vector3(0.045f, seat, 0.045f));
        P(t, wood, new Vector3(0f, seat, 0f), new Vector3(s, 0.05f, s));
        P(t, cushion, new Vector3(0f, seat + 0.04f, 0.01f), new Vector3(s - 0.06f, 0.04f, s - 0.08f));
        foreach (float sx in new[] { -1f, 1f })
            P(t, darkWood, new Vector3(sx * (s * 0.5f - 0.03f), seat + 0.25f, -s * 0.5f + 0.03f), new Vector3(0.045f, 0.5f, 0.045f));
        P(t, wood, new Vector3(0f, seat + 0.42f, -s * 0.5f + 0.03f), new Vector3(s, 0.14f, 0.035f));
        P(t, wood, new Vector3(0f, seat + 0.22f, -s * 0.5f + 0.03f), new Vector3(s - 0.08f, 0.05f, 0.03f));
        return Finish(root);
    }

    private static GameObject Desk()
    {
        GameObject root = Root("Desk");
        Transform t = root.transform;
        const float w = 1.3f, d = 0.65f, h = 0.75f;
        P(t, wood, new Vector3(0f, h - 0.02f, 0f), new Vector3(w, 0.04f, d));
        P(t, wood, new Vector3(-w * 0.5f + 0.02f, (h - 0.04f) * 0.5f, 0f), new Vector3(0.04f, h - 0.04f, d - 0.04f));
        P(t, wood, new Vector3(w * 0.5f - 0.22f, (h - 0.04f) * 0.5f, 0f), new Vector3(0.42f, h - 0.04f, d - 0.04f)); // tủ ngăn kéo
        for (int i = 0; i < 3; i++)
        {
            float y = 0.13f + i * 0.22f;
            P(t, darkWood, new Vector3(w * 0.5f - 0.22f, y, d * 0.5f - 0.01f), new Vector3(0.38f, 0.18f, 0.02f));
            P(t, chrome, new Vector3(w * 0.5f - 0.22f, y + 0.04f, d * 0.5f + 0.01f), new Vector3(0.12f, 0.02f, 0.02f));
        }
        P(t, wood, new Vector3(-0.2f, 0.4f, -d * 0.5f + 0.03f), new Vector3(w - 0.5f, 0.5f, 0.02f)); // tấm hậu
        return Finish(root);
    }

    // ================================================================ Kho / kỹ thuật

    private static GameObject MetalShelf()
    {
        GameObject root = Root("Shelf_Metal");
        Transform t = root.transform;
        const float w = 1.2f, d = 0.45f, h = 2.0f;
        foreach (float sx in new[] { -1f, 1f })
        foreach (float sz in new[] { -1f, 1f })
            P(t, metal, new Vector3(sx * (w * 0.5f - 0.02f), h * 0.5f, sz * (d * 0.5f - 0.02f)), new Vector3(0.04f, h, 0.04f));
        for (int i = 0; i < 4; i++)
            P(t, metal, new Vector3(0f, 0.12f + i * 0.6f, 0f), new Vector3(w, 0.03f, d));
        return Finish(root);
    }

    private static GameObject WashingMachine()
    {
        GameObject root = Root("WashingMachine");
        Transform t = root.transform;
        const float w = 0.6f, d = 0.6f, h = 0.85f;
        P(t, porcelain, new Vector3(0f, h * 0.5f, 0f), new Vector3(w, h, d));
        P(t, chrome, new Vector3(0f, 0.42f, d * 0.5f + 0.01f), new Vector3(0.4f, 0.02f, 0.4f), new Vector3(90f, 0f, 0f), prism);
        P(t, glass, new Vector3(0f, 0.42f, d * 0.5f + 0.02f), new Vector3(0.3f, 0.02f, 0.3f), new Vector3(90f, 0f, 0f), prism);
        P(t, black, new Vector3(0f, 0.77f, d * 0.5f + 0.005f), new Vector3(w - 0.06f, 0.1f, 0.01f));
        return Finish(root);
    }

    // ================================================================ Helpers

    private static GameObject Root(string name)
    {
        var go = new GameObject(name);
        SceneManager.MoveGameObjectToScene(go, scene);
        return go;
    }

    private static void P(Transform parent, Material mat, Vector3 pos, Vector3 size, Vector3 euler = default, Mesh mesh = null)
    {
        var go = new GameObject(mat != null ? mat.name.Replace("LP_", "") : "Part");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = size;
        go.AddComponent<MeshFilter>().sharedMesh = mesh != null ? mesh : box;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
    }

    private static GameObject Finish(GameObject root, bool collider = true)
    {
        if (!collider) return root;
        var b = new Bounds();
        bool has = false;
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>())
        {
            if (!has) { b = r.bounds; has = true; }
            else b.Encapsulate(r.bounds);
        }
        var col = root.AddComponent<BoxCollider>();
        col.center = b.center - root.transform.position;
        col.size = b.size;
        return root;
    }

    private static void Save(GameObject root)
    {
        PrefabUtility.SaveAsPrefabAsset(root, $"{Folder}/{root.name}.prefab");
        Object.DestroyImmediate(root);
    }

    private static Material Mat(string name, Color color, float smoothness, float metallic = 0f, bool keep = false)
    {
        string path = $"{MatDir}/{name}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null && keep) return m;
        bool create = m == null;
        if (create) m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smoothness);
        m.SetFloat("_Metallic", metallic);
        if (create)
        {
            EnsureFolder(MatDir);
            AssetDatabase.CreateAsset(m, path);
        }
        else EditorUtility.SetDirty(m);
        return m;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
