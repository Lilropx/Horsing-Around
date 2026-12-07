using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// Sinh model lowpoly (ghép từ khối hộp / lăng trụ 6 cạnh, flat shading) và prefab đã gắn sẵn script.
/// Menu: Tools > Horsing Around > Generate Lowpoly Props.
/// Chạy lại bất cứ lúc nào: prefab cũ bị ghi đè nhưng giữ GUID, nên object trong scene không mất liên kết.
/// </summary>
public static partial class PropGenerator
{
    private const string ArtDir = "Assets/Art/Lowpoly";
    private const string MeshDir = ArtDir + "/Meshes";
    private const string MatDir = ArtDir + "/Materials";
    private const string PrefabDir = "Assets/Prefabs/Props";

    private static Mesh box, prism;
    private static Material wood, darkWood, metal, rubber, plaster, drywall, dirt, bristle, marker, ghost, glass, hole;
    // Màu nhận diện dụng cụ (mỗi loại một màu) + dải phát sáng nhẹ để thấy được trong phòng tối
    private static Material toolOrange, toolRed, toolBlue, toolYellow, plankWood, panelTape, dirtRim, nightSky, crackMat;
    private static Material glowOrange, glowRed, glowCyan, glowGreen, glowYellow;
    private static int layerInteractable, layerHitable, layerWallSlot;
    private static Scene previewScene;

    [MenuItem("Tools/Horsing Around/Generate Lowpoly Props")]
    public static void Generate()
    {
        GenerateSilent();
        EditorUtility.DisplayDialog("Lowpoly Props", $"Đã tạo xong prefab trong:\n{PrefabDir}", "OK");
    }

