using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Dựng scene Assets/Scenes/Lobby.unity: thùng xe tải công ty (phòng chờ giữa các căn nhà).
/// Sao chép ProcGenTest (giữ Player, HUD...), bỏ phần sinh nhà / quái / GameFlow, rồi dựng:
///  - thùng xe (sàn gỗ, vách kim loại, đèn ấm, hốc bánh xe, cửa sau mở nhìn ra đường đêm, cửa sổ ca-bin)
///  - bảng hợp đồng (3 tờ ContractCard), bảng trắng thống kê, cần gạt LÁI XE
///  - giá treo dụng cụ (búa, búa tạ, cây lau), bàn + radio, máy cà phê, ghế băng, thùng các-tông, đồ ném được
/// Menu: Tools > Horsing Around > Build Lobby Scene. Chạy lại được (ghi đè scene).
/// </summary>
public static class LobbyBuilder
{
    private const string Source = "Assets/Scenes/ProcGenTest.unity";
    public const string ScenePath = "Assets/Scenes/Lobby.unity";
    private const string PropDir = "Assets/Prefabs/Props";
    private const string MatDir = "Assets/Art/Lowpoly/Materials";

    // Kích thước thùng xe (mét). Gốc: giữa mép sàn phía cửa sau, +Z hướng về ca-bin.
    private const float W = 3.0f, H = 2.6f, L = 7.0f;

    private static Transform root;
    private static Mesh box;
    private static int interactLayer;

