using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

/// <summary>
/// Sinh model low poly (cùng phong cách PropGenerator: ghép từ LP_Box / LP_Prism6) cho:
///   - Vật cản / đồ đạc:  Assets/Prefabs/Obstacles
///   - Cầu dao điện:      Assets/Prefabs/Power/FuseBox.prefab
///   - Baker Cat:         Assets/Prefabs/Monsters/BakerCat.prefab
/// Menu: Tools > Horsing Around > Generate Level Props.
/// Chạy lại được: prefab bị ghi đè nhưng giữ GUID nên phòng / scene đang dùng không mất liên kết.
/// </summary>
public static class LevelPropsGenerator
{
    private const string MeshDir = "Assets/Art/Lowpoly/Meshes";
    private const string MatDir = "Assets/Art/Lowpoly/Materials";
    public const string ObstacleDir = "Assets/Prefabs/Obstacles";
    public const string PowerDir = "Assets/Prefabs/Power";
    public const string MonsterDir = "Assets/Prefabs/Monsters";
    public const string FuseBoxPath = PowerDir + "/FuseBox.prefab";
    public const string BakerCatPath = MonsterDir + "/BakerCat.prefab";
    public const string LightSwitchPath = PowerDir + "/LightSwitch.prefab";
    public const string BatteryPath = PowerDir + "/Battery.prefab";
    public const string ShadePath = MonsterDir + "/Shade.prefab";
    public const string BlindWorkerPath = MonsterDir + "/BlindWorker.prefab";
    public const string FloorSharkPath = MonsterDir + "/FloorShark.prefab";
    public const string HidingDir = "Assets/Prefabs/Hiding";
    public const string WardrobePath = HidingDir + "/Wardrobe.prefab";

    private static Mesh box, prism;
    private static Material wood, darkWood, metal, rubber, plaster, drywall;
    private static Material darkMetal, cardboard, tape, fabric, fabricDark, hazard, black, lamp;
    private static Material catOrange, catDark, catCream, chefWhite, eye;
    private static Material indicator, batteryBody, copper, batteryGlow, shadow, shadeEye;
    private static Scene previewScene;

    [MenuItem("Tools/Horsing Around/Generate Level Props (Obstacles, FuseBox, Cat)")]
    private static void Menu()
    {
        if (GenerateAll())
            EditorUtility.DisplayDialog("Level Props", "Đã tạo vật cản, cầu dao và Baker Cat.", "OK");
    }