    /// <summary>Như Generate nhưng không hiện hộp thoại (gọi từ script khác).</summary>
    public static void GenerateSilent()
    {
        EnsureFolder(MeshDir);
        EnsureFolder(MatDir);
        EnsureFolder(PrefabDir);

        layerInteractable = Layer("Interactable");
        layerHitable = Layer("Hitable");
        layerWallSlot = Layer("WallSlot");

        box = GetOrCreateMesh("LP_Box", BuildBox);
        prism = GetOrCreateMesh("LP_Prism6", () => BuildPrism(6));

        wood = Mat("LP_Wood", new Color(0.55f, 0.36f, 0.2f), 0.2f);
        darkWood = Mat("LP_DarkWood", new Color(0.28f, 0.18f, 0.11f), 0.15f);
        metal = Mat("LP_Metal", new Color(0.42f, 0.44f, 0.47f), 0.55f, 0.8f);
        rubber = Mat("LP_Rubber", new Color(0.62f, 0.12f, 0.1f), 0.3f);
        plaster = Mat("LP_Plaster", new Color(0.72f, 0.69f, 0.62f), 0.05f);
        drywall = Mat("LP_Drywall", new Color(0.86f, 0.85f, 0.8f), 0.05f);
        dirt = Mat("LP_Dirt", new Color(0.2f, 0.14f, 0.08f), 0.93f); // ướt bóng = lau được
        bristle = Mat("LP_Bristle", new Color(0.9f, 0.75f, 0.2f), 0.1f);
        hole = Mat("LP_Hole", new Color(0.03f, 0.03f, 0.035f), 0f);
        marker = Mat("LP_NailMarker", new Color(0.9f, 0.15f, 0.1f), 0.2f, 0f, false, new Color(1.2f, 0.15f, 0.1f));
        ghost = Mat("LP_Ghost", new Color(0.4f, 0.9f, 1f, 0.35f), 0.5f, 0f, true);
        glass = Mat("LP_Glass", new Color(0.6f, 0.75f, 0.8f, 0.45f), 0.9f, 0f, true);

        toolOrange = Mat("LP_ToolOrange", new Color(0.98f, 0.45f, 0.06f), 0.45f);
        toolRed = Mat("LP_ToolRed", new Color(0.82f, 0.08f, 0.06f), 0.5f, 0.2f);
        toolBlue = Mat("LP_ToolBlue", new Color(0.08f, 0.42f, 0.9f), 0.45f);
        toolYellow = Mat("LP_ToolYellow", new Color(1f, 0.8f, 0.08f), 0.4f);
        plankWood = Mat("LP_PlankWood", new Color(0.86f, 0.66f, 0.4f), 0.25f);
        panelTape = Mat("LP_PanelTape", new Color(0.35f, 0.75f, 0.4f), 0.3f);
        dirtRim = Mat("LP_DirtRim", new Color(0.32f, 0.3f, 0.12f), 0.9f); // viền vết bẩn ướt -> bắt sáng đèn pin
        nightSky = Mat("LP_NightSky", new Color(0.04f, 0.06f, 0.12f), 0.2f, 0f, false, new Color(0.025f, 0.045f, 0.11f));
        crackMat = Mat("LP_Crack", new Color(0.05f, 0.04f, 0.04f), 0f);
        glowOrange = Mat("LP_GlowOrange", new Color(1f, 0.55f, 0.15f), 0.5f, 0f, false, new Color(1.6f, 0.65f, 0.1f));
        glowRed = Mat("LP_GlowRed", new Color(1f, 0.25f, 0.2f), 0.5f, 0f, false, new Color(1.6f, 0.2f, 0.12f));
        glowCyan = Mat("LP_GlowCyan", new Color(0.3f, 0.9f, 1f), 0.5f, 0f, false, new Color(0.2f, 1.2f, 1.6f));
        glowGreen = Mat("LP_GlowGreen", new Color(0.4f, 1f, 0.45f), 0.5f, 0f, false, new Color(0.3f, 1.5f, 0.35f));
        glowYellow = Mat("LP_GlowYellow", new Color(1f, 0.9f, 0.3f), 0.5f, 0f, false, new Color(1.5f, 1.2f, 0.2f));

        previewScene = EditorSceneManager.NewPreviewScene();
        try
        {
            CreateHammer();
            CreateSledgehammer();
            CreateScrubBrush();
            CreatePlank();
            CreateWallPanel();
            CreateGlassPane();
            CreateDirt();
            GameObject nailPrefab = CreateNailPoint();
            CreateWallSlot(nailPrefab);
            CreateSlotVariants(nailPrefab); // lỗ tường nhiều hình + tấm vá tương ứng (Resources/RepairVariants)
            CreateWallBreach(nailPrefab);   // lỗ thủng lớn đi xuyên được + tấm ván ép
            CreateBreakableWall();
            CreateBrokenWindow();
            CreateToolRack();
            CreateThrowables();              // đồ ném gây choáng (Resources/Throwables)
            CreateChoreProps();              // việc vặt (Resources/Chores)
            CreateSupplyStorage();           // kệ vật liệu + giá dựng tấm (Resources/Supplies)
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(previewScene);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log($"[PropGenerator] Đã tạo prefab trong {PrefabDir}");
    }

    [MenuItem("Tools/Horsing Around/Add Renovation Manager To Scene")]
    public static void AddManager()
    {
        if (Object.FindFirstObjectByType<RenovationManager>() != null)
        {
            EditorUtility.DisplayDialog("Renovation Manager", "Scene đã có RenovationManager.", "OK");
            return;
        }

        var go = new GameObject("GameManager");
        go.AddComponent<RenovationManager>();
        Undo.RegisterCreatedObjectUndo(go, "Add Renovation Manager");
        Selection.activeGameObject = go;
        EditorSceneManager.MarkSceneDirty(go.scene);
    }

    // =====================================================================
    // DỤNG CỤ
    // =====================================================================

    // Gốc (root) đặt ở chỗ tay cầm. Model hướng lên trên (+Y), mặt đập hướng tới trước (+Z).
    // Mỗi dụng cụ có MÀU NHẬN DIỆN riêng (cam = búa, đỏ = búa tạ, xanh dương = bàn chải)
    // và một dải phát sáng nhẹ (emission) để thấy được khi nằm trong phòng tối.
    private static void CreateHammer()
    {
        GameObject root = NewPickable("Hammer", "hammer", "Hammer", 1f, out Transform model);

        Part(model, "Grip", prism, toolOrange, new Vector3(0f, 0.035f, 0f), new Vector3(0.05f, 0.14f, 0.05f));
        Part(model, "GripBand", prism, glowOrange, new Vector3(0f, 0.115f, 0f), new Vector3(0.054f, 0.018f, 0.054f));
        Part(model, "GripCap", prism, black(), new Vector3(0f, -0.04f, 0f), new Vector3(0.054f, 0.012f, 0.054f));
        Part(model, "Handle", prism, wood, new Vector3(0f, 0.2f, 0f), new Vector3(0.036f, 0.18f, 0.036f));
        Part(model, "Head", box, metal, new Vector3(0f, 0.31f, 0.0f), new Vector3(0.048f, 0.06f, 0.15f));
        Part(model, "HeadStripe", box, toolOrange, new Vector3(0f, 0.31f, 0.0f), new Vector3(0.05f, 0.062f, 0.03f));
        Part(model, "Face", prism, metal, new Vector3(0f, 0.31f, 0.09f), new Vector3(0.062f, 0.04f, 0.062f), new Vector3(90f, 0f, 0f));
        Part(model, "ClawL", box, metal, new Vector3(-0.013f, 0.3f, -0.1f), new Vector3(0.015f, 0.034f, 0.075f), new Vector3(-28f, 0f, 0f));
        Part(model, "ClawR", box, metal, new Vector3(0.013f, 0.3f, -0.1f), new Vector3(0.015f, 0.034f, 0.075f), new Vector3(-28f, 0f, 0f));
        model.localScale = Vector3.one * 1.15f;

        var tool = root.AddComponent<HammerTool>();
        SetupTool(tool, model, range: 2.2f, cooldown: 0.35f, swingAngle: 70f, swingTime: 0.3f);
        SetFloat(tool, "damage", 10f);
        SetBool(tool, "canDriveNails", true);
        ToolColliders(root, -0.06f, 0.33f, 0.028f, new Vector3(0f, 0.356f, 0.005f), new Vector3(0.065f, 0.08f, 0.22f));
        HoldPose(root, new Vector3(0f, -0.02f, 0f), new Vector3(20f, -25f, 12f));

        Save(root, "Hammer");
    }

    private static void CreateSledgehammer()
    {
        GameObject root = NewPickable("Sledgehammer", "sledgehammer", "Sledgehammer", 4.5f, out Transform model);

        Part(model, "Grip", prism, toolYellow, new Vector3(0f, 0.04f, 0f), new Vector3(0.058f, 0.24f, 0.058f));
        Part(model, "GripBand", prism, glowRed, new Vector3(0f, 0.17f, 0f), new Vector3(0.062f, 0.025f, 0.062f));
        Part(model, "Handle", prism, wood, new Vector3(0f, 0.42f, 0f), new Vector3(0.046f, 0.5f, 0.046f));
        Part(model, "Head", box, toolRed, new Vector3(0f, 0.7f, 0f), new Vector3(0.14f, 0.14f, 0.32f));
        Part(model, "HeadBand", box, glowRed, new Vector3(0f, 0.7f, 0f), new Vector3(0.145f, 0.145f, 0.03f));
        Part(model, "FaceFront", box, metal, new Vector3(0f, 0.7f, 0.17f), new Vector3(0.12f, 0.12f, 0.03f));
        Part(model, "FaceBack", box, metal, new Vector3(0f, 0.7f, -0.17f), new Vector3(0.12f, 0.12f, 0.03f));

        var tool = root.AddComponent<HammerTool>();
        SetupTool(tool, model, range: 2.5f, cooldown: 0.9f, swingAngle: 85f, swingTime: 0.55f);
        SetFloat(tool, "damage", 40f);
        SetBool(tool, "canDriveNails", false);
        SetFloat(tool, "pushForce", 8f);
        ToolColliders(root, -0.08f, 0.66f, 0.032f, new Vector3(0f, 0.7f, 0f), new Vector3(0.15f, 0.15f, 0.37f));
        HoldPose(root, new Vector3(0.05f, -0.28f, 0.15f), new Vector3(42f, -25f, 22f));

        Save(root, "Sledgehammer");
    }

    // Cây lau nhà (thay cho bàn chải cũ, giữ tên prefab ScrubBrush + itemId "brush" để không mất liên kết).
    // Model này chỉ hiện khi nằm dưới đất; khi cầm, MopTool tự dựng cán + đầu lau + sợi tua có vật lý.
    private static void CreateScrubBrush()
    {
        GameObject root = NewPickable("ScrubBrush", "brush", "Mop", 1.2f, out Transform model);

        Material strand = Mat("LP_MopStrand", new Color(0.8f, 0.76f, 0.62f), 0.15f);
        Material headMat = Mat("LP_MopHead", new Color(0.12f, 0.45f, 0.85f), 0.4f);

        Part(model, "Grip", prism, toolBlue, new Vector3(0f, 0.06f, 0f), new Vector3(0.04f, 0.16f, 0.04f));
        Part(model, "GripBand", prism, glowCyan, new Vector3(0f, 0.15f, 0f), new Vector3(0.044f, 0.02f, 0.044f));
        Part(model, "Stick", prism, wood, new Vector3(0f, 0.8f, 0f), new Vector3(0.032f, 1.3f, 0.032f));
        Part(model, "Head", prism, headMat, new Vector3(0f, 1.48f, 0f), new Vector3(0.15f, 0.07f, 0.15f));
        for (int i = 0; i < 12; i++)
        {
            float a = i / 12f * 360f;
            Quaternion q = Quaternion.Euler(0f, a, 0f);
            Vector3 dir = q * Vector3.forward;
            Part(model, "Strand", box, strand, new Vector3(0f, 1.55f, 0f) + dir * 0.1f + Vector3.up * 0.08f,
                new Vector3(0.035f, 0.3f, 0.02f), new Vector3(Random.Range(10f, 35f), a, 0f));
        }

        var tool = root.AddComponent<MopTool>();
        SetupTool(tool, model, range: 2.6f, cooldown: 0.1f, swingAngle: 0f, swingTime: 0f);
        ToolColliders(root, -0.02f, 1.45f, 0.025f, new Vector3(0f, 1.48f, 0f), new Vector3(0.16f, 0.08f, 0.16f),
            new Vector3(0f, 1.62f, 0f), new Vector3(0.22f, 0.18f, 0.22f));
        HoldPose(root, Vector3.zero, new Vector3(60f, 0f, 0f));
        var so = new SerializedObject(tool);
        so.FindProperty("boxMesh").objectReferenceValue = box;
        so.FindProperty("cylinderMesh").objectReferenceValue = prism;
        so.FindProperty("stickMaterial").objectReferenceValue = wood;
        so.FindProperty("headMaterial").objectReferenceValue = headMat;
        so.FindProperty("strandMaterial").objectReferenceValue = strand;
        so.FindProperty("staticModel").objectReferenceValue = model;
        so.ApplyModifiedPropertiesWithoutUndo();

        Save(root, "ScrubBrush");
    }

    // =====================================================================
    // VẬT LIỆU
    // =====================================================================

    private static void CreatePlank()
    {
        GameObject root = NewPickable("Plank", "plank", "Plank", 1.5f, out Transform model);
        Part(model, "Board", box, plankWood, Vector3.zero, new Vector3(0.16f, 0.03f, 0.95f));
        Part(model, "Grain1", box, wood, new Vector3(0.035f, 0.0152f, 0.1f), new Vector3(0.008f, 0.001f, 0.55f));
        Part(model, "Grain2", box, wood, new Vector3(-0.04f, 0.0152f, -0.15f), new Vector3(0.008f, 0.001f, 0.4f));
        // Hai đầu sơn vàng phát sáng (kiểu đánh dấu gỗ công trường) + đinh sẵn
        Part(model, "EndA", box, glowYellow, new Vector3(0f, 0f, 0.46f), new Vector3(0.162f, 0.032f, 0.04f));
        Part(model, "EndB", box, glowYellow, new Vector3(0f, 0f, -0.46f), new Vector3(0.162f, 0.032f, 0.04f));
        Part(model, "Nail1", prism, metal, new Vector3(0.04f, 0.017f, 0.38f), new Vector3(0.016f, 0.004f, 0.016f));
        Part(model, "Nail2", prism, metal, new Vector3(-0.04f, 0.017f, 0.38f), new Vector3(0.016f, 0.004f, 0.016f));
        Part(model, "Nail3", prism, metal, new Vector3(0.04f, 0.017f, -0.38f), new Vector3(0.016f, 0.004f, 0.016f));
        Part(model, "Nail4", prism, metal, new Vector3(-0.04f, 0.017f, -0.38f), new Vector3(0.016f, 0.004f, 0.016f));
        FitCollider(root);
        HoldPose(root, new Vector3(0.05f, -0.05f, 0.15f), new Vector3(10f, -30f, -15f));
        Save(root, "Plank");
    }

    // Tấm thạch cao (drywall) để vá lỗ tường hỏng: mặt giấy trắng ngà, cạnh xám, băng keo nối ở mép, nhãn cam nhỏ.
    private static void CreateWallPanel()
    {
        GameObject root = NewPickable("WallPanel", "wall_panel", "Drywall Panel", 5f, out Transform model);
        Material jointTape = Mat("LP_JointTape", new Color(0.86f, 0.8f, 0.66f), 0.2f);
        Material label = Mat("LP_MarkPaint", new Color(1f, 0.45f, 0.05f), 0.3f, 0f, false, new Color(0.55f, 0.2f, 0.02f));
        Part(model, "Board", box, drywall, Vector3.zero, new Vector3(0.9f, 0.9f, 0.04f));
        Part(model, "Core", box, plaster, Vector3.zero, new Vector3(0.904f, 0.86f, 0.03f)); // lõi thạch cao lộ ở cạnh
        foreach (float side in new[] { -1f, 1f })
        {
            float z = side * 0.0205f;
            Part(model, "TapeTop", box, jointTape, new Vector3(0f, 0.43f, z), new Vector3(0.9f, 0.05f, 0.002f));
            Part(model, "TapeBottom", box, jointTape, new Vector3(0f, -0.43f, z), new Vector3(0.9f, 0.05f, 0.002f));
            Part(model, "TapeLeft", box, jointTape, new Vector3(-0.43f, 0f, z), new Vector3(0.05f, 0.81f, 0.002f));
            Part(model, "TapeRight", box, jointTape, new Vector3(0.43f, 0f, z), new Vector3(0.05f, 0.81f, 0.002f));
        }
        Part(model, "Label", box, label, new Vector3(0.28f, -0.3f, -0.022f), new Vector3(0.16f, 0.08f, 0.002f));
        Part(model, "Label2", box, label, new Vector3(0.28f, -0.3f, 0.022f), new Vector3(0.16f, 0.08f, 0.002f));
        FitCollider(root);
        HoldPose(root, new Vector3(0.45f, -0.65f, 0.8f), new Vector3(22f, -52f, 10f));
        Save(root, "WallPanel");
    }

    // Tấm kính thay cửa sổ (cầm trên tay): kính + góc bìa bảo vệ + băng keo xanh.
    private static void CreateGlassPane()
    {
        GameObject root = NewPickable("GlassPane", "glass_pane", "Glass Pane", 3f, out Transform model);
        Material cardboard = Mat("LP_Cardboard", new Color(0.66f, 0.5f, 0.32f), 0.1f);
        Material tape = Mat("LP_GlassTape", new Color(0.15f, 0.45f, 0.95f), 0.3f, 0f, false, new Color(0.03f, 0.12f, 0.35f));
        Part(model, "Glass", box, glass, Vector3.zero, new Vector3(0.6f, 0.7f, 0.012f));
        Part(model, "TapeX1", box, tape, new Vector3(0f, 0f, -0.007f), new Vector3(0.7f, 0.04f, 0.002f), new Vector3(0f, 0f, 49f));
        Part(model, "TapeX2", box, tape, new Vector3(0f, 0f, -0.007f), new Vector3(0.7f, 0.04f, 0.002f), new Vector3(0f, 0f, -49f));
        Vector2[] corners = { new Vector2(-0.28f, 0.33f), new Vector2(0.28f, 0.33f), new Vector2(-0.28f, -0.33f), new Vector2(0.28f, -0.33f) };
        foreach (Vector2 c in corners)
            Part(model, "Corner", box, cardboard, new Vector3(c.x, c.y, 0f), new Vector3(0.08f, 0.08f, 0.03f));
        FitCollider(root);
        HoldPose(root, new Vector3(0.3f, -0.45f, 0.6f), new Vector3(22f, -52f, 10f));
        Save(root, "GlassPane");
    }

    // =====================================================================
    // NHIỆM VỤ CẢI TẠO
    // =====================================================================

    // Vết bẩn LAU ĐƯỢC: vũng tươi hình bắn toé (lõi + giọt văng), bóng ướt, có đốm lấp lánh (Glint) nhấp nháy.
    // Màu do RenovationDirector nhuộm (máu tươi / nhớt / dầu); vết trang trí khô xỉn của HouseDecay thì KHÔNG lau được.
    private static void CreateDirt()
    {
        GameObject root = NewRoot("DirtStain", layerHitable);
        Transform t = root.transform;
        var rnd = new System.Random(7);
        float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);

        // Viền ướt tối hơn bên dưới, lõi bên trên
        Part(t, "Rim1", box, dirtRim, new Vector3(0f, 0.003f, 0f), new Vector3(0.78f, 0.006f, 0.6f), new Vector3(0f, 12f, 0f));
        Part(t, "Rim2", box, dirtRim, new Vector3(0.2f, 0.004f, 0.14f), new Vector3(0.48f, 0.006f, 0.42f), new Vector3(0f, -28f, 0f));
        Part(t, "Blob1", box, dirt, new Vector3(0f, 0.007f, 0f), new Vector3(0.62f, 0.008f, 0.46f), new Vector3(0f, 12f, 0f));
        Part(t, "Blob2", box, dirt, new Vector3(0.18f, 0.008f, 0.12f), new Vector3(0.36f, 0.008f, 0.32f), new Vector3(0f, -28f, 0f));
        Part(t, "Blob3", box, dirt, new Vector3(-0.2f, 0.0075f, -0.1f), new Vector3(0.32f, 0.008f, 0.26f), new Vector3(0f, 40f, 0f));
        Part(t, "Blob4", box, dirt, new Vector3(-0.05f, 0.0078f, 0.2f), new Vector3(0.28f, 0.008f, 0.2f), new Vector3(0f, 65f, 0f));

        // Giọt văng ra xung quanh (nhỏ dần theo khoảng cách) + vệt kéo dài
        for (int i = 0; i < 14; i++)
        {
            float a = R(0f, Mathf.PI * 2f);
            float d = R(0.36f, 0.75f);
            float s = Mathf.Lerp(0.09f, 0.03f, (d - 0.36f) / 0.39f);
            Vector3 p = new Vector3(Mathf.Cos(a) * d, 0.006f, Mathf.Sin(a) * d * 0.85f);
            Part(t, "Drop", box, dirt, p, new Vector3(s, 0.007f, s * R(0.7f, 1.6f)), new Vector3(0f, -a * Mathf.Rad2Deg, 0f));
        }
        for (int i = 0; i < 4; i++)
        {
            float a = R(0f, 360f);
            Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
            Part(t, "Streak", box, dirt, dir * 0.4f + Vector3.up * 0.0065f, new Vector3(0.035f, 0.007f, R(0.2f, 0.35f)), new Vector3(0f, a, 0f));
        }

        // Đốm lấp lánh (phát sáng nhẹ, Dirt.cs làm nhấp nháy): dấu hiệu "vết này lau được", thấy cả trong tối
        Material glint = Mat("LP_DirtGlint", new Color(1f, 1f, 0.95f), 0.9f, 0f, false, new Color(1.6f, 1.6f, 1.5f));
        for (int i = 0; i < 4; i++)
        {
            Vector3 p = new Vector3(R(-0.28f, 0.28f), 0.014f, R(-0.22f, 0.22f));
            Part(t, "Glint", box, glint, p, new Vector3(0.025f, 0.004f, 0.025f), new Vector3(0f, 45f, 0f));
        }

        BoxCollider col = FitCollider(root);
        col.isTrigger = true; // không cản bước chân, dụng cụ vẫn raycast trúng
        col.size = new Vector3(col.size.x, 0.08f, col.size.z);
        root.AddComponent<Dirt>();
        Save(root, "DirtStain");
    }

