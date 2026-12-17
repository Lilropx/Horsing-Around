using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Dựng scene Assets/Scenes/Tutorial.unity: sao chép ProcGenTest (giữ Player, HUD, GameFlow...), bỏ phần sinh nhà / quái,
/// ghép 5 phòng cố định và đặt các trạm hướng dẫn + giấy note vàng trên tường.
///   Sảnh (an toàn, cửa chính để ra) -> Hành lang (cây lau, vết ướt / vết khô) -> Phòng khách (đèn pin, cửa sổ, tấm tường,
///   búa, búa tạ; tường nứt chặn phòng tắm; cửa kéo sang phòng ngủ) -> Phòng ngủ nhỏ (tủ trốn).
/// Menu: Tools > Horsing Around > Build Tutorial Scene. Chạy lại được (ghi đè scene).
/// </summary>
public static class TutorialBuilder
{
    private const string Source = "Assets/Scenes/ProcGenTest.unity";
    public const string ScenePath = "Assets/Scenes/Tutorial.unity";
    private const string RoomDir = "Assets/Prefabs/Rooms";
    private const string PropDir = "Assets/Prefabs/Props";

    private static Transform house;

    [MenuItem("Tools/Horsing Around/Build Tutorial Scene")]
    private static void Menu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        string report = Build();
        EditorUtility.DisplayDialog("Tutorial", report, "OK");
    }

    public static string Build()
    {
        string previous = SceneManager.GetActiveScene().path;
        if (AssetDatabase.LoadAssetAtPath<SceneAsset>(ScenePath) != null) AssetDatabase.DeleteAsset(ScenePath);
        AssetDatabase.CopyAsset(Source, ScenePath);
        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        foreach (GameObject r in scene.GetRootGameObjects())
        {
            if (r.name == "LevelGenerator" || r.name == "Poltergeist" || r.name == "Ambience") Object.DestroyImmediate(r);
        }

        var root = new GameObject("Tutorial");
        TutorialDirector director = root.AddComponent<TutorialDirector>();
        house = new GameObject("House").transform;
        house.SetParent(root.transform, false);

        // ----- Phòng
        RoomModule foyer = Room("Start_Foyer", new Vector3(0f, 0f, 0f), 0f);
        RoomModule hall = Room("Corridor_Straight", new Vector3(-2f, 0f, 8f), 0f);
        RoomModule living = Room("Room_LivingRoom", new Vector3(0f, 0f, 16f), 0f);
        RoomModule bath = Room("Room_Bathroom", new Vector3(6f, 0f, 14f), 90f); // cửa Nam quay sang Tây
        RoomModule bed = Room("Room_BedroomSmall", new Vector3(2f, 0f, 24f), 0f);
        var pairs = ConnectDoorways();
        Physics.SyncTransforms();

        // ----- Hành lang: cây lau + vết bẩn
        // Giá treo dụng cụ ở hành lang (giống sảnh trong game thật): búa, búa tạ trên móc, cây lau dựa tường
        bool racked = ToolRack(hall);
        if (!racked) Prop("ScrubBrush", new Vector3(-1.1f, 0.06f, 5.0f), Quaternion.Euler(90f, 20f, 0f));
        var wet = new List<Dirt>
        {
            Prop("DirtStain", new Vector3(-2.6f, 0.005f, 6.3f), Quaternion.Euler(0f, 20f, 0f)).GetComponent<Dirt>(),
            Prop("DirtStain", new Vector3(-1.4f, 0.005f, 7.9f), Quaternion.Euler(0f, 110f, 0f)).GetComponent<Dirt>(),
            Prop("DirtStain", new Vector3(-2.5f, 0.005f, 9.9f), Quaternion.Euler(0f, 250f, 0f)).GetComponent<Dirt>(),
        };
        OldStain(new Vector3(-1.35f, 0f, 9.4f));
        OldStain(new Vector3(-2.75f, 0f, 7.6f));
        OldStain(new Vector3(-1.6f, 0f, 6.0f));

        var zoneGo = new GameObject("HallwayZone");
        zoneGo.layer = 2; // Ignore Raycast
        zoneGo.transform.SetParent(house, false);
        zoneGo.transform.position = new Vector3(-2f, 1f, 8.5f);
        var zone = zoneGo.AddComponent<BoxCollider>();
        zone.isTrigger = true;
        zone.size = new Vector3(3.4f, 2f, 5f);

        // ----- Phòng khách: cửa sổ + ô tường + dụng cụ
        List<RoomSpawnPoint> walls = Points(living, RoomSpawnPoint.SpawnType.WallTask);
        RoomSpawnPoint winPt = walls.OrderByDescending(p => Vector3.Dot(p.transform.forward, Vector3.right)).FirstOrDefault(); // tường Tây (ngoài)
        walls.Remove(winPt);
        RoomSpawnPoint slotPt = walls.FirstOrDefault();
        Repairable window = winPt != null ? WallProp("BrokenWindow", winPt).GetComponent<Repairable>() : null;
        WallSlot slot = slotPt != null ? WallProp("WallSlot", slotPt).GetComponent<WallSlot>() : null;

        var toolSpots = FreeSpots(living, 4);
        if (racked) toolSpots.Reverse(); // vật liệu đặt gần cửa sổ / lỗ tường
        string[] tools = racked ? new[] { "GlassPane", "WallPanel" } : new[] { "GlassPane", "WallPanel", "Hammer", "Sledgehammer" };
        for (int i = 0; i < tools.Length && i < toolSpots.Count; i++)
        {
            Quaternion rot = tools[i] == "WallPanel" || tools[i] == "GlassPane" ? Quaternion.Euler(90f, i * 25f, 0f) : Quaternion.Euler(90f, i * 40f, 0f);
            Prop(tools[i], toolSpots[i] + Vector3.up * 0.08f, rot);
        }

        // Tường nứt chặn cửa phòng tắm (mặt nứt quay ra phòng khách)
        BreakableWall bw = null;
        Doorway bathDoor = bath.Doorways.FirstOrDefault(d => d != null);
        if (bathDoor != null)
        {
            Vector3 outward = bathDoor.transform.forward;
            bw = Prop("BreakableWall", bathDoor.transform.position, Quaternion.LookRotation(-outward, Vector3.up)).GetComponent<BreakableWall>();
            AddDemolitionX(bw.transform);
        }

        // (Tutorial không dạy cách mở cửa: lối sang phòng ngủ để trống)
        DragDoor door = null;

        // ----- Phòng ngủ: tủ trốn
        RoomSpawnPoint wardPt = Points(bed, RoomSpawnPoint.SpawnType.WallTask).FirstOrDefault();
        if (wardPt != null) Wardrobe(wardPt);
        Physics.SyncTransforms();

        // ----- Việc vặt (đã có trong game thật): ván sàn kêu (phòng khách), sơn tường + bóng đèn + túi rác (phòng ngủ),
        //       thùng rác ở sảnh như game thật. Model + hiệu ứng (bụi, vảy sơn, tia lửa, ruồi) giống hệt game.
        SqueakyBoard board = null;
        foreach (RoomModule room in new[] { living, hall, bed })
        {
            foreach (RoomSpawnPoint p in Points(room, RoomSpawnPoint.SpawnType.FloorTask).Concat(Points(room, RoomSpawnPoint.SpawnType.Prop)))
            {
                foreach (float yaw in new[] { 0f, 90f })
                {
                    Quaternion r = room.transform.rotation * Quaternion.Euler(0f, yaw, 0f);
                    if (Physics.CheckBox(p.transform.position + Vector3.up * 0.3f, new Vector3(0.3f, 0.22f, 0.72f), r, ~0, QueryTriggerInteraction.Ignore)) continue;
                    board = ChoreProp("SqueakyBoard", p.transform.position, r).GetComponent<SqueakyBoard>();
                    break;
                }
                if (board != null) break;
            }
            if (board != null) break;
        }
        Physics.SyncTransforms();

        PaintPatch paint = null;
        foreach (RoomSpawnPoint p in Points(bed, RoomSpawnPoint.SpawnType.WallTask))
        {
            if (p == wardPt) continue;
            Vector3 into = -p.transform.forward;
            into.y = 0f;
            into.Normalize();
            Vector3 onWall = p.transform.position + into * 0.05f;
            onWall.y = bed.transform.position.y + 0.95f;
            Quaternion r = Quaternion.LookRotation(into, Vector3.up);
            if (Physics.CheckBox(onWall - into * 0.3f, new Vector3(0.6f, 0.45f, 0.2f), r, ~0, QueryTriggerInteraction.Ignore)) continue;
            paint = ChoreProp("PaintPatch", onWall, r).GetComponent<PaintPatch>();
            break;
        }

        BulbSocket bulb = null;
        const float reachBottom = 1.7f; // = RenovationDirector.bulbReachBottom
        foreach (RoomModule room in new[] { bed, living })
        {
            Light lamp = room.Lights.FirstOrDefault(l => l != null && l.transform.position.y - room.transform.position.y > reachBottom + 0.4f);
            if (lamp == null) continue;
            var go = new GameObject("BulbSocket");
            go.layer = LayerMask.NameToLayer("Interactable");
            go.transform.SetParent(house, false);
            float floorY = room.transform.position.y, top = lamp.transform.position.y + 0.1f, bottom = floorY + reachBottom;
            go.transform.SetPositionAndRotation(new Vector3(lamp.transform.position.x, (top + bottom) * 0.5f, lamp.transform.position.z), Quaternion.identity);
            var col = go.AddComponent<BoxCollider>();
            col.isTrigger = true;
            col.size = new Vector3(0.7f, top - bottom, 0.7f);
            bulb = go.AddComponent<BulbSocket>();
            bulb.Setup(lamp, 10);
            break;
        }

        // Đồ cầm cho các việc trên + 2 túi rác, thùng rác ở sảnh
        var bedSpots = FreeSpots(bed, 4);
        int bags = 0;
        for (int i = 0; i < bedSpots.Count; i++)
        {
            string item = i == 0 ? "LightBulb" : i == 1 ? "PaintRoller" : "TrashBag";
            if (item == "LightBulb" && bulb == null) continue;
            if (item == "PaintRoller" && paint == null) continue;
            ChoreProp(item, bedSpots[i] + Vector3.up * (item == "TrashBag" ? 0.3f : 0.08f), Quaternion.Euler(item == "TrashBag" ? 0f : 90f, i * 50f, 0f));
            if (item == "TrashBag") bags++;
        }
        TrashBin bin = null;
        Physics.SyncTransforms();
        if (bags > 0 && (RenovationDirector.FindBinBesideExit(foyer, out Vector3 binPos, out Quaternion binRot) || RenovationDirector.FindBinSpot(foyer, out binPos, out binRot))) // cùng luật đặt như game thật: không xuyên tường / tủ
        {
            bin = ChoreProp("TrashBin", binPos, binRot).GetComponent<TrashBin>();
            bin.SetGoal(bags, 10);
            PrefabUtility.RecordPrefabInstancePropertyModifications(bin); // lưu số túi vào scene
        }
        Note(bed.transform.position + new Vector3(0f, 1.55f, 0f), Vector3.left,
            "ODD JOBS - look for the signs\n\nSPLIT BOARD + dust puffing = it CREAKS.\n   HAMMER it 3 times.\nBRICKS + falling paint flakes =\n   peeling wall. PAINT ROLLER, hold LMB.\nDARK LAMP + sparks = dead bulb.\n   Hold a LIGHT BULB, look up, E.\nFLIES = trash bag. Carry it to the\n   green bin in the foyer.");

        // ----- Giấy note hướng dẫn
        Note(new Vector3(1.5f, 1.6f, 1f), Vector3.right,
            "WELCOME TO THE JOB!\n\n- WASD move, Shift sprint, Ctrl crouch\n- E interact / pick up, G drop\n- 1-3 or scroll: switch items\n- F flashlight\n\nThis foyer is your SAFE ROOM:\nmonsters can't get in.\n\nFollow the TASKS list (top-left).");
        Note(new Vector3(-2f, 1.6f, 10.7f), Vector3.left,
            "MOPPING\n\nWET, glistening stains = dirty work.\nHold LMB and wipe back & forth.\n\nDRY, dull marks are just old -\nyou can't clean those.\n\nHolding the mop makes cleanable\nstains glow.");
        Note(new Vector3(0.3f, 1.6f, 13.2f), Vector3.back,
            "REPAIRS\n\nBOARDED WINDOW\n1. HAMMER the planks until they\n   pop off (LMB).\n2. Hold a GLASS PANE, look at the\n   window, press E.\n\nWALL HOLE (orange marks)\n1. Hold the DRYWALL, aim at the\n   hole, LMB to fit it.\n2. HAMMER the 4 nails.\n\nSLEDGEHAMMER: smash walls with a red X.");
        Note(new Vector3(0.5f, 1.55f, 18.8f), Vector3.forward,
            "Dark rooms are where the bad\nthings live.\n\nF = flashlight. Watch the battery\n(bottom-left) and grab spare\nbatteries when you see them.");
        Note(new Vector3(2f, 1.6f, 24.5f), Vector3.right,
            "HIDING\n\nPress E on a wardrobe to hide.\nStay quiet - they may search it.\nE again to climb out.\n\nAll done? Go back to the foyer\nand use the FRONT DOOR.");
        Note(new Vector3(0.8f, 1.6f, -2.5f), Vector3.back,
            "EXIT\n\nWhen the job is done, come back\nhere and press E on the front door.");

        // ----- Người chơi + director
        PlayerMotor player = Object.FindFirstObjectByType<PlayerMotor>();
        if (player != null)
        {
            player.transform.SetPositionAndRotation(new Vector3(0.5f, 0.1f, -1.2f), Quaternion.identity);
        }

        var so = new SerializedObject(director);
        so.FindProperty("hallwayZone").objectReferenceValue = zone;
        SetArray(so.FindProperty("wetStains"), wet.Cast<Object>().ToArray());
        SerializedProperty colors = so.FindProperty("stainColors");
        Color[] palette = { new Color(0.5f, 0.02f, 0.02f), new Color(0.2f, 0.27f, 0.04f), new Color(0.08f, 0.06f, 0.1f) };
        colors.arraySize = palette.Length;
        for (int i = 0; i < palette.Length; i++) colors.GetArrayElementAtIndex(i).colorValue = palette[i];
        so.FindProperty("window").objectReferenceValue = window;
        so.FindProperty("wallSlot").objectReferenceValue = slot;
        so.FindProperty("breakableWall").objectReferenceValue = bw;
        so.FindProperty("door").objectReferenceValue = door;
        so.FindProperty("roomsRoot").objectReferenceValue = house;
        so.FindProperty("squeakyBoard").objectReferenceValue = board;
        so.FindProperty("paintPatch").objectReferenceValue = paint;
        so.FindProperty("bulbSocket").objectReferenceValue = bulb;
        so.FindProperty("trashBin").objectReferenceValue = bin;
        so.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AddToBuildSettings(ScenePath);

        string report = $"Tutorial: board={(board != null)}, paint={(paint != null)}, bulb={(bulb != null)}, bags={bags}, bin={(bin != null)}, " +
                        $"window={(window != null)}, slot={(slot != null)}, wall={(bw != null)}, door={(door != null)}, " +
                        $"wardrobe={(wardPt != null)}, tools={toolSpots.Count}/4, rooms={pairs.Count / 2} cửa nối";
        Debug.Log("[TutorialBuilder] " + report);

        if (!string.IsNullOrEmpty(previous) && previous != ScenePath) EditorSceneManager.OpenScene(previous, OpenSceneMode.Single);
        return report;
    }

    // ================================================================ Helpers

    private static RoomModule Room(string name, Vector3 pos, float yaw)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{RoomDir}/{name}.prefab");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, house);
        go.transform.SetPositionAndRotation(pos, Quaternion.Euler(0f, yaw, 0f));
        return go.GetComponent<RoomModule>();
    }

    /// <summary>Nối các doorway trùng vị trí, bịt phần còn lại. Trả về map doorway -> doorway nối.</summary>
    private static Dictionary<Doorway, Doorway> ConnectDoorways()
    {
        var map = new Dictionary<Doorway, Doorway>();
        Doorway[] all = house.GetComponentsInChildren<Doorway>(true);
        foreach (Doorway a in all)
        {
            if (map.ContainsKey(a)) continue;
            foreach (Doorway b in all)
            {
                if (b == a || map.ContainsKey(b) || b.GetComponentInParent<RoomModule>() == a.GetComponentInParent<RoomModule>()) continue;
                if ((a.transform.position - b.transform.position).sqrMagnitude < 0.05f)
                {
                    a.Connect(b);
                    map[a] = b;
                    map[b] = a;
                    break;
                }
            }
        }
        foreach (Doorway d in all) if (!map.ContainsKey(d)) d.Seal();
        return map;
    }

    private static GameObject Prop(string name, Vector3 pos, Quaternion rot)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PropDir}/{name}.prefab");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, house);
        go.transform.SetPositionAndRotation(pos, rot);
        return go;
    }

    private static GameObject ChoreProp(string name, Vector3 pos, Quaternion rot)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Resources/Chores/{name}.prefab");
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, house);
        go.transform.SetPositionAndRotation(pos, rot);
        return go;
    }

    /// <summary>Đặt prop gắn tường tại điểm WallTask (quy ước: +Z hướng vào tường, mặt tường ở z = 0).</summary>
    private static GameObject WallProp(string name, RoomSpawnPoint p)
    {
        Vector3 into = -p.transform.forward;
        return Prop(name, p.transform.position + into * 0.05f, Quaternion.LookRotation(into, Vector3.up));
    }

    private static void Wardrobe(RoomSpawnPoint p)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Hiding/Wardrobe.prefab");
        if (prefab == null) return;
        Vector3 into = -p.transform.forward;
        into.y = 0f;
        into.Normalize();
        Vector3 onWall = p.transform.position + into * 0.05f;
        onWall.y = 0f;
        BoxCollider body = prefab.transform.Find("Body")?.GetComponent<BoxCollider>();
        float back = body != null ? body.size.z * 0.5f + body.center.z + 0.02f : 0.35f;
        var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, house);
        go.transform.SetPositionAndRotation(onWall - into * back, Quaternion.LookRotation(into, Vector3.up));
    }

    /// <summary>Gắn giá treo dụng cụ lên mảng tường trống của phòng và treo dụng cụ (cố định tới khi được nhặt).</summary>
    private static bool ToolRack(RoomModule room)
    {
        var rackPrefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PropDir}/ToolRack.prefab");
        Physics.SyncTransforms();
        if (rackPrefab == null || !RenovationDirector.FindWallSpot(room, 2.3f, out Vector3 pos, out Quaternion rot))
        {
            Debug.LogWarning("[TutorialBuilder] Không tìm được chỗ tường trống cho giá treo dụng cụ.");
            return false;
        }

        var rack = (GameObject)PrefabUtility.InstantiatePrefab(rackPrefab, house);
        rack.transform.SetPositionAndRotation(pos, rot);
        foreach (var (tool, slot) in new[] { ("Hammer", "Slot_Hammer"), ("Sledgehammer", "Slot_Sledgehammer"), ("ScrubBrush", "Slot_Mop") })
        {
            Transform s = rack.transform.Find(slot);
            if (s == null) continue;
            GameObject t = Prop(tool, s.position, s.rotation);
            if (t.TryGetComponent(out Rigidbody rb))
            {
                rb.isKinematic = true;
                rb.useGravity = false;
            }
        }
        return true;
    }

    private static List<RoomSpawnPoint> Points(RoomModule room, RoomSpawnPoint.SpawnType type)
    {
        var list = new List<RoomSpawnPoint>();
        foreach (RoomSpawnPoint p in room.GetComponentsInChildren<RoomSpawnPoint>(true)) if (p.type == type) list.Add(p);
        return list;
    }

    /// <summary>Các chỗ trống trên sàn (Prop + FloorTask), kiểm tra va chạm thật.</summary>
    private static List<Vector3> FreeSpots(RoomModule room, int count)
    {
        var result = new List<Vector3>();
        var cands = Points(room, RoomSpawnPoint.SpawnType.Prop).Concat(Points(room, RoomSpawnPoint.SpawnType.FloorTask));
        foreach (RoomSpawnPoint p in cands)
        {
            Vector3 c = p.transform.position;
            if (Physics.CheckBox(c + Vector3.up * 0.3f, new Vector3(0.45f, 0.25f, 0.45f), Quaternion.identity, ~0, QueryTriggerInteraction.Ignore)) continue;
            if (result.Any(r => (r - c).sqrMagnitude < 0.8f)) continue;
            result.Add(c);
            if (result.Count >= count) break;
        }
        return result;
    }

    private static Material oldStainMat;

    /// <summary>Vết bẩn cũ KHÔ, xỉn (không lau được) - để người chơi so sánh với vết ướt.</summary>
    private static void OldStain(Vector3 c)
    {
        if (oldStainMat == null)
        {
            const string path = "Assets/Art/Rooms/Materials/OldStain.mat";
            oldStainMat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (oldStainMat == null)
            {
                oldStainMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                oldStainMat.SetColor("_BaseColor", new Color(0.22f, 0.19f, 0.15f));
                oldStainMat.SetFloat("_Smoothness", 0.02f);
                AssetDatabase.CreateAsset(oldStainMat, path);
            }
        }
        Mesh box = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Art/Lowpoly/Meshes/LP_Box.asset");
        var parent = new GameObject("OldStain (can't clean)").transform;
        parent.SetParent(house, false);
        var rnd = new System.Random(c.GetHashCode());
        for (int i = 0; i < 3; i++)
        {
            var go = new GameObject("Patch");
            go.transform.SetParent(parent, false);
            go.transform.SetPositionAndRotation(c + new Vector3((float)rnd.NextDouble() * 0.4f - 0.2f, 0.003f + i * 0.0008f, (float)rnd.NextDouble() * 0.4f - 0.2f),
                Quaternion.Euler(0f, (float)rnd.NextDouble() * 180f, 0f));
            go.transform.localScale = new Vector3(0.25f + (float)rnd.NextDouble() * 0.35f, 0.002f, 0.2f + (float)rnd.NextDouble() * 0.3f);
            go.AddComponent<MeshFilter>().sharedMesh = box;
            go.AddComponent<MeshRenderer>().sharedMaterial = oldStainMat;
        }
    }

    private static void AddDemolitionX(Transform wall)
    {
        Material red = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Lowpoly/Materials/LP_GlowRed.mat");
        Mesh box = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Art/Lowpoly/Meshes/LP_Box.asset");
        var root = new GameObject("DemolitionMark").transform;
        root.SetParent(wall, false);
        for (int i = 0; i < 2; i++)
        {
            var go = new GameObject("Stroke" + i);
            go.transform.SetParent(root, false);
            go.transform.localPosition = new Vector3(0f, 1.3f, -0.09f);
            go.transform.localRotation = Quaternion.Euler(0f, 0f, i == 0 ? 40f : -40f);
            go.transform.localScale = new Vector3(1.3f, 0.09f, 0.01f);
            go.AddComponent<MeshFilter>().sharedMesh = box;
            go.AddComponent<MeshRenderer>().sharedMaterial = red;
        }
        if (wall.TryGetComponent(out BreakableWall bw))
        {
            // Đập vỡ thì gỡ dấu X (onBroken là UnityEvent lưu được: dùng persistent listener SetActive)
            UnityEditor.Events.UnityEventTools.AddBoolPersistentListener(bw.onBroken, root.gameObject.SetActive, false);
        }
    }

    private static Material noteMat;

    /// <summary>Giấy note vàng dán trên tường: bắn tia từ 'from' theo 'dir' tới tường gần nhất.</summary>
    private static void Note(Vector3 from, Vector3 dir, string text)
    {
        if (!Physics.Raycast(from, dir, out RaycastHit hit, 6f, 1, QueryTriggerInteraction.Ignore))
        {
            Debug.LogWarning($"[TutorialBuilder] Không tìm thấy tường cho note tại {from}");
            return;
        }
        if (noteMat == null)
        {
            const string path = "Assets/Art/Rooms/Materials/TutorialNote.mat";
            noteMat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (noteMat == null)
            {
                noteMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                noteMat.SetColor("_BaseColor", new Color(0.98f, 0.9f, 0.35f));
                noteMat.SetFloat("_Smoothness", 0.1f);
                noteMat.EnableKeyword("_EMISSION");
                noteMat.SetColor("_EmissionColor", new Color(0.18f, 0.16f, 0.05f)); // đọc được cả khi hơi tối
                AssetDatabase.CreateAsset(noteMat, path);
            }
        }

        var note = new GameObject("TutorialNote").transform;
        note.SetParent(house, false);
        note.SetPositionAndRotation(hit.point + hit.normal * 0.07f, Quaternion.LookRotation(-hit.normal, Vector3.up));

        var paper = new GameObject("Paper");
        paper.transform.SetParent(note, false);
        paper.transform.localPosition = new Vector3(0f, 0f, 0.01f);
        paper.transform.localScale = new Vector3(0.8f, 0.95f, 0.01f);
        paper.AddComponent<MeshFilter>().sharedMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Art/Lowpoly/Meshes/LP_Box.asset");
        paper.AddComponent<MeshRenderer>().sharedMaterial = noteMat;

        var pin = new GameObject("Pin");
        pin.transform.SetParent(note, false);
        pin.transform.localPosition = new Vector3(0f, 0.43f, -0.005f);
        pin.transform.localScale = new Vector3(0.03f, 0.03f, 0.02f);
        pin.AddComponent<MeshFilter>().sharedMesh = paper.GetComponent<MeshFilter>().sharedMesh;
        pin.AddComponent<MeshRenderer>().sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Lowpoly/Materials/LP_GlowRed.mat");

        var textGo = new GameObject("Text", typeof(RectTransform));
        textGo.transform.SetParent(note, false);
        textGo.transform.localPosition = new Vector3(0f, 0f, -0.002f);
        var tmp = textGo.AddComponent<TextMeshPro>();
        tmp.rectTransform.sizeDelta = new Vector2(0.7f, 0.85f);
        tmp.text = text;
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 0.3f;
        tmp.fontSizeMax = 1.2f;
        tmp.color = new Color(0.08f, 0.07f, 0.06f);
        tmp.alignment = TextAlignmentOptions.TopLeft;
        tmp.textWrappingMode = TextWrappingModes.Normal;
    }

    private static void SetArray(SerializedProperty prop, Object[] values)
    {
        prop.arraySize = values.Length;
        for (int i = 0; i < values.Length; i++) prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
    }

    private static void AddToBuildSettings(string path)
    {
        var scenes = EditorBuildSettings.scenes.ToList();
        if (scenes.Any(s => s.path == path)) return;
        scenes.Add(new EditorBuildSettingsScene(path, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }
}