    [MenuItem("Tools/Horsing Around/Build Lobby Scene")]
    private static void Menu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorUtility.DisplayDialog("Lobby", Build(), "OK");
    }

    public static string Build()
    {
        string previous = SceneManager.GetActiveScene().path;
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null) AssetDatabase.DeleteAsset(ScenePath);
        AssetDatabase.CopyAsset(Source, ScenePath);
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        var removed = new List<string>();
        foreach (GameObject r in scene.GetRootGameObjects())
        {
            if (r.name == "LevelGenerator" || r.name == "Poltergeist" || r.name == "Ambience" || r.name == "GameFlow"
                || r.GetComponentInChildren<GameFlow>(true) != null || r.GetComponentInChildren<MonsterBase>(true) != null)
            {
                removed.Add(r.name);
                Object.DestroyImmediate(r);
            }
        }

        box = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Art/Lowpoly/Meshes/LP_Box.asset");
        interactLayer = LayerMask.NameToLayer("Interactable");

        var lobby = new GameObject("Lobby");
        LobbyDirector director = lobby.AddComponent<LobbyDirector>();
        root = new GameObject("Truck").transform;
        root.SetParent(lobby.transform, false);

        BuildShell();
        BuildOutside();
        BuildLights();

        // ----- Bảng hợp đồng (vách phải) + bảng trắng, cần gạt (vách trước)
        var cards = new List<ContractCard>();
        Box("ContractBoard", new Vector3(W / 2f - 0.04f, 1.12f, 3.6f), new Vector3(0.04f, 1.05f, 2.3f), Mat("LP_Cardboard"));
        Box("BoardFrame", new Vector3(W / 2f - 0.03f, 1.12f, 3.6f), new Vector3(0.03f, 1.15f, 2.4f), Mat("LP_DarkWood"));
        Wall3DText("BoardTitle", new Vector3(W / 2f - 0.07f, 1.77f, 3.6f), Vector3.right, new Vector2(2f, 0.2f),
            "CONTRACTS - pick one", 1.2f, new Color(0.95f, 0.9f, 0.75f), Mat("LP_DarkWood"));
        for (int i = 0; i < 3; i++) cards.Add(Card(i, new Vector3(W / 2f - 0.07f, 1.09f, 4.35f - i * 0.75f)));

        TMP_Text whiteboard = Whiteboard(new Vector3(-0.45f, 1.12f, L - 0.06f));
        TMP_Text leverSign = Lever(new Vector3(1.0f, 0f, L - 0.45f));

        // ----- Dụng cụ, đồ đạc
        ToolRack(new Vector3(-W / 2f + 0.01f, 0f, 1.3f), Quaternion.LookRotation(Vector3.left, Vector3.up));
        Vector3 deskTop = Desk(new Vector3(-W / 2f + 0.45f, 0f, 4.6f));
        Radio(deskTop + new Vector3(0.05f, 0f, -0.35f));
        CoffeeMachine(deskTop + new Vector3(0.05f, 0f, 0.3f));
        Bench(new Vector3(W / 2f - 0.3f, 0f, 1.2f));
        Crate(new Vector3(-0.95f, 0f, 3.2f), 0.55f, 10f);
        Crate(new Vector3(-0.95f, 0.55f, 3.2f), 0.42f, -14f);
        Crate(new Vector3(0.95f, 0f, 5.6f), 0.5f, 25f);
        int thrown = Throwables(new[]
        {
            new Vector3(-0.95f, 1.05f, 3.2f), new Vector3(0.95f, 0.6f, 5.6f), new Vector3(W / 2f - 0.3f, 0.55f, 0.7f), new Vector3(0.2f, 0.1f, 2.4f),
        });

        // ----- Người chơi
        PlayerMotor player = Object.FindFirstObjectByType<PlayerMotor>();
        if (player != null) player.transform.SetPositionAndRotation(new Vector3(0f, 0.1f, 1.6f), Quaternion.identity);

        var so = new SerializedObject(director);
        SerializedProperty cp = so.FindProperty("cards");
        cp.arraySize = cards.Count;
        for (int i = 0; i < cards.Count; i++) cp.GetArrayElementAtIndex(i).objectReferenceValue = cards[i];
        so.FindProperty("whiteboard").objectReferenceValue = whiteboard;
        so.FindProperty("leverSign").objectReferenceValue = leverSign;
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AddToBuildSettings(ScenePath);

        string report = $"Lobby: removed=[{string.Join(", ", removed)}], cards={cards.Count}, throwables={thrown}, player={(player != null)}";
        Debug.Log("[LobbyBuilder] " + report);
        if (!string.IsNullOrEmpty(previous) && previous != ScenePath) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        return report;
    }

    // ================================================================ Thùng xe

    private static void BuildShell()
    {
        Material metal = Mat("LP_Metal"), dark = Mat("LP_DarkMetal"), floor = Mat("LP_PlankWood");
        Box("Floor", new Vector3(0f, -0.05f, L / 2f), new Vector3(W, 0.1f, L), floor);
        Box("Ceiling", new Vector3(0f, H + 0.05f, L / 2f), new Vector3(W, 0.1f, L), metal);
        Box("Wall_Left", new Vector3(-W / 2f - 0.05f, H / 2f, L / 2f), new Vector3(0.1f, H + 0.2f, L), metal);
        Box("Wall_Right", new Vector3(W / 2f + 0.05f, H / 2f, L / 2f), new Vector3(0.1f, H + 0.2f, L), metal);

        // Vách trước có ô cửa sổ nhìn sang ca-bin
        const float winY = 1.45f, winH = 0.5f, winW = 1.1f, winX = -0.45f;
        float z = L + 0.05f;
        Box("Front_Bottom", new Vector3(0f, (winY - winH / 2f) / 2f, z), new Vector3(W, winY - winH / 2f, 0.1f), metal);
        float topY = winY + winH / 2f;
        Box("Front_Top", new Vector3(0f, (topY + H) / 2f, z), new Vector3(W, H - topY + 0.1f, 0.1f), metal);
        float leftW = winX - winW / 2f + W / 2f, rightW = W / 2f - (winX + winW / 2f);
        Box("Front_L", new Vector3(-W / 2f + leftW / 2f, winY, z), new Vector3(leftW, winH, 0.1f), metal);
        Box("Front_R", new Vector3(W / 2f - rightW / 2f, winY, z), new Vector3(rightW, winH, 0.1f), metal);
        Box("CabWindow", new Vector3(winX, winY, z), new Vector3(winW, winH, 0.02f), Mat("LP_Glass"));
        // Ca-bin tối phía sau kính: ghế + vô lăng mờ
        Box("Cab_Back", new Vector3(0f, H / 2f, L + 1.6f), new Vector3(W, H, 0.1f), Mat("LP_Black"), collider: false);
        Box("Cab_Seat", new Vector3(winX, 0.9f, L + 0.5f), new Vector3(0.7f, 1.1f, 0.25f), Mat("LP_FabricDark"), collider: false);
        Box("Cab_Floor", new Vector3(0f, 0.3f, L + 0.8f), new Vector3(W, 0.1f, 1.6f), dark, collider: false);

        // Gân vách + thanh chằng hàng
        for (int i = 0; i < 6; i++)
        {
            float rz = 0.4f + i * 1.25f;
            Box("Rib_L" + i, new Vector3(-W / 2f + 0.02f, H / 2f, rz), new Vector3(0.05f, H, 0.08f), dark);
            if (rz < 2.3f || rz > 4.9f) Box("Rib_R" + i, new Vector3(W / 2f - 0.02f, H / 2f, rz), new Vector3(0.05f, H, 0.08f), dark);
        }
        Box("TieRail_L", new Vector3(-W / 2f + 0.04f, 0.75f, L / 2f), new Vector3(0.04f, 0.05f, L - 0.2f), Mat("LP_Hazard"), collider: false);
        Box("TieRail_R", new Vector3(W / 2f - 0.04f, 0.75f, 1.5f), new Vector3(0.04f, 0.05f, 2.6f), Mat("LP_Hazard"), collider: false);

        // Hốc bánh xe nhô lên sàn
        foreach (float wz in new[] { 1.0f, 5.9f })
        {
            Box("WheelArch_L", new Vector3(-W / 2f + 0.25f, 0.2f, wz), new Vector3(0.5f, 0.4f, 1.0f), dark);
            if (wz > 3f) Box("WheelArch_R", new Vector3(W / 2f - 0.25f, 0.2f, wz), new Vector3(0.5f, 0.4f, 1.0f), dark);
        }

        // Cửa sau mở toang (cánh cửa xoay ra hai bên), chặn bằng thanh chắn vô hình để không ai rơi ra đường
        Box("Door_L", new Vector3(-W / 2f - 0.55f, H / 2f, -0.05f), new Vector3(1.5f, H, 0.06f), metal, rot: Quaternion.Euler(0f, 100f, 0f));
        Box("Door_R", new Vector3(W / 2f + 0.55f, H / 2f, -0.05f), new Vector3(1.5f, H, 0.06f), metal, rot: Quaternion.Euler(0f, -100f, 0f));
        Box("Bumper", new Vector3(0f, -0.2f, -0.15f), new Vector3(W + 0.2f, 0.2f, 0.3f), Mat("LP_Hazard"));
        Box("Strap", new Vector3(0f, 0.7f, 0.05f), new Vector3(W, 0.06f, 0.02f), Mat("LP_ToolYellow"));
        var blocker = Box("RearBlocker", new Vector3(0f, H / 2f, 0.05f), new Vector3(W, H + 0.4f, 0.1f), null);
        Object.DestroyImmediate(blocker.GetComponent<MeshRenderer>());
    }

    /// <summary>Đường đêm phía sau xe: mặt đường, vạch kẻ vàng, cột đèn xa, nền trời.</summary>
    private static void BuildOutside()
    {
        Box("Road", new Vector3(0f, -0.9f, -25f), new Vector3(14f, 0.1f, 50f), Mat("LP_Black"), collider: false);
        Box("Verge_L", new Vector3(-15f, -0.92f, -25f), new Vector3(16f, 0.1f, 50f), Mat("LP_Dirt"), collider: false);
        Box("Verge_R", new Vector3(15f, -0.92f, -25f), new Vector3(16f, 0.1f, 50f), Mat("LP_Dirt"), collider: false);
        for (int i = 0; i < 12; i++)
            Box("Dash" + i, new Vector3(0f, -0.84f, -2f - i * 4f), new Vector3(0.15f, 0.02f, 1.8f), Mat("LP_ToolYellow"), collider: false);
        Box("Sky", new Vector3(0f, 8f, -48f), new Vector3(80f, 30f, 0.2f), Mat("LP_NightSky"), collider: false);
        for (int i = 0; i < 4; i++)
        {
            float pz = -8f - i * 10f;
            float px = i % 2 == 0 ? -6f : 6f;
            Box("Pole" + i, new Vector3(px, 2f, pz), new Vector3(0.15f, 6f, 0.15f), Mat("LP_DarkMetal"), collider: false);
            Box("PoleLamp" + i, new Vector3(px * 0.85f, 5f, pz), new Vector3(0.9f, 0.12f, 0.3f), Mat("LP_GlowOrange"), collider: false);
            var l = new GameObject("StreetLight" + i).AddComponent<Light>();
            l.transform.SetParent(root, false);
            l.transform.position = new Vector3(px * 0.85f, 4.6f, pz);
            l.type = LightType.Point;
            l.color = new Color(1f, 0.6f, 0.3f);
            l.intensity = 6f;
            l.range = 10f;
            l.shadows = LightShadows.None;
        }
    }

    private static void BuildLights()
    {
        for (int i = 0; i < 2; i++)
        {
            float z = 2f + i * 3f;
            Box("CeilingLamp" + i, new Vector3(0f, H - 0.03f, z), new Vector3(0.7f, 0.05f, 0.2f), Mat("LP_Lamp"), collider: false);
            var l = new GameObject("TruckLight" + i).AddComponent<Light>();
            l.transform.SetParent(root, false);
            l.transform.position = new Vector3(0f, H - 0.25f, z);
            l.type = LightType.Point;
            l.color = new Color(1f, 0.82f, 0.58f);
            l.intensity = 2.6f;
            l.range = 6.5f;
            l.shadows = i == 0 ? LightShadows.Soft : LightShadows.None;
        }
    }

    // ================================================================ Đồ tương tác

    private static Material paperMat;

    private static ContractCard Card(int index, Vector3 pos)
    {
        if (paperMat == null) paperMat = LitMat("Assets/Art/Lowpoly/Materials/LP_ContractPaper.mat", new Color(1f, 0.97f, 0.85f), Color.black);
        var go = new GameObject("Contract" + (index + 1));
        go.layer = interactLayer;
        go.transform.SetParent(root, false);
        go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(Vector3.right, Vector3.up));
        var col = go.AddComponent<BoxCollider>();
        col.size = new Vector3(0.62f, 0.82f, 0.04f);

        GameObject paper = Child(go.transform, "Paper", new Vector3(0f, 0f, 0.01f), new Vector3(0.6f, 0.8f, 0.01f), paperMat);
        Child(go.transform, "Pin", new Vector3(0f, 0.36f, -0.005f), new Vector3(0.03f, 0.03f, 0.02f), Mat("LP_GlowRed"));
        TextMeshPro text = Text(go.transform, "Text", new Vector3(0f, 0.02f, -0.002f), new Vector2(0.52f, 0.66f), "", 1f, new Color(0.08f, 0.07f, 0.06f));
        text.alignment = TextAlignmentOptions.Top;

        var stamp = new GameObject("SelectedStamp");
        stamp.transform.SetParent(go.transform, false);
        stamp.transform.localPosition = new Vector3(0f, -0.28f, -0.004f);
        stamp.transform.localRotation = Quaternion.Euler(0f, 0f, 12f);
        TextMeshPro st = Text(stamp.transform, "Stamp", Vector3.zero, new Vector2(0.5f, 0.12f), "<b>SELECTED</b>", 0.9f, new Color(0.8f, 0.08f, 0.06f));
        st.alignment = TextAlignmentOptions.Center;
        st.enableAutoSizing = false;
        st.fontSize = 0.7f;
        stamp.SetActive(index == 1);

        ContractCard card = go.AddComponent<ContractCard>();
        var so = new SerializedObject(card);
        so.FindProperty("text").objectReferenceValue = text;
        so.FindProperty("paper").objectReferenceValue = paper.GetComponent<Renderer>();
        so.FindProperty("selectedStamp").objectReferenceValue = stamp;
        so.ApplyModifiedPropertiesWithoutUndo();
        return card;
    }

    private static TMP_Text Whiteboard(Vector3 pos)
    {
        var go = new GameObject("Whiteboard");
        go.transform.SetParent(root, false);
        go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(Vector3.forward, Vector3.up));
        Child(go.transform, "Frame", new Vector3(0f, 0f, 0.01f), new Vector3(1.35f, 0.62f, 0.02f), Mat("LP_Chrome"));
        Child(go.transform, "Board", new Vector3(0f, 0f, 0f), new Vector3(1.3f, 0.57f, 0.02f), Mat("LP_Porcelain"));
        Child(go.transform, "Marker", new Vector3(0.4f, -0.31f, -0.02f), new Vector3(0.12f, 0.02f, 0.02f), Mat("LP_ToolBlue"));
        TextMeshPro t = Text(go.transform, "Text", new Vector3(0f, 0f, -0.012f), new Vector2(1.2f, 0.5f), "", 1f, new Color(0.1f, 0.15f, 0.35f));
        t.alignment = TextAlignmentOptions.TopLeft;
        return t;
    }

    private static TMP_Text Lever(Vector3 pos)
    {
        var go = new GameObject("DriveLever");
        go.layer = interactLayer;
        go.transform.SetParent(root, false);
        go.transform.SetPositionAndRotation(pos, Quaternion.identity);
        var col = go.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.55f, 0f);
        col.size = new Vector3(0.4f, 1.1f, 0.5f);

        Child(go.transform, "Base", new Vector3(0f, 0.3f, 0.15f), new Vector3(0.35f, 0.6f, 0.3f), Mat("LP_DarkMetal"));
        Child(go.transform, "Stripe", new Vector3(0f, 0.5f, -0.005f), new Vector3(0.36f, 0.1f, 0.01f), Mat("LP_Hazard"));
        var pivot = new GameObject("Handle").transform;
        pivot.SetParent(go.transform, false);
        pivot.localPosition = new Vector3(0f, 0.6f, 0.05f);
        pivot.localRotation = Quaternion.Euler(25f, 0f, 0f);
        Child(pivot, "Stick", new Vector3(0f, 0.2f, 0f), new Vector3(0.05f, 0.4f, 0.05f), Mat("LP_Chrome"));
        Child(pivot, "Knob", new Vector3(0f, 0.42f, 0f), new Vector3(0.12f, 0.12f, 0.12f), Mat("LP_ToolRed"));

        DriveLever lever = go.AddComponent<DriveLever>();
        var so = new SerializedObject(lever);
        so.FindProperty("handle").objectReferenceValue = pivot;
        so.ApplyModifiedPropertiesWithoutUndo();

        // Biển trên vách trước, ngay trên cần gạt
        var sign = new GameObject("LeverSign");
        sign.transform.SetParent(root, false);
        sign.transform.SetPositionAndRotation(new Vector3(pos.x, 1.3f, L - 0.03f), Quaternion.LookRotation(Vector3.forward, Vector3.up));
        Child(sign.transform, "Plate", new Vector3(0f, 0f, 0.005f), new Vector3(0.8f, 0.4f, 0.01f), Mat("LP_DarkWood"));
        TextMeshPro t = Text(sign.transform, "Text", new Vector3(0f, 0f, -0.004f), new Vector2(0.72f, 0.34f), "PULL TO DRIVE", 1f, new Color(1f, 0.85f, 0.4f));
        t.alignment = TextAlignmentOptions.Center;
        return t;
    }

    /// <summary>Giá treo dụng cụ: búa, búa tạ, cây lau (cố định tới khi được nhặt).</summary>
    private static void ToolRack(Vector3 pos, Quaternion rot)
    {
        var rackPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PropDir}/ToolRack.prefab");
        if (rackPrefab == null) return;
        var rack = (GameObject)PrefabUtility.InstantiatePrefab(rackPrefab, root);
        rack.transform.SetPositionAndRotation(pos, rot);
        foreach (var (tool, slot) in new[] { ("Hammer", "Slot_Hammer"), ("Sledgehammer", "Slot_Sledgehammer"), ("ScrubBrush", "Slot_Mop") })
        {
            Transform s = rack.transform.Find(slot);
            if (s == null) continue;
            GameObject t = Prefab($"{PropDir}/{tool}.prefab", s.position, s.rotation);
            if (t != null && t.TryGetComponent(out Rigidbody rb))
            {
                rb.isKinematic = true;
                rb.useGravity = false;
            }
        }
    }

    /// <summary>Bàn làm việc dựa vách trái. Trả về điểm giữa mặt bàn.</summary>
    private static Vector3 Desk(Vector3 pos)
    {
        GameObject desk = Prefab("Assets/Prefabs/Furniture/Desk.prefab", pos, Quaternion.Euler(0f, 90f, 0f));
        if (desk == null)
        {
            Box("Desk", pos + Vector3.up * 0.38f, new Vector3(0.8f, 0.76f, 1.4f), Mat("LP_Wood"));
            return pos + Vector3.up * 0.76f;
        }
        Bounds b = Bounds(desk);
        // Kéo bàn sát vách trái
        float shift = (-W / 2f + 0.02f) - b.min.x;
        desk.transform.position += new Vector3(shift, 0f, 0f);
        b.center += new Vector3(shift, 0f, 0f);
        return new Vector3(b.center.x, b.max.y, b.center.z);
    }

    private static void Radio(Vector3 top)
    {
        var go = new GameObject("Radio");
        go.layer = interactLayer;
        go.transform.SetParent(root, false);
        go.transform.SetPositionAndRotation(top, Quaternion.Euler(0f, 90f, 0f));
        var col = go.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.11f, 0f);
        col.size = new Vector3(0.4f, 0.22f, 0.16f);
        Child(go.transform, "Body", new Vector3(0f, 0.1f, 0f), new Vector3(0.38f, 0.2f, 0.14f), Mat("LP_ToolOrange"));
        Child(go.transform, "Speaker", new Vector3(-0.08f, 0.1f, -0.072f), new Vector3(0.16f, 0.14f, 0.01f), Mat("LP_Black"));
        Child(go.transform, "Dial", new Vector3(0.1f, 0.13f, -0.072f), new Vector3(0.12f, 0.05f, 0.01f), Mat("LP_GlowYellow"));
        Child(go.transform, "Antenna", new Vector3(0.15f, 0.32f, 0.03f), new Vector3(0.01f, 0.25f, 0.01f), Mat("LP_Chrome"), rot: Quaternion.Euler(0f, 0f, -20f));
        go.AddComponent<LobbyRadio>();
    }

    private static void CoffeeMachine(Vector3 top)
    {
        var go = new GameObject("CoffeeMachine");
        go.layer = interactLayer;
        go.transform.SetParent(root, false);
        go.transform.SetPositionAndRotation(top, Quaternion.Euler(0f, 90f, 0f));
        var col = go.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, 0.2f, 0f);
        col.size = new Vector3(0.3f, 0.4f, 0.3f);
        Child(go.transform, "Body", new Vector3(0f, 0.2f, 0.03f), new Vector3(0.26f, 0.4f, 0.24f), Mat("LP_Appliance"));
        Child(go.transform, "Top", new Vector3(0f, 0.41f, 0.02f), new Vector3(0.28f, 0.03f, 0.27f), Mat("LP_DarkMetal"));
        Child(go.transform, "Nozzle", new Vector3(0f, 0.28f, -0.11f), new Vector3(0.06f, 0.04f, 0.06f), Mat("LP_Chrome"));
        Child(go.transform, "Cup", new Vector3(0f, 0.05f, -0.11f), new Vector3(0.07f, 0.09f, 0.07f), Mat("LP_Porcelain"));
        Child(go.transform, "Light", new Vector3(0.08f, 0.34f, -0.091f), new Vector3(0.03f, 0.03f, 0.01f), Mat("LP_GlowGreen"));
        go.AddComponent<CoffeeMachine>();
    }

    private static void Bench(Vector3 pos)
    {
        Box("Bench_Seat", pos + new Vector3(0f, 0.42f, 0f), new Vector3(0.55f, 0.08f, 1.6f), Mat("LP_DarkWood"));
        Box("Bench_Base", pos + new Vector3(0f, 0.19f, 0f), new Vector3(0.45f, 0.38f, 1.5f), Mat("LP_DarkMetal"));
        Box("Bench_Cushion", pos + new Vector3(0f, 0.48f, 0f), new Vector3(0.5f, 0.05f, 1.5f), Mat("LP_FabricDark"), collider: false);
    }

    private static void Crate(Vector3 floorPos, float size, float yaw)
    {
        Box("Crate", floorPos + Vector3.up * size / 2f, Vector3.one * size, Mat("LP_Cardboard"), rot: Quaternion.Euler(0f, yaw, 0f));
        Box("CrateTape", floorPos + Vector3.up * (size + 0.002f), new Vector3(size * 0.2f, 0.004f, size + 0.01f), Mat("LP_Tape"),
            collider: false, rot: Quaternion.Euler(0f, yaw, 0f));
    }

    private static int Throwables(Vector3[] spots)
    {
        var prefabs = Resources.LoadAll<GameObject>("Throwables").OrderBy(p => p.name).ToArray();
        int n = 0;
        for (int i = 0; i < spots.Length && prefabs.Length > 0; i++)
        {
            string path = AssetDatabase.GetAssetPath(prefabs[i % prefabs.Length]);
            if (Prefab(path, spots[i] + Vector3.up * 0.05f, Quaternion.Euler(0f, i * 70f, 0f)) != null) n++;
        }
        return n;
    }

    // ================================================================ Helpers

    private static Material Mat(string name) => AssetDatabase.LoadAssetAtPath<Material>($"{MatDir}/{name}.mat");

    private static Material LitMat(string path, Color color, Color emission)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;
        m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", 0.1f);
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    private static GameObject Box(string name, Vector3 pos, Vector3 size, Material mat, bool collider = true, Quaternion? rot = null)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root, false);
        go.transform.SetPositionAndRotation(pos, rot ?? Quaternion.identity);
        go.transform.localScale = size;
        go.AddComponent<MeshFilter>().sharedMesh = box;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        if (collider) go.AddComponent<BoxCollider>();
        go.isStatic = true;
        return go;
    }

    private static GameObject Child(Transform parent, string name, Vector3 localPos, Vector3 size, Material mat, Quaternion? rot = null)
    {
        var go = new GameObject(name);
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = rot ?? Quaternion.identity;
        go.transform.localScale = size;
        go.AddComponent<MeshFilter>().sharedMesh = box;
        go.AddComponent<MeshRenderer>().sharedMaterial = mat;
        return go;
    }

    private static TextMeshPro Text(Transform parent, string name, Vector3 localPos, Vector2 size, string text, float maxSize, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        var tmp = go.AddComponent<TextMeshPro>();
        tmp.rectTransform.sizeDelta = size;
        tmp.text = text;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 0.2f;
        tmp.fontSizeMax = maxSize;
        tmp.color = color;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        return tmp;
    }

    /// <summary>Chữ dán trên vách: 'into' là hướng nhìn vào vách.</summary>
    private static void Wall3DText(string name, Vector3 pos, Vector3 into, Vector2 size, string text, float maxSize, Color color, Material plate)
    {
        var go = new GameObject(name);
        go.transform.SetParent(root, false);
        go.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(into, Vector3.up));
        Child(go.transform, "Plate", new Vector3(0f, 0f, 0.005f), new Vector3(size.x, size.y, 0.01f), plate);
        TextMeshPro t = Text(go.transform, "Text", new Vector3(0f, 0f, -0.004f), size * 0.92f, text, maxSize, color);
        t.alignment = TextAlignmentOptions.Center;
    }

    private static GameObject Prefab(string path, Vector3 pos, Quaternion rot)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null) return null;
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, root);
        go.transform.SetPositionAndRotation(pos, rot);
        return go;
    }

    private static Bounds Bounds(GameObject go)
    {
        Renderer[] rs = go.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        return b;
    }

    private static void AddToBuildSettings(string path)
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.Any(s => s.path == path)) return;
        scenes.Add(new EditorBuildSettingsScene(path, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