    private static Material blackMat;
    private static Material black() => blackMat != null ? blackMat : blackMat = Mat("LP_Black", new Color(0.06f, 0.06f, 0.07f), 0.3f);

    // Mặt tường ở z = 0, đinh nhô ra phía -Z (phía người chơi) và lún vào theo +Z.
    private static GameObject CreateNailPoint()
    {
        GameObject root = NewRoot("NailPoint", layerHitable);

        var col = root.AddComponent<BoxCollider>();
        col.isTrigger = true;
        col.center = new Vector3(0f, 0f, -0.03f);
        col.size = new Vector3(0.08f, 0.08f, 0.07f);

        var nail = new GameObject("Nail").transform;
        nail.SetParent(root.transform, false);
        nail.localPosition = new Vector3(0f, 0f, -0.04f);
        Part(nail, "Head", prism, metal, Vector3.zero, new Vector3(0.022f, 0.005f, 0.022f), new Vector3(90f, 0f, 0f));
        Part(nail, "Shaft", prism, metal, new Vector3(0f, 0f, 0.03f), new Vector3(0.007f, 0.06f, 0.007f), new Vector3(90f, 0f, 0f));

        Transform mark = Part(root.transform, "Marker", prism, marker, new Vector3(0f, 0f, -0.002f), new Vector3(0.05f, 0.002f, 0.05f), new Vector3(90f, 0f, 0f));

        var np = root.AddComponent<NailPoint>();
        var so = new SerializedObject(np);
        so.FindProperty("nailVisual").objectReferenceValue = nail;
        so.FindProperty("marker").objectReferenceValue = mark.gameObject;
        so.FindProperty("driveAxis").vector3Value = Vector3.forward;
        so.FindProperty("driveDistance").floatValue = 0.04f;
        so.ApplyModifiedPropertiesWithoutUndo();

        return Save(root, "NailPoint");
    }