    public static bool GenerateAll()
    {
        if (!LoadShared()) return false;
        MonsterModelSetup.Prepare(); // import setting + Animator Controller cho model quái thật (nếu có)

        EnsureFolder(ObstacleDir);
        EnsureFolder(PowerDir);
        EnsureFolder(MonsterDir);
        EnsureFolder(HidingDir);

        previewScene = EditorSceneManager.NewPreviewScene();
        try
        {
            CreateObstacles();
            CreateFuseBox();
            CreateBakerCat();
            CreateLightSwitch();
            CreateBattery();
            CreateShade();
            CreateWardrobe();
            CreateBlindWorker();
            CreateFloorShark();
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(previewScene);
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[LevelPropsGenerator] Đã tạo vật cản, cầu dao và Baker Cat.");
        return true;
    }

    /// <summary>Đảm bảo prefab cầu dao tồn tại (RoomModuleBuilder cần khi dựng phòng cầu dao).</summary>
    public static GameObject EnsureFuseBox()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FuseBoxPath);
        if (prefab != null) return prefab;
        GenerateAll();
        return AssetDatabase.LoadAssetAtPath<GameObject>(FuseBoxPath);
    }

    private static bool LoadShared()
    {
        box = AssetDatabase.LoadAssetAtPath<Mesh>(MeshDir + "/LP_Box.asset");
        prism = AssetDatabase.LoadAssetAtPath<Mesh>(MeshDir + "/LP_Prism6.asset");
        if (box == null || prism == null)
        {
            Debug.LogError("[LevelPropsGenerator] Thiếu LP_Box / LP_Prism6. Chạy Tools > Horsing Around > Generate Lowpoly Props trước.");
            return false;
        }

        wood = Load("LP_Wood");
        darkWood = Load("LP_DarkWood");
        metal = Load("LP_Metal");
        rubber = Load("LP_Rubber");
        plaster = Load("LP_Plaster");
        drywall = Load("LP_Drywall");

        darkMetal = Mat("LP_DarkMetal", new Color(0.18f, 0.2f, 0.22f), 0.45f, 0.7f);
        cardboard = Mat("LP_Cardboard", new Color(0.66f, 0.5f, 0.32f), 0.1f);
        tape = Mat("LP_Tape", new Color(0.78f, 0.7f, 0.5f), 0.4f);
        fabric = Mat("LP_Fabric", new Color(0.36f, 0.22f, 0.2f), 0.05f);
        fabricDark = Mat("LP_FabricDark", new Color(0.25f, 0.15f, 0.14f), 0.05f);
        hazard = Mat("LP_Hazard", new Color(0.95f, 0.75f, 0.1f), 0.3f);
        black = Mat("LP_Black", new Color(0.06f, 0.06f, 0.07f), 0.3f);
        lamp = Mat("LP_Lamp", new Color(1f, 0.2f, 0.1f), 0.8f, 0f, new Color(2f, 0.4f, 0.2f));
        catOrange = Mat("LP_CatOrange", new Color(0.9f, 0.5f, 0.18f), 0.1f);
        catDark = Mat("LP_CatDark", new Color(0.62f, 0.3f, 0.1f), 0.1f);
        catCream = Mat("LP_CatCream", new Color(0.97f, 0.88f, 0.72f), 0.1f);
        chefWhite = Mat("LP_ChefWhite", new Color(0.97f, 0.97f, 0.95f), 0.15f);
        eye = Mat("LP_CatEye", new Color(0.55f, 0.9f, 0.4f), 0.9f, 0f, new Color(1.5f, 2.5f, 1.2f));
        indicator = Mat("LP_Indicator", new Color(1f, 0.75f, 0.25f), 0.6f, 0f, new Color(2.5f, 1.8f, 0.6f));
        batteryBody = Mat("LP_BatteryBody", new Color(0.12f, 0.12f, 0.14f), 0.5f, 0.2f);
        copper = Mat("LP_Copper", new Color(0.85f, 0.55f, 0.25f), 0.7f, 0.9f);
        batteryGlow = Mat("LP_BatteryGlow", new Color(0.4f, 1f, 0.45f), 0.6f, 0f, new Color(0.8f, 2.6f, 0.9f));
        shadow = Mat("LP_Shadow", new Color(0.015f, 0.015f, 0.02f), 0f);
        shadeEye = Mat("LP_ShadeEye", Color.white, 0.9f, 0f, new Color(4f, 4f, 4.5f));

        // Thiếu material của PropGenerator thì dùng tạm material mới
        wood ??= Mat("LP_Wood", new Color(0.55f, 0.36f, 0.2f), 0.2f);
        darkWood ??= Mat("LP_DarkWood", new Color(0.28f, 0.18f, 0.11f), 0.15f);
        metal ??= Mat("LP_Metal", new Color(0.42f, 0.44f, 0.47f), 0.55f, 0.8f);
        rubber ??= Mat("LP_Rubber", new Color(0.62f, 0.12f, 0.1f), 0.3f);
        plaster ??= Mat("LP_Plaster", new Color(0.72f, 0.69f, 0.62f), 0.05f);
        drywall ??= Mat("LP_Drywall", new Color(0.86f, 0.85f, 0.8f), 0.05f);
        return true;
    }

    // =====================================================================
    // VẬT CẢN (gốc ở giữa đáy, đặt thẳng xuống sàn; layer Default -> được tính vào NavMesh)
    // =====================================================================

    private static void CreateObstacles()
    {
        // Thùng gỗ
        Save(ObstacleDir + "/Crate.prefab", Crate("Crate", 0.8f));

        // Chồng thùng gỗ
        {
            GameObject root = Root("CrateStack");
            GameObject a = Crate("A", 0.8f);
            a.transform.SetParent(root.transform, false);
            GameObject b = Crate("B", 0.6f);
            b.transform.SetParent(root.transform, false);
            b.transform.localPosition = new Vector3(0.05f, 0.8f, -0.03f);
            b.transform.localRotation = Quaternion.Euler(0f, 17f, 0f);
            StripColliders(root);
            FitCollider(root);
            Save(ObstacleDir + "/CrateStack.prefab", root);
        }

        // Thùng các-tông
        {
            GameObject root = Root("CardboardBoxes");
            CardboardBox(root.transform, new Vector3(0f, 0f, 0f), new Vector3(0.55f, 0.42f, 0.5f), 0f);
            CardboardBox(root.transform, new Vector3(0.02f, 0.42f, 0.01f), new Vector3(0.45f, 0.35f, 0.4f), 12f);
            CardboardBox(root.transform, new Vector3(0.52f, 0f, 0.05f), new Vector3(0.42f, 0.3f, 0.42f), -20f);
            FitCollider(root);
            Save(ObstacleDir + "/CardboardBoxes.prefab", root);
        }

        // Sofa cũ (lưng tựa ở +Z)
        {
            GameObject root = Root("OldSofa");
            Part(root.transform, "Base", box, fabric, new Vector3(0f, 0.25f, 0f), new Vector3(1.8f, 0.3f, 0.85f));
            Part(root.transform, "SeatL", box, fabricDark, new Vector3(-0.42f, 0.44f, -0.05f), new Vector3(0.8f, 0.1f, 0.7f), new Vector3(0f, 0f, 2f));
            Part(root.transform, "SeatR", box, fabric, new Vector3(0.42f, 0.43f, -0.05f), new Vector3(0.8f, 0.1f, 0.7f), new Vector3(0f, 0f, -3f));
            Part(root.transform, "Back", box, fabric, new Vector3(0f, 0.7f, 0.33f), new Vector3(1.8f, 0.6f, 0.2f), new Vector3(-8f, 0f, 0f));
            Part(root.transform, "ArmL", box, fabricDark, new Vector3(-0.9f, 0.45f, 0f), new Vector3(0.2f, 0.45f, 0.85f));
            Part(root.transform, "ArmR", box, fabricDark, new Vector3(0.9f, 0.45f, 0f), new Vector3(0.2f, 0.45f, 0.85f));
            Part(root.transform, "Rip", box, plaster, new Vector3(0.3f, 0.75f, 0.22f), new Vector3(0.25f, 0.12f, 0.01f), new Vector3(-8f, 0f, 20f));
            for (int i = 0; i < 4; i++)
                Part(root.transform, "Leg" + i, prism, darkWood, new Vector3(i < 2 ? -0.8f : 0.8f, 0.05f, i % 2 == 0 ? -0.35f : 0.35f), new Vector3(0.07f, 0.1f, 0.07f));
            FitCollider(root);
            Save(ObstacleDir + "/OldSofa.prefab", root);
        }

        // Tủ gỗ (lưng ở +Z, đặt sát tường)
        {
            GameObject root = Root("Cabinet");
            Part(root.transform, "Body", box, darkWood, new Vector3(0f, 0.9f, 0f), new Vector3(1f, 1.8f, 0.5f));
            Part(root.transform, "DoorL", box, wood, new Vector3(-0.245f, 0.95f, -0.255f), new Vector3(0.47f, 1.5f, 0.02f));
            Part(root.transform, "DoorR", box, wood, new Vector3(0.245f, 0.95f, -0.255f), new Vector3(0.47f, 1.5f, 0.02f), new Vector3(0f, -6f, 0f));
            Part(root.transform, "Drawer", box, wood, new Vector3(0f, 0.1f, -0.255f), new Vector3(0.95f, 0.14f, 0.02f));
            Part(root.transform, "HandleL", box, metal, new Vector3(-0.05f, 0.95f, -0.275f), new Vector3(0.02f, 0.12f, 0.02f));
            Part(root.transform, "HandleR", box, metal, new Vector3(0.05f, 0.95f, -0.275f), new Vector3(0.02f, 0.12f, 0.02f));
            FitCollider(root);
            Save(ObstacleDir + "/Cabinet.prefab", root);
        }

        // Bàn
        {
            GameObject root = Root("Table");
            Part(root.transform, "Top", box, wood, new Vector3(0f, 0.75f, 0f), new Vector3(1.4f, 0.06f, 0.8f));
            for (int i = 0; i < 4; i++)
                Part(root.transform, "Leg" + i, box, darkWood, new Vector3(i < 2 ? -0.62f : 0.62f, 0.36f, i % 2 == 0 ? -0.32f : 0.32f), new Vector3(0.07f, 0.72f, 0.07f));
            Part(root.transform, "Junk", box, cardboard, new Vector3(0.3f, 0.86f, 0.1f), new Vector3(0.3f, 0.16f, 0.25f), new Vector3(0f, 25f, 0f));
            FitCollider(root);
            Save(ObstacleDir + "/Table.prefab", root);
        }

        // Ghế
        {
            GameObject root = Root("Chair");
            Transform c = new GameObject("Chair").transform;
            c.SetParent(root.transform, false);
            Part(c, "Seat", box, wood, new Vector3(0f, 0.45f, 0f), new Vector3(0.45f, 0.05f, 0.45f));
            Part(c, "Back", box, wood, new Vector3(0f, 0.75f, 0.2f), new Vector3(0.45f, 0.5f, 0.05f));
            for (int i = 0; i < 4; i++)
                Part(c, "Leg" + i, box, darkWood, new Vector3(i < 2 ? -0.19f : 0.19f, 0.22f, i % 2 == 0 ? -0.19f : 0.19f), new Vector3(0.04f, 0.44f, 0.04f));
            FitCollider(root);
            Save(ObstacleDir + "/Chair.prefab", root);
        }

        // Kệ (lưng ở +Z)
        {
            GameObject root = Root("Shelf");
            Part(root.transform, "SideL", box, darkWood, new Vector3(-0.58f, 0.95f, 0f), new Vector3(0.04f, 1.9f, 0.4f));
            Part(root.transform, "SideR", box, darkWood, new Vector3(0.58f, 0.95f, 0f), new Vector3(0.04f, 1.9f, 0.4f));
            Part(root.transform, "Back", box, darkWood, new Vector3(0f, 0.95f, 0.19f), new Vector3(1.2f, 1.9f, 0.02f));
            for (int i = 0; i < 4; i++)
                Part(root.transform, "Board" + i, box, wood, new Vector3(0f, 0.1f + i * 0.58f, 0f), new Vector3(1.12f, 0.03f, 0.38f));
            Part(root.transform, "Item0", box, cardboard, new Vector3(-0.3f, 0.27f, 0f), new Vector3(0.35f, 0.3f, 0.3f));
            Part(root.transform, "Item1", prism, metal, new Vector3(0.25f, 0.82f, 0f), new Vector3(0.2f, 0.3f, 0.2f));
            Part(root.transform, "Item2", box, plaster, new Vector3(0.1f, 1.38f, 0f), new Vector3(0.5f, 0.06f, 0.3f), new Vector3(0f, 0f, 8f));
            FitCollider(root);
            Save(ObstacleDir + "/Shelf.prefab", root);
        }

        // Đống xà bần
        {
            GameObject root = Root("DebrisPile");
            var rnd = new System.Random(7);
            for (int i = 0; i < 9; i++)
            {
                float s = 0.15f + (float)rnd.NextDouble() * 0.25f;
                var pos = new Vector3(((float)rnd.NextDouble() - 0.5f) * 0.9f, s * 0.4f, ((float)rnd.NextDouble() - 0.5f) * 0.7f);
                var rot = new Vector3((float)rnd.NextDouble() * 40f, (float)rnd.NextDouble() * 360f, (float)rnd.NextDouble() * 40f);
                Part(root.transform, "Chunk" + i, box, i % 3 == 0 ? drywall : plaster, pos, new Vector3(s, s * 0.6f, s * 0.9f), rot);
            }
            Part(root.transform, "Plank", box, wood, new Vector3(0.1f, 0.18f, 0f), new Vector3(0.12f, 0.025f, 1f), new Vector3(10f, 30f, 0f));
            FitCollider(root);
            Save(ObstacleDir + "/DebrisPile.prefab", root);
        }
    }

    private static GameObject Crate(string name, float size)
    {
        GameObject root = Root(name);
        Part(root.transform, "Body", box, wood, new Vector3(0f, size * 0.5f, 0f), Vector3.one * size);
        float e = size * 0.1f;
        for (int i = 0; i < 4; i++)
        {
            float x = (i < 2 ? -1f : 1f) * (size * 0.5f - e * 0.4f);
            float z = (i % 2 == 0 ? -1f : 1f) * (size * 0.5f - e * 0.4f);
            Part(root.transform, "Edge" + i, box, darkWood, new Vector3(x, size * 0.5f, z), new Vector3(e, size * 1.01f, e));
        }
        Part(root.transform, "BandF", box, darkWood, new Vector3(0f, size * 0.5f, -size * 0.505f), new Vector3(size * 1.1f, e, 0.01f), new Vector3(0f, 0f, 35f));
        Part(root.transform, "BandB", box, darkWood, new Vector3(0f, size * 0.5f, size * 0.505f), new Vector3(size * 1.1f, e, 0.01f), new Vector3(0f, 0f, -35f));
        FitCollider(root);
        return root;
    }

    private static void CardboardBox(Transform parent, Vector3 bottom, Vector3 size, float yaw)
    {
        Transform t = new GameObject("Box").transform;
        t.SetParent(parent, false);
        t.localPosition = bottom;
        t.localRotation = Quaternion.Euler(0f, yaw, 0f);
        Part(t, "Body", box, cardboard, new Vector3(0f, size.y * 0.5f, 0f), size);
        Part(t, "Tape", box, tape, new Vector3(0f, size.y + 0.002f, 0f), new Vector3(0.06f, 0.005f, size.z * 1.01f));
    }

    // =====================================================================
    // CẦU DAO (gắn tường: gốc ở chân tường, +Z hướng VÀO tường, model nhô ra phía -Z)
    // =====================================================================

    private static void CreateFuseBox()
    {
        GameObject root = Root("FuseBox");
        root.layer = LayerMask.NameToLayer("Interactable");

        const float cy = 1.35f; // tâm tủ điện
        Part(root.transform, "Cabinet", box, darkMetal, new Vector3(0f, cy, -0.11f), new Vector3(0.6f, 0.8f, 0.22f));
        Part(root.transform, "Face", box, metal, new Vector3(0f, cy, -0.225f), new Vector3(0.54f, 0.72f, 0.012f));
        Part(root.transform, "Hazard", box, hazard, new Vector3(0f, cy + 0.31f, -0.233f), new Vector3(0.5f, 0.05f, 0.005f));
        for (int i = 0; i < 5; i++)
            Part(root.transform, "HazardStripe" + i, box, black, new Vector3(-0.2f + i * 0.1f, cy + 0.31f, -0.2365f), new Vector3(0.025f, 0.05f, 0.003f), new Vector3(0f, 0f, 35f));

        for (int i = 0; i < 6; i++)
        {
            Part(root.transform, "Breaker" + i, box, black, new Vector3(-0.2f + i * 0.08f, cy + 0.12f, -0.24f), new Vector3(0.05f, 0.1f, 0.03f));
            Part(root.transform, "BreakerTip" + i, box, i % 2 == 0 ? rubber : chefWhite, new Vector3(-0.2f + i * 0.08f, cy + 0.15f, -0.258f), new Vector3(0.02f, 0.03f, 0.012f));
        }

        // Cần gạt lớn: xoay quanh trục X tại điểm pivot
        Transform lever = new GameObject("Lever").transform;
        lever.SetParent(root.transform, false);
        lever.localPosition = new Vector3(0.12f, cy - 0.18f, -0.25f);
        Part(lever, "Hinge", prism, metal, Vector3.zero, new Vector3(0.06f, 0.08f, 0.06f), new Vector3(0f, 0f, 90f));
        Part(lever, "Arm", box, metal, new Vector3(0f, 0.09f, 0f), new Vector3(0.03f, 0.18f, 0.03f));
        Part(lever, "Grip", prism, rubber, new Vector3(0f, 0.19f, 0f), new Vector3(0.05f, 0.06f, 0.05f));

        Transform statusLamp = Part(root.transform, "StatusLamp", prism, lamp, new Vector3(-0.18f, cy - 0.2f, -0.235f), new Vector3(0.07f, 0.02f, 0.07f), new Vector3(90f, 0f, 0f));

        // Ống điện chạy lên trần
        Part(root.transform, "Conduit", prism, metal, new Vector3(0.2f, (cy + 0.4f + 3f) * 0.5f, -0.05f), new Vector3(0.05f, 3f - (cy + 0.4f), 0.05f));
        Part(root.transform, "Conduit2", prism, metal, new Vector3(-0.2f, (cy + 0.4f + 3f) * 0.5f, -0.05f), new Vector3(0.04f, 3f - (cy + 0.4f), 0.04f));

        var col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, cy, -0.13f);
        col.size = new Vector3(0.64f, 0.84f, 0.27f);

        var fuse = root.AddComponent<FuseBox>();
        var so = new SerializedObject(fuse);
        so.FindProperty("lever").objectReferenceValue = lever;
        so.FindProperty("statusLamp").objectReferenceValue = statusLamp.GetComponent<Renderer>();
        so.FindProperty("promptMessage").stringValue = "Fuse box";
        so.ApplyModifiedPropertiesWithoutUndo();

        Save(FuseBoxPath, root);
    }

    // =====================================================================
    // BAKER CAT (gốc ở sàn, nhìn về +Z)
    // =====================================================================

    private static void CreateBakerCat()
    {
        GameObject root = Root("BakerCat");

        // Model: có collider + CatPetInteractable, layer Interactable để nhấn E vuốt ve
        Transform model = new GameObject("Model").transform;
        model.SetParent(root.transform, false);
        model.gameObject.layer = LayerMask.NameToLayer("Interactable");

        Transform body = new GameObject("BodyRoot").transform;
        body.SetParent(model, false);

        Part(body, "Torso", box, catOrange, new Vector3(0f, 0.3f, 0f), new Vector3(0.26f, 0.22f, 0.5f));
        for (int i = 0; i < 3; i++)
            Part(body, "Stripe" + i, box, catDark, new Vector3(0f, 0.412f, -0.15f + i * 0.13f), new Vector3(0.2f, 0.01f, 0.045f));
        Part(body, "Chest", box, catCream, new Vector3(0f, 0.27f, 0.24f), new Vector3(0.18f, 0.16f, 0.04f));

        Part(body, "Head", box, catOrange, new Vector3(0f, 0.45f, 0.3f), new Vector3(0.23f, 0.2f, 0.2f));
        Part(body, "Muzzle", box, catCream, new Vector3(0f, 0.41f, 0.41f), new Vector3(0.12f, 0.07f, 0.04f));
        Part(body, "Nose", box, rubber, new Vector3(0f, 0.44f, 0.432f), new Vector3(0.03f, 0.02f, 0.01f));
        Part(body, "EarL", box, catOrange, new Vector3(-0.08f, 0.56f, 0.3f), new Vector3(0.07f, 0.07f, 0.03f), new Vector3(0f, 0f, 45f));
        Part(body, "EarR", box, catOrange, new Vector3(0.08f, 0.56f, 0.3f), new Vector3(0.07f, 0.07f, 0.03f), new Vector3(0f, 0f, 45f));
        Renderer eyeL = Part(body, "EyeL", box, eye, new Vector3(-0.055f, 0.47f, 0.402f), new Vector3(0.045f, 0.035f, 0.01f)).GetComponent<Renderer>();
        Renderer eyeR = Part(body, "EyeR", box, eye, new Vector3(0.055f, 0.47f, 0.402f), new Vector3(0.045f, 0.035f, 0.01f)).GetComponent<Renderer>();

        // Mũ đầu bếp
        Part(body, "HatBrim", prism, chefWhite, new Vector3(0f, 0.565f, 0.29f), new Vector3(0.17f, 0.03f, 0.17f));
        Part(body, "HatTop", prism, chefWhite, new Vector3(0f, 0.64f, 0.29f), new Vector3(0.2f, 0.13f, 0.2f));

        // Đuôi: xoay quanh gốc đuôi
        Transform tail = new GameObject("Tail").transform;
        tail.SetParent(body, false);
        tail.localPosition = new Vector3(0f, 0.36f, -0.24f);
        Part(tail, "TailMesh", box, catOrange, new Vector3(0f, 0.1f, -0.1f), new Vector3(0.05f, 0.05f, 0.3f), new Vector3(-40f, 0f, 0f));
        Part(tail, "TailTip", box, catDark, new Vector3(0f, 0.2f, -0.2f), new Vector3(0.055f, 0.055f, 0.08f), new Vector3(-40f, 0f, 0f));

        // Chân (2 chân trước dùng để nhào bột)
        var paws = new List<Transform>();
        for (int i = 0; i < 4; i++)
        {
            bool front = i < 2;
            Transform leg = Part(model, front ? "FrontLeg" + i : "BackLeg" + i, box, front ? catCream : catOrange,
                new Vector3(i % 2 == 0 ? -0.08f : 0.08f, 0.1f, front ? 0.17f : -0.17f), new Vector3(0.065f, 0.2f, 0.065f));
            if (front) paws.Add(leg);
        }

        var col = model.gameObject.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.36f, 0.05f);
        col.size = new Vector3(0.36f, 0.72f, 0.8f);
        var pet = model.gameObject.AddComponent<CatPetInteractable>();
        var petSo = new SerializedObject(pet);
        petSo.FindProperty("promptMessage").stringValue = "Pet the cat";
        petSo.ApplyModifiedPropertiesWithoutUndo();

        // Agent + AI
        var agent = root.AddComponent<NavMeshAgent>();
        agent.radius = 0.25f;
        agent.height = 0.6f;
        agent.baseOffset = 0f;
        agent.speed = 2.2f;
        agent.angularSpeed = 540f;
        agent.acceleration = 14f;
        agent.stoppingDistance = 0.3f;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;

        var audio = root.AddComponent<AudioSource>();
        audio.playOnAwake = false;
        audio.spatialBlend = 1f;
        audio.minDistance = 1f;
        audio.maxDistance = 25f;
        audio.rolloffMode = AudioRolloffMode.Linear;

        var cat = root.AddComponent<BakerCat>();
        var so = new SerializedObject(cat);
        SetArray(so.FindProperty("eyes"), eyeL, eyeR);
        so.FindProperty("body").objectReferenceValue = body;
        SetArray(so.FindProperty("frontPaws"), paws[0], paws[1]);
        so.FindProperty("tail").objectReferenceValue = tail;
        so.FindProperty("audioSource").objectReferenceValue = audio;
        KeepAudio<BakerCat>(BakerCatPath, so, "meowClip", "yowlClip", "purrClip", "kneadClip", "hissClip");
        UseRealCat(model, col, agent, so);
        so.ApplyModifiedPropertiesWithoutUndo();

        Save(BakerCatPath, root);
    }

    // =====================================================================
    // CÔNG TẮC ĐÈN (gắn tường: gốc ở mặt tường, +Z hướng vào tường)
    // =====================================================================

    private static void CreateLightSwitch()
    {
        GameObject root = Root("LightSwitch");
        root.layer = LayerMask.NameToLayer("Interactable");

        Part(root.transform, "Plate", box, drywall, new Vector3(0f, 0f, -0.006f), new Vector3(0.09f, 0.13f, 0.012f));
        Transform toggle = new GameObject("Toggle").transform;
        toggle.SetParent(root.transform, false);
        toggle.gameObject.layer = root.layer;
        toggle.localPosition = new Vector3(0f, 0f, -0.013f);
        Part(toggle, "Rocker", box, plaster, new Vector3(0f, 0f, -0.008f), new Vector3(0.03f, 0.055f, 0.016f));
        Transform ind = Part(root.transform, "Indicator", box, indicator, new Vector3(0f, -0.045f, -0.013f), new Vector3(0.012f, 0.012f, 0.004f));

        var col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0f, -0.04f);
        col.size = new Vector3(0.22f, 0.26f, 0.08f); // to hơn mô hình cho dễ nhắm

        var sw = root.AddComponent<LightSwitch>();
        var so = new SerializedObject(sw);
        so.FindProperty("toggle").objectReferenceValue = toggle;
        so.FindProperty("indicator").objectReferenceValue = ind.GetComponent<Renderer>();
        so.FindProperty("promptMessage").stringValue = "Light switch";
        so.ApplyModifiedPropertiesWithoutUndo();

        Save(LightSwitchPath, root);
    }

    // =====================================================================
    // PIN (gốc ở sàn; vạch xanh phát sáng để tìm được trong tối)
    // =====================================================================

    private static void CreateBattery()
    {
        GameObject root = Root("Battery");
        root.layer = LayerMask.NameToLayer("Interactable");

        Transform model = new GameObject("Model").transform;
        model.SetParent(root.transform, false);
        model.gameObject.layer = root.layer;
        Part(model, "Body", prism, batteryBody, new Vector3(0f, 0.06f, 0f), new Vector3(0.05f, 0.1f, 0.05f));
        Part(model, "Cap", prism, copper, new Vector3(0f, 0.115f, 0f), new Vector3(0.05f, 0.012f, 0.05f));
        Part(model, "Tip", prism, copper, new Vector3(0f, 0.126f, 0f), new Vector3(0.02f, 0.01f, 0.02f));
        Part(model, "Glow", prism, batteryGlow, new Vector3(0f, 0.06f, 0f), new Vector3(0.052f, 0.025f, 0.052f));

        var col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.08f, 0f);
        col.size = new Vector3(0.25f, 0.18f, 0.25f);

        var pickup = root.AddComponent<BatteryPickup>();
        var so = new SerializedObject(pickup);
        so.FindProperty("model").objectReferenceValue = model;
        so.FindProperty("promptMessage").stringValue = "Battery";
        so.ApplyModifiedPropertiesWithoutUndo();

        Save(BatteryPath, root);
    }

    // =====================================================================
    // THE SHADE (gốc ở sàn, nhìn về +Z). Dáng người gầy, cao, tay dài, mắt trắng phát sáng
    // =====================================================================

    private static void CreateShade()
    {
        GameObject root = Root("Shade");

        Transform model = new GameObject("Model").transform;
        model.SetParent(root.transform, false);

        Part(model, "LegL", box, shadow, new Vector3(-0.1f, 0.5f, 0f), new Vector3(0.1f, 1f, 0.12f), new Vector3(0f, 0f, 3f));
        Part(model, "LegR", box, shadow, new Vector3(0.1f, 0.5f, 0f), new Vector3(0.1f, 1f, 0.12f), new Vector3(0f, 0f, -3f));
        Part(model, "Torso", box, shadow, new Vector3(0f, 1.35f, 0.02f), new Vector3(0.38f, 0.75f, 0.2f), new Vector3(8f, 0f, 0f));
        Part(model, "Neck", box, shadow, new Vector3(0f, 1.8f, 0.08f), new Vector3(0.08f, 0.18f, 0.08f), new Vector3(20f, 0f, 0f));
        Part(model, "Head", box, shadow, new Vector3(0f, 1.98f, 0.16f), new Vector3(0.24f, 0.3f, 0.24f), new Vector3(15f, 0f, 0f));
        Part(model, "EyeL", box, shadeEye, new Vector3(-0.055f, 2.0f, 0.285f), new Vector3(0.05f, 0.025f, 0.01f), new Vector3(15f, 0f, -8f));
        Part(model, "EyeR", box, shadeEye, new Vector3(0.055f, 2.0f, 0.285f), new Vector3(0.05f, 0.025f, 0.01f), new Vector3(15f, 0f, 8f));
        // Tay dài quá gối
        Part(model, "ArmL", box, shadow, new Vector3(-0.26f, 1.15f, 0.08f), new Vector3(0.07f, 1.05f, 0.07f), new Vector3(-12f, 0f, 8f));
        Part(model, "ArmR", box, shadow, new Vector3(0.26f, 1.15f, 0.08f), new Vector3(0.07f, 1.05f, 0.07f), new Vector3(-12f, 0f, -8f));
        for (int i = 0; i < 3; i++)
        {
            Part(model, "FingerL" + i, box, shadow, new Vector3(-0.31f + i * 0.02f, 0.58f, 0.2f), new Vector3(0.015f, 0.16f, 0.015f), new Vector3(-20f, 0f, 5f - i * 5f));
            Part(model, "FingerR" + i, box, shadow, new Vector3(0.27f + i * 0.02f, 0.58f, 0.2f), new Vector3(0.015f, 0.16f, 0.015f), new Vector3(-20f, 0f, 5f - i * 5f));
        }

        var agent = root.AddComponent<NavMeshAgent>();
        agent.radius = 0.35f;
        agent.height = 2.1f;
        agent.baseOffset = 0f;
        agent.speed = 5.5f;
        agent.angularSpeed = 720f;
        agent.acceleration = 20f;
        agent.stoppingDistance = 0.2f;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance; // đi xuyên mèo, không bị kẹt

        var audio = root.AddComponent<AudioSource>();
        audio.playOnAwake = false;
        audio.spatialBlend = 1f;
        audio.minDistance = 2f;
        audio.maxDistance = 30f;
        audio.rolloffMode = AudioRolloffMode.Linear;

        var shade = root.AddComponent<ShadeMonster>();
        var so = new SerializedObject(shade);
        so.FindProperty("model").objectReferenceValue = model;
        so.FindProperty("audioSource").objectReferenceValue = audio;
        KeepAudio<ShadeMonster>(ShadePath, so, "whisperClip", "appearClip", "banishClip", "lightPopClip");
        UseRealShade(model, agent, so);
        so.ApplyModifiedPropertiesWithoutUndo();

        Save(ShadePath, root);
    }

    // =====================================================================
    // THỢ MÙ (gốc ở sàn, nhìn về +Z): đồ bảo hộ xanh, mũ vàng, mắt quấn băng, tay cầm búa
    // =====================================================================

    // =====================================================================
    // CÁ MẬP DƯỚI SÀN (model tạm ghép khối, chờ model Blender)
    // Gốc ở mặt sàn; con "Model" được AI dời lên / xuống (lặn sâu / nhô vây / trồi nửa người).
    // Ở độ sâu 0 thân cá nằm trên sàn, đầu hướng +Z. Vây lưng cao ~1.4m để nhô qua sàn khi lặn nông.
    // =====================================================================

    private static void CreateFloorShark()
    {
        Material skin = Mat("LP_SharkSkin", new Color(0.3f, 0.34f, 0.38f), 0.35f);
        Material belly = Mat("LP_SharkBelly", new Color(0.76f, 0.73f, 0.66f), 0.25f);
        Material mouth = Mat("LP_SharkMouth", new Color(0.38f, 0.04f, 0.05f), 0.5f);
        Material teeth = Mat("LP_SharkTeeth", new Color(0.95f, 0.92f, 0.82f), 0.6f);
        Material eyeMat = Mat("LP_SharkEye", new Color(0.05f, 0.05f, 0.05f), 0.95f);

        GameObject root = Root("FloorShark");
        Transform model = new GameObject("Model").transform;
        model.SetParent(root.transform, false);

        // Thân hình thoi (lăng trụ 6 cạnh nằm dọc trục Z), đầu nhọn, đuôi thon
        Part(model, "Body", prism, skin, new Vector3(0f, 0.45f, 0f), new Vector3(0.85f, 1.9f, 0.8f), new Vector3(90f, 0f, 0f));
        Part(model, "Belly", prism, belly, new Vector3(0f, 0.3f, 0.1f), new Vector3(0.7f, 1.6f, 0.45f), new Vector3(90f, 0f, 0f));
        Part(model, "Head", prism, skin, new Vector3(0f, 0.47f, 1.15f), new Vector3(0.7f, 0.6f, 0.62f), new Vector3(90f, 0f, 0f));
        Part(model, "Snout", prism, skin, new Vector3(0f, 0.5f, 1.55f), new Vector3(0.42f, 0.35f, 0.38f), new Vector3(90f, 0f, 0f));
        Part(model, "TailStock", prism, skin, new Vector3(0f, 0.47f, -1.2f), new Vector3(0.45f, 0.7f, 0.42f), new Vector3(90f, 0f, 0f));

        // Hàm há sẵn + răng
        Part(model, "Jaw", box, skin, new Vector3(0f, 0.2f, 1.25f), new Vector3(0.55f, 0.12f, 0.55f), new Vector3(12f, 0f, 0f));
        Part(model, "MouthInside", box, mouth, new Vector3(0f, 0.3f, 1.3f), new Vector3(0.48f, 0.12f, 0.45f), new Vector3(8f, 0f, 0f));
        for (int i = 0; i < 9; i++)
        {
            float a = (i / 8f - 0.5f) * 140f;
            Vector3 p = Quaternion.Euler(0f, a, 0f) * new Vector3(0f, 0f, 0.24f);
            Part(model, "ToothTop", prism, teeth, new Vector3(p.x, 0.36f, 1.3f + p.z), new Vector3(0.05f, 0.1f, 0.05f), new Vector3(180f, 0f, 0f));
            Part(model, "ToothBottom", prism, teeth, new Vector3(p.x * 0.9f, 0.27f, 1.28f + p.z * 0.9f), new Vector3(0.045f, 0.08f, 0.045f));
        }
        Part(model, "EyeL", box, eyeMat, new Vector3(-0.27f, 0.58f, 1.3f), new Vector3(0.04f, 0.06f, 0.08f));
        Part(model, "EyeR", box, eyeMat, new Vector3(0.27f, 0.58f, 1.3f), new Vector3(0.04f, 0.06f, 0.08f));
        for (int i = 0; i < 3; i++) // khe mang
        {
            Part(model, "GillL", box, eyeMat, new Vector3(-0.4f, 0.45f, 0.75f - i * 0.12f), new Vector3(0.02f, 0.25f, 0.03f));
            Part(model, "GillR", box, eyeMat, new Vector3(0.4f, 0.45f, 0.75f - i * 0.12f), new Vector3(0.02f, 0.25f, 0.03f));
        }

        // Vây lưng (nhô qua sàn khi lặn nông), vây ngực, đuôi chẻ
        Transform fin = Part(model, "DorsalFin", box, skin, new Vector3(0f, 1.05f, 0.05f), new Vector3(0.08f, 0.75f, 0.55f), new Vector3(-28f, 0f, 0f));
        Part(model, "FinL", box, skin, new Vector3(-0.55f, 0.22f, 0.45f), new Vector3(0.55f, 0.05f, 0.3f), new Vector3(0f, -25f, -18f));
        Part(model, "FinR", box, skin, new Vector3(0.55f, 0.22f, 0.45f), new Vector3(0.55f, 0.05f, 0.3f), new Vector3(0f, 25f, 18f));
        Part(model, "TailUp", box, skin, new Vector3(0f, 0.85f, -1.65f), new Vector3(0.06f, 0.75f, 0.35f), new Vector3(35f, 0f, 0f));
        Part(model, "TailDown", box, skin, new Vector3(0f, 0.2f, -1.6f), new Vector3(0.06f, 0.45f, 0.28f), new Vector3(-40f, 0f, 0f));

        // Ván sàn, đinh cắm trên lưng (nó đã bơi xuyên bao nhiêu căn nhà)
        Part(model, "BoardA", box, wood, new Vector3(0.18f, 0.88f, -0.45f), new Vector3(0.12f, 0.03f, 0.7f), new Vector3(15f, 20f, 25f));
        Part(model, "BoardB", box, darkWood, new Vector3(-0.2f, 0.82f, 0.6f), new Vector3(0.1f, 0.025f, 0.55f), new Vector3(-10f, -30f, -20f));
        Part(model, "NailA", prism, metal, new Vector3(0.05f, 0.9f, -0.2f), new Vector3(0.015f, 0.18f, 0.015f), new Vector3(20f, 0f, 15f));
        Part(model, "NailB", prism, metal, new Vector3(-0.12f, 0.88f, 0.35f), new Vector3(0.015f, 0.15f, 0.015f), new Vector3(-15f, 0f, -20f));

        NavMeshAgent agent = root.AddComponent<NavMeshAgent>();
        agent.radius = 0.6f;
        agent.height = 1f;
        agent.speed = 2.2f;
        agent.angularSpeed = 220f;
        agent.acceleration = 9f;
        agent.stoppingDistance = 0.2f;

        var shark = root.AddComponent<FloorShark>();
        var so = new SerializedObject(shark);
        so.FindProperty("model").objectReferenceValue = model;

        // Model Blender (Assets/Monster/FloorShark_Animated.fbx) thay hình khối tạm nếu có
        GameObject real = UseRealModel(model, MonsterModelSetup.SharkFbx, MonsterModelSetup.SharkController);
        if (real != null)
        {
            real.AddComponent<FloorSharkAnimEvents>(); // nhận Animation Event "OnBiteHit" của clip Bite
            Animator anim = real.GetComponent<Animator>();
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate; // vây lướt sát sàn vẫn phải quẫy dù thân khuất
            so.FindProperty("animator").objectReferenceValue = anim;
        }
        so.ApplyModifiedPropertiesWithoutUndo();
        Save(FloorSharkPath, root);
    }

    private static void CreateBlindWorker()
    {
        Material overall = Mat("LP_Overall", new Color(0.18f, 0.27f, 0.42f), 0.1f);
        Material shirt = Mat("LP_WorkShirt", new Color(0.45f, 0.24f, 0.16f), 0.1f);
        Material skin = Mat("LP_PaleSkin", new Color(0.58f, 0.57f, 0.52f), 0.15f);
        Material bandage = Mat("LP_Bandage", new Color(0.86f, 0.82f, 0.72f), 0.05f);
        Material stain = Mat("LP_BandageStain", new Color(0.4f, 0.12f, 0.08f), 0.2f);
        Material hardHat = Mat("LP_HardHat", new Color(0.92f, 0.7f, 0.1f), 0.5f);
        Material boot = Mat("LP_Boot", new Color(0.12f, 0.1f, 0.08f), 0.3f);

        GameObject root = Root("BlindWorker");
        Transform model = new GameObject("Model").transform;
        model.SetParent(root.transform, false);

        // Chân + ủng (không nhún theo thân)
        Part(model, "BootL", box, boot, new Vector3(-0.13f, 0.06f, 0.04f), new Vector3(0.14f, 0.12f, 0.26f));
        Part(model, "BootR", box, boot, new Vector3(0.13f, 0.06f, 0.04f), new Vector3(0.14f, 0.12f, 0.26f));
        Part(model, "LegL", box, overall, new Vector3(-0.13f, 0.5f, 0f), new Vector3(0.15f, 0.8f, 0.16f));
        Part(model, "LegR", box, overall, new Vector3(0.13f, 0.5f, 0f), new Vector3(0.15f, 0.8f, 0.16f));

        Transform body = new GameObject("Body").transform;
        body.SetParent(model, false);
        Part(body, "Hips", box, overall, new Vector3(0f, 0.95f, 0f), new Vector3(0.42f, 0.18f, 0.24f));
        Part(body, "Torso", box, shirt, new Vector3(0f, 1.3f, 0.02f), new Vector3(0.48f, 0.55f, 0.27f), new Vector3(10f, 0f, 0f));
        Part(body, "Bib", box, overall, new Vector3(0f, 1.25f, 0.16f), new Vector3(0.36f, 0.42f, 0.02f), new Vector3(10f, 0f, 0f));
        Part(body, "StrapL", box, overall, new Vector3(-0.13f, 1.48f, 0.12f), new Vector3(0.05f, 0.25f, 0.02f), new Vector3(10f, 0f, 0f));
        Part(body, "StrapR", box, overall, new Vector3(0.13f, 1.48f, 0.12f), new Vector3(0.05f, 0.25f, 0.02f), new Vector3(10f, 0f, 0f));
        Part(body, "Pocket", box, shirt, new Vector3(0f, 1.2f, 0.175f), new Vector3(0.14f, 0.1f, 0.01f), new Vector3(10f, 0f, 0f));

        // Tay dài, bàn tay to (tay phải cầm búa, tay trái là chỗ vác đồ)
        Part(body, "ArmL", box, shirt, new Vector3(-0.33f, 1.18f, 0.06f), new Vector3(0.12f, 0.6f, 0.13f), new Vector3(-15f, 0f, 6f));
        Part(body, "ArmR", box, shirt, new Vector3(0.33f, 1.18f, 0.06f), new Vector3(0.12f, 0.6f, 0.13f), new Vector3(-15f, 0f, -6f));
        Part(body, "HandL", box, skin, new Vector3(-0.37f, 0.84f, 0.16f), new Vector3(0.13f, 0.16f, 0.1f));
        Part(body, "HandR", box, skin, new Vector3(0.37f, 0.84f, 0.16f), new Vector3(0.13f, 0.16f, 0.1f));
        Part(body, "HammerHandle", prism, wood, new Vector3(0.37f, 0.74f, 0.3f), new Vector3(0.035f, 0.45f, 0.035f), new Vector3(70f, 0f, 0f));
        Part(body, "HammerHead", box, metal, new Vector3(0.37f, 0.66f, 0.5f), new Vector3(0.06f, 0.16f, 0.08f), new Vector3(70f, 0f, 0f));
        Transform carry = new GameObject("CarryPoint").transform;
        carry.SetParent(body, false);
        carry.localPosition = new Vector3(-0.38f, 0.95f, 0.32f);

        // Đầu: mắt quấn băng có vết máu, mũ bảo hộ
        Transform head = new GameObject("Head").transform;
        head.SetParent(body, false);
        head.localPosition = new Vector3(0f, 1.62f, 0.06f);
        Part(head, "Neck", box, skin, new Vector3(0f, 0.02f, 0f), new Vector3(0.12f, 0.1f, 0.12f));
        Part(head, "Skull", box, skin, new Vector3(0f, 0.17f, 0.02f), new Vector3(0.24f, 0.27f, 0.25f));
        Part(head, "Bandage", box, bandage, new Vector3(0f, 0.2f, 0.03f), new Vector3(0.26f, 0.08f, 0.27f));
        Part(head, "StainL", box, stain, new Vector3(-0.055f, 0.19f, 0.167f), new Vector3(0.05f, 0.045f, 0.005f));
        Part(head, "StainR", box, stain, new Vector3(0.06f, 0.2f, 0.167f), new Vector3(0.04f, 0.04f, 0.005f));
        Part(head, "Mouth", box, stain, new Vector3(0f, 0.08f, 0.147f), new Vector3(0.1f, 0.02f, 0.005f));
        Part(head, "HatDome", prism, hardHat, new Vector3(0f, 0.36f, 0.02f), new Vector3(0.29f, 0.12f, 0.31f));
        Part(head, "HatBrim", prism, hardHat, new Vector3(0f, 0.31f, 0.04f), new Vector3(0.36f, 0.025f, 0.38f));

        var agent = root.AddComponent<NavMeshAgent>();
        agent.radius = 0.35f;
        agent.height = 1.95f;
        agent.baseOffset = 0f;
        agent.speed = 1.6f;
        agent.angularSpeed = 360f;
        agent.acceleration = 10f;
        agent.stoppingDistance = 0.3f;

        var audio = root.AddComponent<AudioSource>();
        audio.playOnAwake = false;
        audio.spatialBlend = 1f;
        audio.minDistance = 1.5f;
        audio.maxDistance = 25f;
        audio.rolloffMode = AudioRolloffMode.Linear;

        var humGo = new GameObject("HumSource");
        humGo.transform.SetParent(head, false);
        var hum = humGo.AddComponent<AudioSource>();
        hum.playOnAwake = false;
        hum.loop = true;
        hum.spatialBlend = 1f;
        hum.volume = 0.6f;
        hum.minDistance = 1f;
        hum.maxDistance = 18f;
        hum.rolloffMode = AudioRolloffMode.Linear;

        var worker = root.AddComponent<BlindWorker>();
        var so = new SerializedObject(worker);
        so.FindProperty("hearingMultiplier").floatValue = 1.3f; // tai thính
        so.FindProperty("body").objectReferenceValue = body;
        so.FindProperty("head").objectReferenceValue = head;
        so.FindProperty("carryPoint").objectReferenceValue = carry;
        so.FindProperty("audioSource").objectReferenceValue = audio;
        so.FindProperty("humSource").objectReferenceValue = hum;
        KeepAudio<BlindWorker>(BlindWorkerPath, so, "footstepClips", "humClip", "alertClip", "sniffClip", "attackClip", "smashClip", "pickupClip");
        UseRealWorker(root, model, agent, so);
        so.ApplyModifiedPropertiesWithoutUndo();

        Save(BlindWorkerPath, root);
    }

    // =====================================================================
    // TỦ QUẦN ÁO ĐỂ TRỐN (gốc ở sàn, lưng ở +Z sát tường, cửa nan chớp ở -Z)
    // =====================================================================

    private static void CreateWardrobe()
    {
        const float w = 1.2f, h = 2.1f, d = 0.75f, t = 0.04f;

        GameObject root = Root("Wardrobe");
        root.layer = LayerMask.NameToLayer("Interactable");

        // Thân tủ: layer Default -> NavMesh coi là vật cản, tường chắn sáng
        Transform body = new GameObject("Body").transform;
        body.SetParent(root.transform, false);
        body.gameObject.layer = 0;
        Part(body, "Back", box, darkWood, new Vector3(0f, h * 0.5f, d * 0.5f - t * 0.5f), new Vector3(w, h, t));
        Part(body, "SideL", box, darkWood, new Vector3(-w * 0.5f + t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, d));
        Part(body, "SideR", box, darkWood, new Vector3(w * 0.5f - t * 0.5f, h * 0.5f, 0f), new Vector3(t, h, d));
        Part(body, "Top", box, darkWood, new Vector3(0f, h - t * 0.5f, 0f), new Vector3(w, t, d));
        Part(body, "Bottom", box, darkWood, new Vector3(0f, 0.1f, 0f), new Vector3(w, t, d));
        Part(body, "Crown", box, wood, new Vector3(0f, h + 0.03f, -0.02f), new Vector3(w + 0.08f, 0.06f, d + 0.06f));
        Part(body, "Rod", prism, metal, new Vector3(0f, h - 0.2f, 0.05f), new Vector3(0.025f, w - 0.1f, 0.025f), new Vector3(0f, 0f, 90f));
        for (int i = 0; i < 4; i++)
            Part(body, "Foot" + i, box, darkWood, new Vector3(i < 2 ? -w * 0.42f : w * 0.42f, 0.04f, i % 2 == 0 ? -d * 0.38f : d * 0.38f), new Vector3(0.07f, 0.08f, 0.07f));

        var bodyCol = body.gameObject.AddComponent<BoxCollider>();
        bodyCol.center = new Vector3(0f, h * 0.5f, 0f);
        bodyCol.size = new Vector3(w, h, d);

        // Hai cánh cửa nan chớp, bản lề ở hai mép ngoài
        Transform doorL = Door(root.transform, "DoorL", new Vector3(-w * 0.5f, 0f, -d * 0.5f), +1f, w * 0.5f - 0.01f, h);
        Transform doorR = Door(root.transform, "DoorR", new Vector3(w * 0.5f, 0f, -d * 0.5f), -1f, w * 0.5f - 0.01f, h);

        // Collider tương tác ở mặt trước (layer Interactable)
        var col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, h * 0.5f, -d * 0.5f - 0.03f);
        col.size = new Vector3(w, h, 0.08f);

        Transform hide = new GameObject("HidePoint").transform;
        hide.SetParent(root.transform, false);
        hide.localPosition = new Vector3(0f, 0.12f, 0.08f);
        Transform exit = new GameObject("ExitPoint").transform;
        exit.SetParent(root.transform, false);
        exit.localPosition = new Vector3(0f, 0.05f, -d * 0.5f - 0.8f);

        var spot = root.AddComponent<HidingSpot>();
        var so = new SerializedObject(spot);
        so.FindProperty("hidePoint").objectReferenceValue = hide;
        so.FindProperty("exitPoint").objectReferenceValue = exit;
        SetArray(so.FindProperty("doors"), doorL, doorR);
        var angles = so.FindProperty("doorOpenAngles");
        angles.arraySize = 2;
        angles.GetArrayElementAtIndex(0).floatValue = 95f;   // cánh trái mở ra ngoài (-Z)
        angles.GetArrayElementAtIndex(1).floatValue = -95f;  // cánh phải
        so.FindProperty("promptMessage").stringValue = "Hide";
        so.ApplyModifiedPropertiesWithoutUndo();

        Save(WardrobePath, root);
    }

    /// <param name="dir">+1: cánh trải về +X tính từ bản lề, -1: về -X</param>
    private static Transform Door(Transform parent, string name, Vector3 hinge, float dir, float width, float h)
    {
        Transform door = new GameObject(name).transform;
        door.SetParent(parent, false);
        door.gameObject.layer = parent.gameObject.layer;
        door.localPosition = hinge;

        const float stile = 0.05f, depth = 0.03f;
        float cx = dir * width * 0.5f;
        Part(door, "StileOuter", box, wood, new Vector3(dir * stile * 0.5f, h * 0.5f + 0.03f, -depth * 0.5f), new Vector3(stile, h - 0.14f, depth));
        Part(door, "StileInner", box, wood, new Vector3(dir * (width - stile * 0.5f), h * 0.5f + 0.03f, -depth * 0.5f), new Vector3(stile, h - 0.14f, depth));
        Part(door, "RailTop", box, wood, new Vector3(cx, h - 0.1f, -depth * 0.5f), new Vector3(width, 0.07f, depth));
        Part(door, "RailBottom", box, wood, new Vector3(cx, 0.16f, -depth * 0.5f), new Vector3(width, 0.1f, depth));
        Part(door, "RailMid", box, wood, new Vector3(cx, 1.0f, -depth * 0.5f), new Vector3(width, 0.06f, depth));

        // Nan chớp nghiêng, có khe hở để nhìn ra ngoài
        float slatW = width - stile * 2f;
        for (int i = 0; i < 6; i++)
        {
            float y = 1.12f + i * 0.14f;
            Part(door, "Slat" + i, box, wood, new Vector3(cx, y, -depth * 0.5f), new Vector3(slatW, 0.07f, 0.012f), new Vector3(-35f, 0f, 0f));
        }
        Part(door, "LowerPanel", box, darkWood, new Vector3(cx, 0.58f, -depth * 0.5f), new Vector3(slatW, 0.78f, 0.015f));
        Part(door, "Handle", box, metal, new Vector3(dir * (width - 0.09f), 1.05f, -depth - 0.015f), new Vector3(0.02f, 0.12f, 0.02f));
        return door;
    }

    // =====================================================================
    // HELPERS
    // =====================================================================

    private static GameObject Root(string name)
    {
        var go = new GameObject(name);
        SceneManager.MoveGameObjectToScene(go, previewScene);
        return go;
    }

    private static Transform Part(Transform parent, string name, Mesh mesh, Material mat,
        Vector3 pos, Vector3 scale, Vector3 euler = default)
    {
        var go = new GameObject(name);
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.transform.localScale = scale;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        return go.transform;
    }

    private static void StripColliders(GameObject root)
    {
        foreach (Collider c in root.GetComponentsInChildren<Collider>(true))
            Object.DestroyImmediate(c);
    }

    /// <summary>BoxCollider trên root bao toàn bộ renderer (tính trong không gian local của root).</summary>
    private static void FitCollider(GameObject root)
    {
        var renderers = root.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) return;

        Matrix4x4 toLocal = root.transform.worldToLocalMatrix;
        bool has = false;
        var b = new Bounds();
        foreach (Renderer r in renderers)
        {
            Bounds wb = r.bounds;
            Vector3 c = wb.center, e = wb.extents;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = c + Vector3.Scale(e, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = toLocal.MultiplyPoint3x4(corner);
                if (!has) { b = new Bounds(p, Vector3.zero); has = true; }
                else b.Encapsulate(p);
            }
        }

        if (!root.TryGetComponent(out BoxCollider col)) col = root.AddComponent<BoxCollider>();
        col.center = b.center;
        col.size = b.size;
    }

    // =====================================================================
    // MODEL THẬT (Assets/Monster): thay hình khối tạm nếu file tồn tại
    // =====================================================================

    /// <summary>Xoá hình khối tạm trong 'model', đặt model FBX vào thay. Trả về instance (null nếu không có file).</summary>
    private static GameObject UseRealModel(Transform model, string fbxPath, string controllerPath)
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (fbx == null) return null;

        for (int i = model.childCount - 1; i >= 0; i--) Object.DestroyImmediate(model.GetChild(i).gameObject);
        foreach (Collider c in model.GetComponents<Collider>()) Object.DestroyImmediate(c);

        var inst = (GameObject)PrefabUtility.InstantiatePrefab(fbx, model);
        inst.transform.localPosition = Vector3.zero;
        inst.transform.localRotation = Quaternion.identity;
        inst.transform.localScale = Vector3.one;

        if (controllerPath != null)
        {
            if (!inst.TryGetComponent(out Animator anim)) anim = inst.AddComponent<Animator>();
            anim.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(controllerPath);
            anim.applyRootMotion = false; // NavMeshAgent lo di chuyển
            anim.cullingMode = AnimatorCullingMode.CullUpdateTransforms;
        }
        return inst;
    }

    /// <summary>Hộp bao toàn bộ renderer, tính trong không gian local của 'space'.</summary>
    private static Bounds LocalBounds(GameObject inst, Transform space)
    {
        bool has = false;
        var b = new Bounds();
        foreach (Renderer r in inst.GetComponentsInChildren<Renderer>(true))
        {
            Bounds wb = r.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = wb.center + Vector3.Scale(wb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 p = space.InverseTransformPoint(corner);
                if (!has) { b = new Bounds(p, Vector3.zero); has = true; }
                else b.Encapsulate(p);
            }
        }
        return b;
    }

    private static void UseRealCat(Transform model, BoxCollider petCollider, NavMeshAgent agent, SerializedObject so)
    {
        GameObject inst = UseRealModel(model, MonsterModelSetup.CatFbx, MonsterModelSetup.CatController);
        if (inst == null) return;

        Bounds b = LocalBounds(inst, model);
        // Collider chỉ để nhắm / vuốt ve (trigger): mèo to 2m mà va chạm đặc thì khi nhảy tới nhào bột
        // sẽ đè lên người chơi và đẩy người chơi xuyên tường / lọt sàn, còn đi hành lang thì chặn kẹt người chơi
        var col = model.gameObject.AddComponent<BoxCollider>();
        col.center = b.center;
        col.size = b.size + new Vector3(0.1f, 0f, 0.1f);
        col.isTrigger = true;

        agent.radius = Mathf.Clamp(Mathf.Min(b.size.x, b.size.z) * 0.5f, 0.25f, 0.6f);
        agent.height = b.size.y;

        // Bỏ các tham chiếu của hình khối tạm; mắt được tự tìm theo material, animation lo phần còn lại
        so.FindProperty("eyes").arraySize = 0;
        so.FindProperty("body").objectReferenceValue = null;
        so.FindProperty("frontPaws").arraySize = 0;
        so.FindProperty("tail").objectReferenceValue = null;
        so.FindProperty("animator").objectReferenceValue = inst.GetComponent<Animator>();
        so.FindProperty("kneadDistance").floatValue = b.extents.z + 0.85f; // đứng trước mặt người chơi theo chiều dài thân
    }

    private static void UseRealWorker(GameObject root, Transform model, NavMeshAgent agent, SerializedObject so)
    {
        GameObject inst = UseRealModel(model, MonsterModelSetup.WorkerFbx, MonsterModelSetup.WorkerController);
        if (inst == null) return;

        Bounds b = LocalBounds(inst, model);
        agent.height = Mathf.Max(1.6f, b.size.y);

        // Điểm vác đồ: tay trái của rig
        Transform hand = null;
        foreach (Transform t in inst.GetComponentsInChildren<Transform>(true))
            if (t.name == "LeftHand") hand = t;
        if (hand != null)
        {
            var carry = new GameObject("CarryPoint").transform;
            carry.SetParent(hand, false);
            carry.localPosition = Vector3.zero;
            so.FindProperty("carryPoint").objectReferenceValue = carry;
        }

        so.FindProperty("body").objectReferenceValue = null;
        so.FindProperty("head").objectReferenceValue = null;
        so.FindProperty("animator").objectReferenceValue = inst.GetComponent<Animator>();

        // Tiếng ậm ừ: nguồn cũ nằm trong hình khối đã xoá -> tạo lại trên xương đầu
        Transform head = root.transform;
        foreach (Transform t in inst.GetComponentsInChildren<Transform>(true))
            if (t.name == "Head") head = t;
        var humGo = new GameObject("HumSource");
        humGo.transform.SetParent(head, false);
        var hum = humGo.AddComponent<AudioSource>();
        hum.playOnAwake = false;
        hum.loop = true;
        hum.spatialBlend = 1f;
        hum.volume = 0.6f;
        hum.minDistance = 1f;
        hum.maxDistance = 18f;
        hum.rolloffMode = AudioRolloffMode.Linear;
        so.FindProperty("humSource").objectReferenceValue = hum;
    }

    private static void UseRealShade(Transform model, NavMeshAgent agent, SerializedObject so)
    {
        so.FindProperty("smokeMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(MonsterModelSetup.SmokeMaterialPath);

        GameObject inst = UseRealModel(model, MonsterModelSetup.ShadeFbx, null);
        if (inst == null) return;

        Bounds b = LocalBounds(inst, model);
        agent.height = Mathf.Max(1.6f, b.size.y);
    }

    /// <summary>Prefab cũ đã có clip âm thanh (người dùng gắn tay) thì chép sang prefab mới, không làm mất.</summary>
    private static void KeepAudio<T>(string prefabPath, SerializedObject target, params string[] fields) where T : Component
    {
        var old = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
        if (old == null || !old.TryGetComponent(out T oldComp)) return;

        var src = new SerializedObject(oldComp);
        foreach (string f in fields)
        {
            SerializedProperty from = src.FindProperty(f);
            if (from != null) target.CopyFromSerializedProperty(from);
        }
    }

    private static void SetArray(SerializedProperty prop, params Object[] values)
    {
        prop.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++)
            prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
    }

    private static void Save(string path, GameObject root)
    {
        PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
    }

    private static Material Load(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/{name}.mat");

    private static Material Mat(string name, Color color, float smoothness, float metallic = 0f, Color? emission = null)
    {
        string path = $"{MatDir}/{name}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool create = m == null;
        if (create)
        {
            Material template = Load("LP_Wood") ?? Load("LP_Plaster");
            m = template != null ? new Material(template) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            m.name = name;
        }

        m.color = color;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);

        if (emission.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission.Value);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }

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