    // Mảng tường bị hỏng (lỗ thủng lộ khung gỗ + bông cách nhiệt, mép thạch cao vỡ nham nhở, đánh dấu sơn cam).
    // Người chơi đặt tấm thạch cao vào (LMB) rồi đóng 4 đinh; đặt tấm vào thì phần lỗ ẩn đi (vá xong).
    // Quy ước: gốc ở mặt tường (z = 0), +Z hướng VÀO tường -> mọi chi tiết nằm ở z <= 0 (trước mặt tường).
    private static void CreateWallSlot(GameObject nailPrefab)
    {
        GameObject root = NewRoot("WallSlot", layerWallSlot);

        var col = root.AddComponent<BoxCollider>();
        col.isTrigger = true;
        col.size = new Vector3(1f, 1f, 0.15f);

        Material insulation = Mat("LP_Insulation", new Color(0.92f, 0.58f, 0.62f), 0.05f);
        Material markPaint = Mat("LP_MarkPaint", new Color(1f, 0.45f, 0.05f), 0.3f, 0f, false, new Color(0.55f, 0.2f, 0.02f));
        var rnd = new System.Random(11);
        float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);

        var holeRoot = new GameObject("HoleVisual").transform;
        holeRoot.SetParent(root.transform, false);
        // Hốc tường tối
        Part(holeRoot, "Cavity", box, hole, new Vector3(0f, 0f, -0.003f), new Vector3(0.86f, 0.86f, 0.004f));
        // Khung gỗ bên trong: 2 thanh đứng + 1 thanh ngang
        Part(holeRoot, "StudL", box, wood, new Vector3(-0.26f, 0f, -0.01f), new Vector3(0.07f, 0.86f, 0.012f));
        Part(holeRoot, "StudR", box, wood, new Vector3(0.27f, 0f, -0.01f), new Vector3(0.07f, 0.86f, 0.012f));
        Part(holeRoot, "Noggin", box, wood, new Vector3(0f, 0.08f, -0.011f), new Vector3(0.48f, 0.06f, 0.012f));
        // Bông cách nhiệt lòi ra giữa các thanh
        for (int i = 0; i < 6; i++)
            Part(holeRoot, "Insulation", box, insulation, new Vector3(R(-0.18f, 0.18f), R(-0.35f, 0.35f), -0.008f),
                new Vector3(R(0.12f, 0.22f), R(0.1f, 0.2f), 0.008f), new Vector3(0f, 0f, R(0f, 90f)));
        // Mép thạch cao vỡ nham nhở quanh lỗ
        for (int i = 0; i < 22; i++)
        {
            float a = i / 22f * Mathf.PI * 2f;
            Vector2 dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            float r = 0.43f / Mathf.Max(Mathf.Abs(dir.x), Mathf.Abs(dir.y)); // theo cạnh hình vuông
            Vector2 p = dir * (r + R(-0.03f, 0.04f));
            Part(holeRoot, "JaggedEdge", box, drywall, new Vector3(p.x, p.y, -0.006f),
                new Vector3(R(0.07f, 0.16f), R(0.04f, 0.09f), 0.012f), new Vector3(0f, 0f, a * Mathf.Rad2Deg + R(-30f, 30f)));
        }
        // Vết nứt toả ra tường xung quanh
        for (int i = 0; i < 7; i++)
        {
            float a = R(0f, 360f);
            Vector3 d = Quaternion.Euler(0f, 0f, a) * Vector3.right;
            float len = R(0.15f, 0.35f);
            Part(holeRoot, "Crack", box, crackMat, d * (0.5f + len * 0.5f) + Vector3.forward * -0.002f, new Vector3(len, 0.012f, 0.002f), new Vector3(0f, 0f, a));
        }
        // Thợ đánh dấu bằng sơn cam (hơi phát quang) quanh chỗ cần vá
        for (int i = 0; i < 16; i++)
        {
            int side = i / 4, k = i % 4;
            float t = -0.45f + k * 0.3f;
            Vector3 pos = side switch
            {
                0 => new Vector3(t, 0.6f, -0.002f),
                1 => new Vector3(t, -0.6f, -0.002f),
                2 => new Vector3(-0.6f, t, -0.002f),
                _ => new Vector3(0.6f, t, -0.002f),
            };
            Vector3 size = side < 2 ? new Vector3(0.18f, 0.025f, 0.002f) : new Vector3(0.025f, 0.18f, 0.002f);
            Part(holeRoot, "Mark", box, markPaint, pos, size);
        }

        Transform ghostT = Part(root.transform, "PreviewGhost", box, ghost, Vector3.zero, new Vector3(0.9f, 0.9f, 0.04f));

        // Đinh nằm trên mặt trước của tấm tường (dày 0.04 -> mặt trước ở z = -0.02)
        Vector2[] corners = { new Vector2(-0.38f, 0.38f), new Vector2(0.38f, 0.38f), new Vector2(-0.38f, -0.38f), new Vector2(0.38f, -0.38f) };
        var nails = new List<NailPoint>();
        foreach (Vector2 c in corners)
        {
            var n = (GameObject)PrefabUtility.InstantiatePrefab(nailPrefab, previewScene);
            n.transform.SetParent(root.transform, false);
            n.transform.localPosition = new Vector3(c.x, c.y, -0.02f);
            nails.Add(n.GetComponent<NailPoint>());
        }

        var slot = root.AddComponent<WallSlot>();
        var so = new SerializedObject(slot);
        so.FindProperty("previewGhost").objectReferenceValue = ghostT.gameObject;
        SerializedProperty arr = so.FindProperty("nailPoints");
        arr.arraySize = nails.Count;
        for (int i = 0; i < nails.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = nails[i];
        so.ApplyModifiedPropertiesWithoutUndo();
        // Đặt tấm thạch cao vào thì lỗ được che -> ẩn hốc + mép vỡ (chỉ còn tấm vá có băng keo)
        UnityEditor.Events.UnityEventTools.AddBoolPersistentListener(slot.onPanelPlaced, holeRoot.gameObject.SetActive, false);

        // Nhô ra trước lớp ốp chân tường / nẹp ngang (sâu tới ~0.045) để không bị che; viền thạch cao vỡ nối về mặt tường
        ShiftChildren(root.transform, -0.05f);
        col.center = new Vector3(0f, 0f, -0.05f);
        var snap = new GameObject("SnapPoint").transform;
        snap.SetParent(root.transform, false);
        snap.localPosition = new Vector3(0f, 0f, -0.05f);
        var snapSo = new SerializedObject(slot);
        snapSo.FindProperty("snapPoint").objectReferenceValue = snap;
        snapSo.ApplyModifiedPropertiesWithoutUndo();
        foreach (var (pos, size) in new[]
                 {
                     (new Vector3(0f, 0.46f, 0.025f), new Vector3(0.96f, 0.04f, 0.05f)), (new Vector3(0f, -0.46f, 0.025f), new Vector3(0.96f, 0.04f, 0.05f)),
                     (new Vector3(-0.46f, 0f, 0.025f), new Vector3(0.04f, 0.96f, 0.05f)), (new Vector3(0.46f, 0f, 0.025f), new Vector3(0.04f, 0.96f, 0.05f)),
                 })
            Part(holeRoot, "BrokenThickness", box, plaster, pos, size);
        Save(root, "WallSlot");
    }

    // Gốc ở chân tường để đặt xuống sàn cho dễ
    private static void CreateBreakableWall()
    {
        GameObject root = NewRoot("BreakableWall", layerHitable);

        if (TryBuildWallFromFbx(root)) return;

        var size = new Vector3(2f, 2.5f, 0.15f);
        Transform model = Part(root.transform, "Model", box, plaster, new Vector3(0f, size.y * 0.5f, 0f), size);
        // Vết nứt tạm (chờ model Blender): mạng nứt toả ra từ một điểm va, hai mặt tường
        var cracks = new (Vector2 a, float angle, float len, float width)[]
        {
            (new Vector2(0.25f, 1.45f), 35f, 0.55f, 0.022f), (new Vector2(0.25f, 1.45f), -145f, 0.5f, 0.02f),
            (new Vector2(0.25f, 1.45f), 100f, 0.4f, 0.018f), (new Vector2(0.25f, 1.45f), -60f, 0.6f, 0.02f),
            (new Vector2(0.48f, 1.6f), 70f, 0.3f, 0.012f), (new Vector2(-0.15f, 1.22f), -120f, 0.35f, 0.012f),
            (new Vector2(0.55f, 0.93f), -30f, 0.32f, 0.012f), (new Vector2(0.18f, 1.85f), 140f, 0.28f, 0.01f),
            (new Vector2(-0.4f, 1.0f), -100f, 0.4f, 0.012f), (new Vector2(0.75f, 1.75f), 20f, 0.25f, 0.01f),
        };
        foreach (float face in new[] { -0.0765f, 0.0765f })
        {
            foreach (var c in cracks)
            {
                float rad = c.angle * Mathf.Deg2Rad;
                Vector2 mid = c.a + new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * c.len * 0.5f;
                Part(root.transform, "Crack", box, crackMat, new Vector3(mid.x, mid.y, face), new Vector3(c.len, c.width, 0.002f), new Vector3(0f, 0f, c.angle));
            }
            Part(root.transform, "Impact", prism, crackMat, new Vector3(0.25f, 1.45f, face), new Vector3(0.09f, 0.002f, 0.09f), new Vector3(90f, 0f, 0f));
        }

        var col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, size.y * 0.5f, 0f);
        col.size = size;

        var wall = root.AddComponent<BreakableWall>();
        var so = new SerializedObject(wall);
        so.FindProperty("sourceRenderer").objectReferenceValue = model.GetComponent<MeshRenderer>();
        so.FindProperty("grid").vector3IntValue = new Vector3Int(4, 5, 1);
        so.ApplyModifiedPropertiesWithoutUndo();

        Save(root, "BreakableWall");
    }

    // Giá treo dụng cụ (pegboard) gắn tường ở sảnh: búa, búa tạ treo trên móc, có viền bóng dụng cụ như xưởng thật;
    // cây lau dựng dựa tường bên cạnh. Gốc ở chân tường (y = 0, mặt tường z = 0), +Z hướng VÀO tường.
    // Con "Slot_*" là tư thế đặt dụng cụ (RenovationDirector treo dụng cụ vào, để kinematic tới khi được nhặt).
    private static void CreateToolRack()
    {
        GameObject root = NewRoot("ToolRack", 0);
        Transform t = root.transform;
        Material board = Mat("LP_Pegboard", new Color(0.62f, 0.47f, 0.32f), 0.15f);
        Material shadowPaint = Mat("LP_ShadowPaint", new Color(0.22f, 0.16f, 0.11f), 0.1f);
        const float w = 1.5f, h = 1.15f, cy = 1.45f;

        Part(t, "Board", box, board, new Vector3(0f, cy, -0.02f), new Vector3(w, h, 0.02f));
        Part(t, "FrameTop", box, darkWood, new Vector3(0f, cy + h * 0.5f, -0.03f), new Vector3(w + 0.08f, 0.05f, 0.05f));
        Part(t, "FrameBottom", box, darkWood, new Vector3(0f, cy - h * 0.5f, -0.03f), new Vector3(w + 0.08f, 0.05f, 0.05f));
        Part(t, "FrameLeft", box, darkWood, new Vector3(-w * 0.5f, cy, -0.03f), new Vector3(0.05f, h, 0.05f));
        Part(t, "FrameRight", box, darkWood, new Vector3(w * 0.5f, cy, -0.03f), new Vector3(0.05f, h, 0.05f));
        Part(t, "Header", box, toolYellow, new Vector3(0f, cy + h * 0.5f - 0.07f, -0.032f), new Vector3(w - 0.1f, 0.06f, 0.004f));
        // Lỗ pegboard (thưa)
        for (float x = -0.65f; x <= 0.66f; x += 0.13f)
            for (float y = cy - 0.48f; y <= cy + 0.4f; y += 0.13f)
                Part(t, "Hole", box, hole, new Vector3(x, y, -0.031f), new Vector3(0.014f, 0.014f, 0.002f));

        // Viền bóng dụng cụ (chỗ treo trống thì vẫn thấy hình dụng cụ)
        void Shadow(float x, float yGrip, float handleLen, float headW, float headH)
        {
            Part(t, "ShadowHandle", box, shadowPaint, new Vector3(x, yGrip + handleLen * 0.5f, -0.032f), new Vector3(0.05f, handleLen, 0.003f));
            Part(t, "ShadowHead", box, shadowPaint, new Vector3(x, yGrip + handleLen, -0.032f), new Vector3(headW, headH, 0.003f));
        }
        Shadow(-0.4f, 1.0f, 0.38f, 0.22f, 0.08f);   // búa
        Shadow(0.2f, 0.92f, 0.78f, 0.36f, 0.16f);   // búa tạ
        // Móc
        foreach (Vector3 p in new[] { new Vector3(-0.4f, 1.36f, 0f), new Vector3(0.2f, 1.6f, 0f) })
        {
            Part(t, "Hook", prism, metal, p + new Vector3(-0.06f, 0f, -0.06f), new Vector3(0.015f, 0.08f, 0.015f), new Vector3(90f, 0f, 0f));
            Part(t, "Hook", prism, metal, p + new Vector3(0.06f, 0f, -0.06f), new Vector3(0.015f, 0.08f, 0.015f), new Vector3(90f, 0f, 0f));
        }

        // Tư thế dụng cụ (gốc dụng cụ = tay cầm, model hướng +Y; mặt trước của dụng cụ quay ra phòng)
        void Slot(string n, Vector3 pos, Vector3 euler)
        {
            var s = new GameObject(n).transform;
            s.SetParent(t, false);
            s.localPosition = pos;
            s.localRotation = Quaternion.Euler(euler);
        }
        Slot("Slot_Hammer", new Vector3(-0.4f, 1.0f, -0.08f), new Vector3(0f, 90f, 0f));
        Slot("Slot_Sledgehammer", new Vector3(0.2f, 0.92f, -0.11f), new Vector3(0f, 90f, 0f));
        Slot("Slot_Mop", new Vector3(1.0f, 0.03f, -0.3f), new Vector3(6f, 0f, 0f)); // dựng dựa tường cạnh giá
        ShiftChildren(t, -0.05f); // nhô ra trước nẹp ngang / ốp chân tường (sâu ~0.045)

        var col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, cy, -0.08f);
        col.size = new Vector3(w + 0.08f, h + 0.05f, 0.06f);
        Save(root, "ToolRack");
    }

    public const string BreakableWallFbx = "Assets/Models/Props/BreakableWall.fbx";

    /// <summary>
    /// Dùng model Blender (Wall_Damage0/1/2 + Wall_Chunks) nếu có. Model xuất với mặt nứt hướng +Z,
    /// prefab quy ước mặt nứt hướng -Z (phía người chơi đi tới) nên xoay 180 độ.
    /// </summary>
    private static bool TryBuildWallFromFbx(GameObject root)
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(BreakableWallFbx);
        if (fbx == null) return false;

        if (AssetImporter.GetAtPath(BreakableWallFbx) is ModelImporter imp && !imp.isReadable)
        {
            imp.isReadable = true; // mảnh vỡ cần đọc mesh để tính collider
            imp.SaveAndReimport();
        }

        var model = (GameObject)PrefabUtility.InstantiatePrefab(fbx, previewScene);
        model.name = "Model";
        model.transform.SetParent(root.transform, false);
        model.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
        foreach (Transform t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = root.layer;
        foreach (Collider c in model.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);

        var stages = new List<GameObject>();
        foreach (string n in new[] { "Wall_Damage0", "Wall_Damage1", "Wall_Damage2" })
        {
            Transform s = model.transform.Find(n);
            if (s != null) stages.Add(s.gameObject);
        }
        Transform cracked = model.transform.Find("Wall_Cracked");
        if (stages.Count == 0 && cracked != null) stages.Add(cracked.gameObject);
        else if (cracked != null) cracked.gameObject.SetActive(false); // trùng với Damage1
        for (int i = 0; i < stages.Count; i++) stages[i].SetActive(i == 0);

        Transform chunks = model.transform.Find("Wall_Chunks");
        if (chunks != null) chunks.gameObject.SetActive(false);

        var col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 1.25f, 0f);
        col.size = new Vector3(2f, 2.5f, 0.15f);

        var wall = root.AddComponent<BreakableWall>();
        var so = new SerializedObject(wall);
        SerializedProperty arr = so.FindProperty("damageStages");
        arr.arraySize = stages.Count;
        for (int i = 0; i < stages.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = stages[i];
        so.FindProperty("prefabChunks").objectReferenceValue = chunks;
        if (stages.Count > 0) so.FindProperty("sourceRenderer").objectReferenceValue = stages[0].GetComponent<Renderer>();
        so.ApplyModifiedPropertiesWithoutUndo();

        Save(root, "BreakableWall");
        return true;
    }

    // Cửa sổ hỏng BỊ BÍT VÁN: cạy 3 tấm ván bằng búa (WindowBoard) -> lộ kính vỡ -> cầm tấm kính nhấn E -> kính mới.
    // Quy ước: gốc ở mặt tường (z = 0), +Z hướng VÀO tường; mọi chi tiết ở z < 0 (nhô ra trước mặt tường).
    private static void CreateBrokenWindow()
    {
        GameObject root = NewRoot("BrokenWindow", layerInteractable);
        const float w = 1.0f, h = 1.2f;

        var col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0f, -0.05f);
        col.size = new Vector3(w + 0.2f, h + 0.2f, 0.1f);

        // Trời đêm phía sau + khung + song cửa
        Part(root.transform, "NightSky", box, nightSky, new Vector3(0f, 0f, -0.004f), new Vector3(w, h, 0.004f));
        Part(root.transform, "CasingTop", box, darkWood, new Vector3(0f, h * 0.5f + 0.04f, -0.02f), new Vector3(w + 0.24f, 0.09f, 0.035f));
        Part(root.transform, "CasingBottom", box, darkWood, new Vector3(0f, -h * 0.5f - 0.04f, -0.02f), new Vector3(w + 0.24f, 0.09f, 0.035f));
        Part(root.transform, "CasingLeft", box, darkWood, new Vector3(-w * 0.5f - 0.06f, 0f, -0.02f), new Vector3(0.09f, h + 0.08f, 0.035f));
        Part(root.transform, "CasingRight", box, darkWood, new Vector3(w * 0.5f + 0.06f, 0f, -0.02f), new Vector3(0.09f, h + 0.08f, 0.035f));
        Part(root.transform, "MuntinV", box, darkWood, new Vector3(0f, 0f, -0.03f), new Vector3(0.04f, h, 0.03f));
        Part(root.transform, "MuntinH", box, darkWood, new Vector3(0f, 0.05f, -0.03f), new Vector3(w, 0.04f, 0.03f));
        Part(root.transform, "Sill", box, darkWood, new Vector3(0f, -h * 0.5f - 0.1f, -0.08f), new Vector3(w + 0.3f, 0.05f, 0.16f));

        // Kính vỡ: mảnh nhọn còn kẹt ở góc từng ô + mảnh rơi trên bậu
        var broken = new GameObject("BrokenVisual").transform;
        broken.SetParent(root.transform, false);
        var rnd = new System.Random(5);
        float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
        Vector2[] paneCenters = { new Vector2(-0.25f, 0.33f), new Vector2(0.25f, 0.33f), new Vector2(-0.25f, -0.27f), new Vector2(0.25f, -0.27f) };
        foreach (Vector2 pc in paneCenters)
        {
            for (int i = 0; i < 3; i++)
            {
                Vector2 corner = pc + new Vector2((i % 2 == 0 ? -1f : 1f) * 0.18f, (i < 2 ? 1f : -1f) * 0.2f);
                Part(broken, "Shard", box, glass, new Vector3(corner.x, corner.y, -0.032f),
                    new Vector3(R(0.08f, 0.18f), R(0.12f, 0.25f), 0.006f), new Vector3(0f, 0f, R(20f, 70f) * (i % 2 == 0 ? 1f : -1f)));
            }
        }
        for (int i = 0; i < 4; i++)
            Part(broken, "FallenShard", box, glass, new Vector3(R(-0.4f, 0.4f), -h * 0.5f - 0.07f, R(-0.14f, -0.03f)),
                new Vector3(R(0.04f, 0.09f), 0.004f, R(0.04f, 0.08f)), new Vector3(0f, R(0f, 180f), 0f));

        // Ván đóng bít: mỗi tấm cạy riêng bằng búa
        var boardsRoot = new GameObject("Boards").transform;
        boardsRoot.SetParent(root.transform, false);
        var boards = new List<WindowBoard>();
        float[] ys = { 0.35f, 0f, -0.36f };
        float[] tilts = { 7f, -5f, 4f };
        for (int i = 0; i < ys.Length; i++)
        {
            var b = new GameObject("Board" + i);
            b.layer = layerHitable; // búa đánh trúng
            b.transform.SetParent(boardsRoot, false);
            b.transform.localPosition = new Vector3(0f, ys[i], -0.085f);
            b.transform.localRotation = Quaternion.Euler(0f, 0f, tilts[i]);
            Part(b.transform, "Plank", box, wood, Vector3.zero, new Vector3(w + 0.32f, 0.17f, 0.03f));
            Part(b.transform, "Grain", box, darkWood, new Vector3(0.1f, 0.03f, -0.0152f), new Vector3(0.7f, 0.008f, 0.001f));
            foreach (float x in new[] { -(w * 0.5f + 0.06f), w * 0.5f + 0.06f })
            {
                Part(b.transform, "Nail", prism, metal, new Vector3(x, 0.04f, -0.017f), new Vector3(0.022f, 0.004f, 0.022f), new Vector3(90f, 0f, 0f));
                Part(b.transform, "Nail", prism, metal, new Vector3(x, -0.04f, -0.017f), new Vector3(0.022f, 0.004f, 0.022f), new Vector3(90f, 0f, 0f));
            }
            var bc = b.AddComponent<BoxCollider>();
            bc.size = new Vector3(w + 0.32f, 0.17f, 0.04f);
            boards.Add(b.AddComponent<WindowBoard>());
        }

        // Kính mới: 4 ô kính sạch + vệt phản chiếu
        var repaired = new GameObject("RepairedVisual").transform;
        repaired.SetParent(root.transform, false);
        foreach (Vector2 pc in paneCenters)
        {
            Part(repaired, "Pane", box, glass, new Vector3(pc.x, pc.y, -0.03f), new Vector3(0.47f, pc.y > 0f ? 0.5f : 0.54f, 0.006f));
            Part(repaired, "Glint", box, glass, new Vector3(pc.x - 0.08f, pc.y + 0.05f, -0.035f), new Vector3(0.03f, 0.22f, 0.002f), new Vector3(0f, 0f, 30f));
        }
        repaired.gameObject.SetActive(false);

        var rep = root.AddComponent<Repairable>();
        var so = new SerializedObject(rep);
        so.FindProperty("requiredItemId").stringValue = "glass_pane";
        so.FindProperty("materialName").stringValue = "a glass pane";
        so.FindProperty("brokenVisual").objectReferenceValue = broken.gameObject;
        so.FindProperty("repairedVisual").objectReferenceValue = repaired.gameObject;
        SerializedProperty arr = so.FindProperty("boards");
        arr.arraySize = boards.Count;
        for (int i = 0; i < boards.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = boards[i];
        so.ApplyModifiedPropertiesWithoutUndo();

        // Nhô ra trước lớp ốp chân tường / nẹp ngang để không bị che; ô khung gỗ nối về mặt tường
        ShiftChildren(root.transform, -0.05f);
        col.center = new Vector3(0f, 0f, -0.1f);
        Part(root.transform, "JambTop", box, darkWood, new Vector3(0f, h * 0.5f + 0.04f, -0.025f), new Vector3(w + 0.24f, 0.09f, 0.05f));
        Part(root.transform, "JambBottom", box, darkWood, new Vector3(0f, -h * 0.5f - 0.04f, -0.025f), new Vector3(w + 0.24f, 0.09f, 0.05f));
        Part(root.transform, "JambLeft", box, darkWood, new Vector3(-w * 0.5f - 0.06f, 0f, -0.025f), new Vector3(0.09f, h + 0.08f, 0.05f));
        Part(root.transform, "JambRight", box, darkWood, new Vector3(w * 0.5f + 0.06f, 0f, -0.025f), new Vector3(0.09f, h + 0.08f, 0.05f));
        Save(root, "BrokenWindow");
    }

    // =====================================================================
    // HELPERS - OBJECT
    // =====================================================================

    /// <summary>Dời mọi object con trực tiếp theo trục Z local.</summary>
    private static void ShiftChildren(Transform root, float dz)
    {
        foreach (Transform t in root) t.localPosition += new Vector3(0f, 0f, dz);
    }

    private static GameObject NewRoot(string name, int layer)
    {
        var go = new GameObject(name);
        SceneManager.MoveGameObjectToScene(go, previewScene);
        go.layer = layer;
        return go;
    }

    private static GameObject NewPickable(string name, string itemId, string prompt, float mass, out Transform model)
    {
        GameObject root = NewRoot(name, layerInteractable);

        var rb = root.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

        var item = root.AddComponent<PickableItem>();
        item.itemId = itemId;
        item.promptMessage = prompt;
        item.icon = IconFactory.ItemIcon(itemId); // icon trong ô túi đồ

        model = new GameObject("Model").transform;
        model.SetParent(root.transform, false);
        return root;
    }

    /// <summary>
    /// Collider đúng hình dạng dụng cụ cán dài: capsule cho cán + box cho đầu (thay hộp bao trùm),
    /// để rơi xuống thì đổ ngã, lăn tự nhiên; khối lượng dồn về phía đầu nặng.
    /// </summary>
    private static void ToolColliders(GameObject root, float handleBottom, float handleTop, float handleRadius,
        Vector3 headCenter, Vector3 headSize, Vector3? extraCenter = null, Vector3? extraSize = null)
    {
        foreach (Collider c in root.GetComponents<Collider>()) Object.DestroyImmediate(c);
        var handle = root.AddComponent<CapsuleCollider>();
        handle.direction = 1; // trục Y
        handle.radius = handleRadius;
        handle.height = handleTop - handleBottom;
        handle.center = new Vector3(0f, (handleTop + handleBottom) * 0.5f, 0f);
        var head = root.AddComponent<BoxCollider>();
        head.center = headCenter;
        head.size = headSize;
        if (extraCenter.HasValue && extraSize.HasValue)
        {
            var extra = root.AddComponent<BoxCollider>();
            extra.center = extraCenter.Value;
            extra.size = extraSize.Value;
        }
        if (root.TryGetComponent(out Rigidbody rb))
        {
            rb.automaticCenterOfMass = true;
            rb.angularDamping = 0.3f;
        }
    }

    /// <summary>Tư thế cầm (so với HoldArea gần tay) để món đồ luôn trọn trong tầm nhìn.</summary>
    private static void HoldPose(GameObject root, Vector3 offset, Vector3 euler)
    {
        if (!root.TryGetComponent(out PickableItem item)) return;
        item.holdOffset = offset;
        item.holdEuler = euler;
    }

    private static void SetupTool(UsableItem tool, Transform model, float range, float cooldown, float swingAngle, float swingTime)
    {
        FitCollider(tool.gameObject);

        tool.useRange = range;
        tool.hitLayer = (1 << 0) | (1 << layerHitable); // Default + Hitable

        var so = new SerializedObject(tool);
        so.FindProperty("cooldown").floatValue = cooldown;
        so.FindProperty("swingPivot").objectReferenceValue = model;
        so.FindProperty("swingEuler").vector3Value = new Vector3(swingAngle, 0f, 0f);
        so.FindProperty("swingTime").floatValue = swingTime;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static Transform Part(Transform parent, string name, Mesh mesh, Material mat,
        Vector3 pos, Vector3 scale, Vector3 euler = default)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.layer = parent.gameObject.layer;
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = scale;

        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = mat;
        return go.transform;
    }

    /// <summary>Tạo/cập nhật BoxCollider bao quanh toàn bộ model (root đặt ở gốc toạ độ).</summary>
    private static BoxCollider FitCollider(GameObject root)
    {
        root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        Renderer[] rs = root.GetComponentsInChildren<Renderer>();
        Bounds b = rs.Length > 0 ? rs[0].bounds : new Bounds(Vector3.zero, Vector3.one * 0.1f);
        for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);

        if (!root.TryGetComponent(out BoxCollider col)) col = root.AddComponent<BoxCollider>();
        col.center = b.center;
        col.size = b.size;
        return col;
    }

    private static GameObject Save(GameObject root, string fileName)
    {
        string path = $"{PrefabDir}/{fileName}.prefab";
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static void SetFloat(Object o, string field, float v)
    {
        var so = new SerializedObject(o);
        so.FindProperty(field).floatValue = v;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void SetBool(Object o, string field, bool v)
    {
        var so = new SerializedObject(o);
        so.FindProperty(field).boolValue = v;
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static int Layer(string name)
    {
        int l = LayerMask.NameToLayer(name);
        if (l == -1)
        {
            Debug.LogWarning($"[PropGenerator] Không có layer \"{name}\", dùng Default.");
            return 0;
        }
        return l;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    // =====================================================================
    // HELPERS - MATERIAL
    // =====================================================================

    private static Material Mat(string name, Color color, float smoothness, float metallic = 0f,
        bool transparent = false, Color? emission = null)
    {
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool isNew = m == null;

        if (isNew)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            m = new Material(shader);
        }

        m.SetColor("_BaseColor", color);
        m.SetColor("_Color", color);
        m.SetFloat("_Smoothness", smoothness);
        m.SetFloat("_Glossiness", smoothness);
        m.SetFloat("_Metallic", metallic);

        if (transparent)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            m.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
            m.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
        }

        if (emission.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission.Value);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }

        if (isNew) AssetDatabase.CreateAsset(m, path);
        else EditorUtility.SetDirty(m);
        return m;
    }

    // =====================================================================
    // HELPERS - MESH (flat shading: mỗi mặt có đỉnh riêng)
    // =====================================================================

    private static Mesh GetOrCreateMesh(string name, System.Func<Mesh> build)
    {
        string path = $"{MeshDir}/{name}.asset";
        var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (existing != null) return existing;

        Mesh mesh = build();
        mesh.name = name;
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    private class MeshBuilder
    {
        public readonly List<Vector3> v = new List<Vector3>();
        public readonly List<Vector3> n = new List<Vector3>();
        public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<int> t = new List<int>();

        // Tự đảo chiều tam giác nếu cần để mặt luôn hướng ra ngoài theo normal
        public void Tri(Vector3 a, Vector3 b, Vector3 c, Vector3 normal)
        {
            if (Vector3.Dot(Vector3.Cross(b - a, c - a), normal) < 0f) (b, c) = (c, b);
            int i = v.Count;
            v.Add(a); v.Add(b); v.Add(c);
            n.Add(normal); n.Add(normal); n.Add(normal);
            uv.Add(new Vector2(a.x + a.z, a.y)); uv.Add(new Vector2(b.x + b.z, b.y)); uv.Add(new Vector2(c.x + c.z, c.y));
            t.Add(i); t.Add(i + 1); t.Add(i + 2);
        }

        public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
        {
            Tri(a, b, c, normal);
            Tri(a, c, d, normal);
        }

        public Mesh ToMesh()
        {
            var m = new Mesh();
            m.SetVertices(v);
            m.SetNormals(n);
            m.SetUVs(0, uv);
            m.SetTriangles(t, 0);
            m.RecalculateBounds();
            m.RecalculateTangents();
            return m;
        }
    }

    // Khối hộp 1x1x1 tâm ở gốc
    private static Mesh BuildBox()
    {
        var mb = new MeshBuilder();
        Vector3[] dirs = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };
        foreach (Vector3 d in dirs)
        {
            Vector3 u = Mathf.Abs(d.y) > 0.5f ? Vector3.right : Vector3.up;
            Vector3 w = Vector3.Cross(d, u);
            Vector3 c = d * 0.5f;
            u *= 0.5f; w *= 0.5f;
            mb.Quad(c - u - w, c - u + w, c + u + w, c + u - w, d);
        }
        return mb.ToMesh();
    }

    // Lăng trụ N cạnh, trục Y, cao 1 (y từ -0.5 tới 0.5), đường kính 1
    private static Mesh BuildPrism(int sides)
    {
        var mb = new MeshBuilder();
        var ring = new Vector3[sides];
        for (int i = 0; i < sides; i++)
        {
            float a = i * Mathf.PI * 2f / sides;
            ring[i] = new Vector3(Mathf.Cos(a) * 0.5f, 0f, Mathf.Sin(a) * 0.5f);
        }

        Vector3 top = Vector3.up * 0.5f, bottom = Vector3.down * 0.5f;
        for (int i = 0; i < sides; i++)
        {
            Vector3 p = ring[i], q = ring[(i + 1) % sides];
            Vector3 normal = ((p + q) * 0.5f).normalized;
            mb.Quad(p + bottom, q + bottom, q + top, p + top, normal);
            mb.Tri(top, p + top, q + top, Vector3.up);
            mb.Tri(bottom, q + bottom, p + bottom, Vector3.down);
        }
        return mb.ToMesh();
    }
}
