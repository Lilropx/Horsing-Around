using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>
/// Dựng tự động bộ prefab phòng theo đúng quy ước RoomGrid, lưu vào Assets/Prefabs/Rooms.
/// Menu: Tools > Horsing Around > Rooms > Build Sample Room Modules.
///
/// Mỗi phòng gồm:
///   Geometry/    sàn + các đoạn tường (chừa lỗ cửa) + "trang phục" tường (len chân, ốp, gạch, gờ trần, cột, xà)
///   Ceiling      trần
///   Doorways/    Doorway + lanh tô (Lintel) + tấm bịt (SealedWall) + OpenVisuals (ngưỡng + nẹp cửa)
///   Lights/      đèn trần có FlickerLight + SafeLight
///   Furniture/   đồ nội thất theo chủ đề phòng (LowPolyLivingRoomPack + Assets/Prefabs/Furniture)
///   SpawnPoints/ các RoomSpawnPoint cho Director, chỉ đặt ở chỗ còn trống (không đè đồ / chắn cửa)
///
/// Prefab của LowPolyLivingRoomPack nhỏ hơn thực tế (~1/3.5) nên được phóng to PackScale lần.
/// Đồ còn thiếu (giường, toilet, bếp...) do FurnitureGenerator dựng tạm.
/// </summary>
public static class RoomModuleBuilder
{
    private const string Folder = "Assets/Prefabs/Rooms";
    private const string MeshFolder = Folder + "/Meshes";
    private const string SetPath = Folder + "/DefaultRoomSet.asset";
    private const string PackFolder = "Assets/LowPolyLivingRoomPack/Prefabs";
    private const string TexFolder = "Assets/Art/Rooms/Textures";

    private const float TextureMeters = 2f;
    private const float PackScale = 3.5f;   // đồ lớn của pack
    private const float DecorScale = 2.2f;  // đồ nhỏ để bàn (sách, cốc, bình...)

    // Prefab phòng cũ (trước khi có chủ đề) -> xoá khi dựng lại
    private static readonly string[] LegacyRooms = { "Room_Small", "Room_Medium", "Room_Long", "Room_Large" };

    private enum Edge { North, East, South, West }

    [Flags]
    private enum WallStyle
    {
        Plain = 0,
        Baseboard = 1,   // len chân tường
        Wainscot = 2,    // ốp chân tường cao 1m + nẹp ngang
        Panels = 4,      // ốp có nẹp đứng (kiểu tủ gỗ cổ)
        Tile = 8,        // gạch ốp cao 1.4m (bếp, tắm)
        Crown = 16,      // gờ trần
        Pilasters = 32,  // cột ốp tường ở ranh giới các ô
        Beams = 64,      // xà gỗ trần
    }

    private enum FloorKind { Plain, Wood, Tile }

    private struct DoorDef
    {
        public Edge edge;
        public int cell;
        public DoorDef(Edge e, int c) { edge = e; cell = c; }
    }

    private class RoomDef
    {
        public string name;
        public RoomModule.RoomCategory category;
        public RoomModule.RoomTheme theme;
        public Vector2Int cells;
        public float weight = 1f;
        public int minDepth;
        public int maxDepth = 99;
        public int maxPerLevel;
        public DoorDef[] doors;
        public bool fuseBox; // gắn cầu dao lên tường Bắc
        public WallStyle style = WallStyle.Baseboard;
        public FloorKind floor = FloorKind.Wood;
        public Action<Layout> layout;
    }

    private static DoorDef D(Edge e, int cell) => new DoorDef(e, cell);

    private const WallStyle Classic = WallStyle.Baseboard | WallStyle.Wainscot | WallStyle.Crown;

    // Ô cửa: N/S đếm theo trục X (trái -> phải), E/W đếm theo trục Z (sau -> trước)
    private static readonly RoomDef[] Defs =
    {
        new RoomDef { name = "Start_Foyer", category = RoomModule.RoomCategory.Start, theme = RoomModule.RoomTheme.Foyer,
            cells = new Vector2Int(2, 2), maxPerLevel = 1, doors = new[] { D(Edge.North, 0), D(Edge.East, 1), D(Edge.West, 1) },
            style = Classic | WallStyle.Pilasters, layout = Foyer },

        new RoomDef { name = "Corridor_Straight", category = RoomModule.RoomCategory.Corridor, theme = RoomModule.RoomTheme.Hallway,
            cells = new Vector2Int(1, 2), weight = 3f, doors = new[] { D(Edge.South, 0), D(Edge.North, 0) },
            style = WallStyle.Baseboard | WallStyle.Wainscot, layout = HallStraight },

        new RoomDef { name = "Corridor_Corner", category = RoomModule.RoomCategory.Corridor, theme = RoomModule.RoomTheme.Hallway,
            cells = new Vector2Int(1, 1), weight = 2f, doors = new[] { D(Edge.South, 0), D(Edge.East, 0) },
            style = WallStyle.Baseboard | WallStyle.Wainscot, layout = HallCorner },

        new RoomDef { name = "Corridor_T", category = RoomModule.RoomCategory.Corridor, theme = RoomModule.RoomTheme.Hallway,
            cells = new Vector2Int(1, 1), weight = 1.5f, doors = new[] { D(Edge.South, 0), D(Edge.East, 0), D(Edge.West, 0) },
            style = WallStyle.Baseboard | WallStyle.Wainscot, layout = HallT },

        new RoomDef { name = "Corridor_Cross", category = RoomModule.RoomCategory.Corridor, theme = RoomModule.RoomTheme.Hallway,
            cells = new Vector2Int(1, 1), weight = 0.5f, minDepth = 1,
            doors = new[] { D(Edge.South, 0), D(Edge.North, 0), D(Edge.East, 0), D(Edge.West, 0) },
            style = WallStyle.Baseboard | WallStyle.Crown, layout = HallCross },

        new RoomDef { name = "Room_LivingRoom", category = RoomModule.RoomCategory.Room, theme = RoomModule.RoomTheme.LivingRoom,
            cells = new Vector2Int(2, 2), weight = 2f, maxPerLevel = 2, doors = new[] { D(Edge.South, 0), D(Edge.North, 1), D(Edge.East, 0) },
            style = Classic | WallStyle.Panels, layout = LivingRoom },

        new RoomDef { name = "Room_Bedroom", category = RoomModule.RoomCategory.Room, theme = RoomModule.RoomTheme.Bedroom,
            cells = new Vector2Int(2, 2), weight = 1.5f, maxPerLevel = 2, doors = new[] { D(Edge.South, 0), D(Edge.East, 1) },
            style = WallStyle.Baseboard | WallStyle.Crown, layout = Bedroom },

        new RoomDef { name = "Room_BedroomSmall", category = RoomModule.RoomCategory.Room, theme = RoomModule.RoomTheme.Bedroom,
            cells = new Vector2Int(1, 2), weight = 1.2f, maxPerLevel = 2, doors = new[] { D(Edge.South, 0) },
            style = WallStyle.Baseboard, layout = BedroomSmall },

        new RoomDef { name = "Room_Bathroom", category = RoomModule.RoomCategory.Room, theme = RoomModule.RoomTheme.Bathroom,
            cells = new Vector2Int(1, 1), weight = 1.5f, maxPerLevel = 2, doors = new[] { D(Edge.South, 0) },
            style = WallStyle.Tile, floor = FloorKind.Tile, layout = Bathroom },

        new RoomDef { name = "Room_Kitchen", category = RoomModule.RoomCategory.Room, theme = RoomModule.RoomTheme.Kitchen,
            cells = new Vector2Int(2, 1), weight = 1.2f, maxPerLevel = 1, doors = new[] { D(Edge.South, 0), D(Edge.East, 0) },
            style = WallStyle.Tile | WallStyle.Crown, floor = FloorKind.Tile, layout = Kitchen },

        new RoomDef { name = "Room_Study", category = RoomModule.RoomCategory.Room, theme = RoomModule.RoomTheme.Study,
            cells = new Vector2Int(1, 1), weight = 1f, maxPerLevel = 1, doors = new[] { D(Edge.South, 0) },
            style = WallStyle.Baseboard | WallStyle.Wainscot | WallStyle.Panels | WallStyle.Beams, layout = Study },

        new RoomDef { name = "Room_Storage", category = RoomModule.RoomCategory.Room, theme = RoomModule.RoomTheme.Storage,
            cells = new Vector2Int(1, 3), weight = 1f, minDepth = 1, maxPerLevel = 1, doors = new[] { D(Edge.South, 0), D(Edge.West, 2) },
            style = WallStyle.Baseboard | WallStyle.Pilasters | WallStyle.Beams, floor = FloorKind.Plain, layout = Storage },

        new RoomDef { name = "Room_LivingDining", category = RoomModule.RoomCategory.Room, theme = RoomModule.RoomTheme.Dining,
            cells = new Vector2Int(3, 2), weight = 1f, minDepth = 2, maxPerLevel = 1,
            doors = new[] { D(Edge.South, 1), D(Edge.North, 0), D(Edge.North, 2), D(Edge.West, 0), D(Edge.East, 1) },
            style = Classic | WallStyle.Pilasters | WallStyle.Beams, layout = LivingDining },

        // Phòng kỹ thuật có cầu dao. Special + weight 0: chỉ xuất hiện qua LevelGenerator.requiredRooms
        new RoomDef { name = "Special_FuseBoxRoom", category = RoomModule.RoomCategory.Special, theme = RoomModule.RoomTheme.Utility,
            cells = new Vector2Int(1, 1), weight = 0f, minDepth = 2, maxPerLevel = 1, fuseBox = true, doors = new[] { D(Edge.South, 0) },
            style = WallStyle.Baseboard | WallStyle.Beams, floor = FloorKind.Plain, layout = Utility },
    };

    private static Material wallMat, lowerMat, tileMat, trimMat, ceilingMat, beamMat, darkMat, stoneMat, chromeMat;
    private static Material plainFloorMat, woodFloorMat, tileFloorMat;
    private static readonly Dictionary<string, Mesh> MeshCache = new Dictionary<string, Mesh>();

    // ------------------------------------------------------------------ Menu

    [MenuItem("Tools/Horsing Around/Rooms/Build Sample Room Modules")]
    private static void BuildMenu()
    {
        bool anyExists = false;
        foreach (RoomDef def in Defs)
        {
            if (File.Exists(PrefabPath(def))) { anyExists = true; break; }
        }

        if (anyExists && !EditorUtility.DisplayDialog(
                "Dựng phòng mẫu",
                $"Một số prefab trong {Folder} đã tồn tại và sẽ bị GHI ĐÈ (mọi chỉnh sửa tay trên chúng sẽ mất). Tiếp tục?",
                "Ghi đè", "Huỷ"))
            return;

        int count = BuildAll();
        EditorUtility.DisplayDialog("Dựng phòng mẫu", $"Đã tạo {count} prefab phòng trong {Folder}.", "OK");
    }

    [MenuItem("Tools/Horsing Around/Rooms/Validate Room Prefabs")]
    private static void ValidateMenu()
    {
        string[] guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" });
        int checkedCount = 0, bad = 0;
        var problems = new List<string>();

        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null || !prefab.TryGetComponent(out RoomModule room)) continue;

            checkedCount++;
            problems.Clear();
            RoomModuleEditor.Validate(room, problems);
            if (problems.Count > 0)
            {
                bad++;
                Debug.LogWarning($"[Rooms] {path}:\n- {string.Join("\n- ", problems)}", prefab);
            }
        }

        Debug.Log($"[Rooms] Đã kiểm tra {checkedCount} phòng, {bad} phòng có vấn đề.");
    }

    // ------------------------------------------------------------------ Dựng

    /// <summary>Dựng toàn bộ phòng mẫu (ghi đè nếu đã có). Trả về số prefab đã tạo.</summary>
    public static int BuildAll()
    {
        EnsureFolder(Folder);
        // Thư mục Meshes chỉ chứa mesh do công cụ này sinh ra: xoá đi để không sót mesh cũ không dùng tới
        if (AssetDatabase.IsValidFolder(MeshFolder)) AssetDatabase.DeleteAsset(MeshFolder);
        EnsureFolder(MeshFolder);
        foreach (string legacy in LegacyRooms)
        {
            string p = $"{Folder}/{legacy}.prefab";
            if (File.Exists(p)) AssetDatabase.DeleteAsset(p);
        }

        FurnitureGenerator.GenerateAll();

        // Màu phẳng / texture xám. RoomPainter đổi màu từng phòng lúc chơi bằng MaterialPropertyBlock
        wallMat = FlatMaterial(RoomPainter.WallMaterialName, new Color(0.78f, 0.74f, 0.66f), 0.05f);
        lowerMat = FlatMaterial(RoomPainter.WallLowerMaterialName, new Color(0.56f, 0.5f, 0.42f), 0.15f);
        trimMat = FlatMaterial(RoomPainter.TrimMaterialName, new Color(0.9f, 0.88f, 0.82f), 0.3f);
        ceilingMat = FlatMaterial(RoomPainter.CeilingMaterialName, new Color(0.6f, 0.58f, 0.54f), 0.02f);
        plainFloorMat = FlatMaterial(RoomPainter.FloorMaterialName, new Color(0.45f, 0.33f, 0.22f), 0.25f);
        woodFloorMat = FlatMaterial(RoomPainter.FloorWoodMaterialName, new Color(0.62f, 0.44f, 0.28f), 0.3f, WoodTexture());
        tileFloorMat = FlatMaterial(RoomPainter.FloorTileMaterialName, new Color(0.86f, 0.84f, 0.8f), 0.55f, FloorTileTexture());
        tileMat = FlatMaterial(RoomPainter.WallTileMaterialName, new Color(0.92f, 0.92f, 0.9f), 0.7f, WallTileTexture());
        beamMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Lowpoly/Materials/LP_DarkWood.mat") ?? trimMat;
        darkMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Lowpoly/Materials/LP_Black.mat") ?? beamMat;
        chromeMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Art/Lowpoly/Materials/LP_Chrome.mat") ?? trimMat;
        stoneMat = FlatMaterial("Room_Stone", new Color(0.42f, 0.4f, 0.38f), 0.2f);
        MeshCache.Clear();

        var built = new List<RoomModule>();
        var problems = new List<string>();

        try
        {
            for (int i = 0; i < Defs.Length; i++)
            {
                EditorUtility.DisplayProgressBar("Dựng phòng mẫu", Defs[i].name, (float)i / Defs.Length);
                BuildRoomPrefab(Defs[i], problems);
            }
        }
        finally
        {
            EditorUtility.ClearProgressBar();
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        foreach (RoomDef def in Defs)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath(def));
            if (prefab != null && prefab.TryGetComponent(out RoomModule room)) built.Add(room);
        }

        CreateOrUpdateSet(built);

        if (problems.Count > 0)
            Debug.LogWarning("[Rooms] Có vấn đề khi dựng:\n- " + string.Join("\n- ", problems));

        Debug.Log($"[Rooms] Đã dựng {built.Count} prefab phòng trong {Folder}.");
        return built.Count;
    }

    private static string PrefabPath(RoomDef def) => $"{Folder}/{def.name}.prefab";

    private static void BuildRoomPrefab(RoomDef def, List<string> problems)
    {
        float c = RoomGrid.CellSize;
        float h = RoomGrid.WallHeight;
        float w = def.cells.x * c;
        float d = def.cells.y * c;

        var root = new GameObject(def.name);
        try
        {
            RoomModule room = root.AddComponent<RoomModule>();
            room.EditorSetup(def.category, def.cells, def.weight, def.minDepth, def.maxDepth, def.maxPerLevel);
            room.EditorSetTheme(def.theme);

            Transform geometry = Child(root.transform, "Geometry");
            Transform doorsRoot = Child(root.transform, "Doorways");
            Transform lightsRoot = Child(root.transform, "Lights");
            Transform furniture = Child(root.transform, "Furniture");
            Transform spawnRoot = Child(root.transform, "SpawnPoints");

            var L = new Layout(def, root.transform, furniture, w, d, problems);

            // Sàn + trần
            Material floorMat = def.floor switch
            {
                FloorKind.Wood => woodFloorMat,
                FloorKind.Tile => tileFloorMat,
                _ => plainFloorMat,
            };
            L.floorMat = floorMat;
            Box(geometry, "Floor", new Vector3(0f, -0.05f, 0f), new Vector3(w, 0.1f, d), floorMat);
            Transform ceiling = Box(root.transform, "Ceiling", new Vector3(0f, h + 0.05f, 0f), new Vector3(w, 0.1f, d), ceilingMat);
            ceiling.gameObject.AddComponent<Unity.AI.Navigation.NavMeshModifier>().ignoreFromBuild = true; // không bake NavMesh trên nóc

            // Tường + cửa + trang phục tường theo từng cạnh
            foreach (Edge edge in AllEdges)
                BuildEdge(L, edge, geometry, doorsRoot);
            if ((def.style & WallStyle.Crown) != 0)
            {
                foreach (Edge edge in AllEdges) Crown(L, edge, geometry);
            }

            // Đèn
            bool big = def.cells.x * def.cells.y >= 6;
            bool shadows = def.category != RoomModule.RoomCategory.Corridor;
            var lightPositions = new List<Vector3>();
            if (big)
            {
                bool alongX = def.cells.x >= def.cells.y;
                Vector3 off = alongX ? new Vector3(w * 0.25f, 0f, 0f) : new Vector3(0f, 0f, d * 0.25f);
                float range = Mathf.Max(w, d) * 0.5f + 1.5f;
                lightPositions.Add(AddLight(lightsRoot, spawnRoot, "CeilingLight_A", -off, range, shadows));
                lightPositions.Add(AddLight(lightsRoot, spawnRoot, "CeilingLight_B", off, range, shadows));
            }
            else
            {
                lightPositions.Add(AddLight(lightsRoot, spawnRoot, "CeilingLight", Vector3.zero, Mathf.Max(w, d) * 0.75f + 1f, shadows));
            }

            if ((def.style & WallStyle.Beams) != 0) Beams(L, geometry, lightPositions);

            // Cầu dao trước đồ đạc để layout chừa chỗ
            if (def.fuseBox)
            {
                // Gắn lên mặt trong tường Bắc. Quy ước prefab: +Z hướng vào tường
                GameObject fusePrefab = LevelPropsGenerator.EnsureFuseBox();
                if (fusePrefab != null)
                {
                    var fuse = (GameObject)PrefabUtility.InstantiatePrefab(fusePrefab, root.transform);
                    fuse.transform.localPosition = new Vector3(0f, 0f, d * 0.5f - RoomGrid.WallThickness);
                    fuse.transform.localRotation = Quaternion.identity;
                    L.UseWall(Edge.North, -0.9f, 0.9f);
                    L.AddSolid(new Rect(-0.6f, d * 0.5f - RoomGrid.WallThickness - 0.5f, 1.2f, 0.5f));
                }
                else problems.Add($"{def.name}: không tạo được prefab FuseBox.");

                // Phòng cầu dao "phát sáng": đèn khẩn cấp đỏ trên cửa (cửa ở cạnh Nam)
                AddEmergencyBeacon(root.transform, new Vector3(0f, RoomGrid.DoorHeight + 0.25f, -d * 0.5f + RoomGrid.WallThickness + 0.25f));
                AddEmergencyBeacon(root.transform, new Vector3(0.6f, 2.5f, d * 0.5f - RoomGrid.WallThickness - 0.3f));
            }

            // Đồ nội thất
            def.layout?.Invoke(L);

            // Điểm spawn chỉ đặt ở chỗ trống
            PlaceSpawnPoints(L, spawnRoot);

            room.EditorCollectReferences();

            var roomProblems = new List<string>();
            RoomModuleEditor.Validate(room, roomProblems);
            foreach (string p in roomProblems) problems.Add($"{def.name}: {p}");

            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath(def));
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static readonly Edge[] AllEdges = { Edge.North, Edge.East, Edge.South, Edge.West };

    // ================================================================== Tường

    private static Vector3 Outward(Edge e) => e switch
    {
        Edge.North => Vector3.forward,
        Edge.South => Vector3.back,
        Edge.East => Vector3.right,
        _ => Vector3.left,
    };

    private static bool IsNS(Edge e) => e == Edge.North || e == Edge.South;

    private static void BuildEdge(Layout L, Edge edge, Transform geometry, Transform doorsRoot)
    {
        RoomDef def = L.def;
        float c = RoomGrid.CellSize;
        float t = RoomGrid.WallThickness;
        float dw = RoomGrid.DoorWidth;

        bool ns = IsNS(edge);
        Vector3 outward = Outward(edge);
        Vector3 along = ns ? Vector3.right : Vector3.forward;
        float halfOut = L.HalfOut(edge);
        float length = L.Length(edge);
        int cellCount = ns ? def.cells.x : def.cells.y;

        // Tường N/S chạy hết chiều dài, tường E/W chừa góc để không chồng lên N/S
        float start = -length * 0.5f + (ns ? 0f : t);
        float end = length * 0.5f - (ns ? 0f : t);
        float innerA = -length * 0.5f + t, innerB = length * 0.5f - t;

        // Các ô có cửa trên cạnh này
        var doorCells = new List<int>();
        foreach (DoorDef door in def.doors)
        {
            if (door.edge == edge && door.cell >= 0 && door.cell < cellCount) doorCells.Add(door.cell);
        }
        doorCells.Sort();

        // Tường: các đoạn nằm giữa những lỗ cửa
        float cursor = start;
        int segment = 0;
        foreach (int cell in doorCells)
        {
            float center = -length * 0.5f + c * (cell + 0.5f);
            float gapA = center - dw * 0.5f, gapB = center + dw * 0.5f;
            WallSegment(geometry, edge, segment++, cursor, gapA, outward, along, halfOut, ns);
            Dress(L, edge, geometry, Mathf.Max(cursor, innerA), gapA, cursor <= innerA + 0.01f, false);
            cursor = gapB;

            Transform sealedWall = BuildDoorway(L, doorsRoot, edge, cell, outward * halfOut + along * center, outward);
            // Tấm bịt cửa cũng mặc đồ như tường (len chân, ốp...) để không lộ lỗ khi cửa đóng
            var tmp = new GameObject("SealedDressing").transform;
            tmp.SetParent(geometry, false);
            Dress(L, edge, tmp, gapA, gapB, false, false);
            tmp.SetParent(sealedWall, true);

            L.AddDoor(edge, center);
        }
        WallSegment(geometry, edge, segment, cursor, end, outward, along, halfOut, ns);
        Dress(L, edge, geometry, Mathf.Max(cursor, innerA), Mathf.Min(end, innerB), cursor <= innerA + 0.01f, true);

        if ((def.style & WallStyle.Pilasters) != 0)
        {
            for (int k = 1; k < cellCount; k++)
            {
                float a = -length * 0.5f + c * k;
                bool nearDoor = false;
                foreach (int cell in doorCells)
                {
                    if (Mathf.Abs(-length * 0.5f + c * (cell + 0.5f) - a) < dw * 0.5f + 0.5f) nearDoor = true;
                }
                if (!nearDoor) Pilaster(L, edge, geometry, a);
            }
        }
    }

    private static void WallSegment(Transform parent, Edge edge, int index, float a, float b,
        Vector3 outward, Vector3 along, float halfOut, bool ns)
    {
        float len = b - a;
        if (len < 0.01f) return;

        float h = RoomGrid.WallHeight;
        float t = RoomGrid.WallThickness;

        Vector3 pos = outward * (halfOut - t * 0.5f) + along * ((a + b) * 0.5f) + Vector3.up * (h * 0.5f);
        Vector3 size = ns ? new Vector3(len, h, t) : new Vector3(t, h, len);
        Box(parent, $"Wall_{edge}_{index}", pos, size, wallMat);
    }

    /// <summary>Một dải ốp sát mặt trong tường, từ along a..b, cao y0..y1, nhô vào phòng 'depth'.</summary>
    private static void Strip(Layout L, Edge edge, Transform parent, string name, float a, float b, float y0, float y1,
        float depth, Material mat, bool cornerA, bool cornerB)
    {
        // Tường E/W lùi khỏi góc bằng độ nhô để không chồng lên dải của tường N/S
        if (!IsNS(edge))
        {
            if (cornerA) a += depth;
            if (cornerB) b -= depth;
        }
        float len = b - a;
        if (len < 0.02f || y1 - y0 < 0.005f) return;

        Vector3 outward = Outward(edge);
        Vector3 along = IsNS(edge) ? Vector3.right : Vector3.forward;
        float inner = L.Inner(edge);
        Vector3 pos = outward * (inner - depth * 0.5f) + along * ((a + b) * 0.5f) + Vector3.up * ((y0 + y1) * 0.5f);
        Vector3 size = IsNS(edge) ? new Vector3(len, y1 - y0, depth) : new Vector3(depth, y1 - y0, len);
        Box(parent, name, pos, size, mat, collider: false);
    }

    /// <summary>Len chân / ốp / gạch cho một đoạn tường (phần dưới, không gồm gờ trần).</summary>
    private static void Dress(Layout L, Edge edge, Transform parent, float a, float b, bool cornerA, bool cornerB)
    {
        if (b - a < 0.02f) return;
        WallStyle s = L.def.style;

        float panelDepth = 0f;
        if ((s & WallStyle.Tile) != 0)
        {
            Strip(L, edge, parent, "Tile", a, b, 0f, 1.4f, 0.015f, tileMat, cornerA, cornerB);
            Strip(L, edge, parent, "TileCap", a, b, 1.38f, 1.44f, 0.035f, trimMat, cornerA, cornerB);
            panelDepth = 0.015f;
        }
        else if ((s & (WallStyle.Wainscot | WallStyle.Panels)) != 0)
        {
            Strip(L, edge, parent, "Wainscot", a, b, 0f, 1.0f, 0.02f, lowerMat, cornerA, cornerB);
            Strip(L, edge, parent, "ChairRail", a, b, 0.97f, 1.04f, 0.045f, trimMat, cornerA, cornerB);
            panelDepth = 0.02f;

            if ((s & WallStyle.Panels) != 0)
            {
                // Nẹp đứng chia ô ốp gỗ
                int n = Mathf.Max(1, Mathf.RoundToInt((b - a) / 0.75f));
                float step = (b - a) / n;
                for (int i = 1; i < n; i++)
                {
                    float x = a + step * i;
                    Strip(L, edge, parent, "Stile", x - 0.03f, x + 0.03f, 0.14f, 0.97f, 0.035f, trimMat, false, false);
                }
                Strip(L, edge, parent, "PanelRail", a, b, 0.5f, 0.55f, 0.03f, trimMat, cornerA, cornerB);
            }
        }

        if ((s & WallStyle.Baseboard) != 0)
            Strip(L, edge, parent, "Baseboard", a, b, 0f, 0.14f, panelDepth + 0.025f, trimMat, cornerA, cornerB);
    }

    private static void Crown(Layout L, Edge edge, Transform parent)
    {
        float t = RoomGrid.WallThickness;
        float half = L.Length(edge) * 0.5f;
        float h = RoomGrid.WallHeight;
        Strip(L, edge, parent, "Crown", -half + t, half - t, h - 0.14f, h, 0.05f, trimMat, true, true);
        Strip(L, edge, parent, "CrownLip", -half + t, half - t, h - 0.17f, h - 0.13f, 0.08f, trimMat, true, true);
    }

    private static void Pilaster(Layout L, Edge edge, Transform parent, float along)
    {
        float h = RoomGrid.WallHeight;
        Vector3 outward = Outward(edge);
        Vector3 alongAxis = IsNS(edge) ? Vector3.right : Vector3.forward;
        float inner = L.Inner(edge);

        void Part(string name, float width, float y0, float y1, float depth, Material mat, bool col)
        {
            Vector3 pos = outward * (inner - depth * 0.5f) + alongAxis * along + Vector3.up * ((y0 + y1) * 0.5f);
            Vector3 size = IsNS(edge) ? new Vector3(width, y1 - y0, depth) : new Vector3(depth, y1 - y0, width);
            Box(parent, name, pos, size, mat, col);
        }

        Part($"Pilaster_{edge}", 0.36f, 0f, h, 0.14f, wallMat, true);
        Part("PilasterBase", 0.44f, 0f, 0.24f, 0.18f, trimMat, false);
        Part("PilasterCap", 0.44f, h - 0.32f, h - 0.2f, 0.18f, trimMat, false);
        L.UseWall(edge, along - 0.3f, along + 0.3f);
        L.AddSolid(L.WallRect(edge, along, 0.44f, 0.2f));
    }

    private static void Beams(Layout L, Transform parent, List<Vector3> lights)
    {
        float h = RoomGrid.WallHeight;
        float t = RoomGrid.WallThickness;
        float innerW = L.w - t * 2f;
        for (float z = -L.d * 0.5f + 1f; z < L.d * 0.5f - 0.8f; z += 2f)
        {
            bool hitsLight = false;
            foreach (Vector3 lp in lights)
            {
                if (Mathf.Abs(lp.z - z) < 0.5f) hitsLight = true;
            }
            if (hitsLight) continue;
            Box(parent, "Beam", new Vector3(0f, h - 0.11f, z), new Vector3(innerW, 0.22f, 0.24f), beamMat, collider: false);
        }
    }

    private static Transform BuildDoorway(Layout L, Transform parent, Edge edge, int cell, Vector3 localPos, Vector3 outward)
    {
        float h = RoomGrid.WallHeight;
        float t = RoomGrid.WallThickness;
        float dw = RoomGrid.DoorWidth;
        float dh = RoomGrid.DoorHeight;

        var go = new GameObject($"Doorway_{edge}_{cell}");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.LookRotation(outward, Vector3.up);

        // Không gian local của Doorway: X = dọc theo tường, Z = ra ngoài, nên tường nằm ở z = -t/2
        Box(go.transform, "Lintel", new Vector3(0f, (dh + h) * 0.5f, -t * 0.5f), new Vector3(dw, h - dh, t), wallMat);

        GameObject sealedWall = Box(go.transform, "SealedWall", new Vector3(0f, dh * 0.5f, -t * 0.5f), new Vector3(dw, dh, t), wallMat).gameObject;

        Transform open = Child(go.transform, "OpenVisuals");
        Box(open, "Threshold", new Vector3(0f, 0.005f, -t * 0.5f), new Vector3(dw, 0.01f, t), L.floorMat, collider: false);
        // Nẹp khung cửa phía trong phòng
        const float cw = 0.09f, cd = 0.05f;
        Box(open, "Casing_L", new Vector3(-dw * 0.5f - cw * 0.5f, (dh + cw) * 0.5f, -t - cd * 0.5f), new Vector3(cw, dh + cw, cd), trimMat, collider: false);
        Box(open, "Casing_R", new Vector3(dw * 0.5f + cw * 0.5f, (dh + cw) * 0.5f, -t - cd * 0.5f), new Vector3(cw, dh + cw, cd), trimMat, collider: false);
        Box(open, "Casing_Top", new Vector3(0f, dh + cw * 0.5f, -t - cd * 0.5f), new Vector3(dw + cw * 2f, cw, cd), trimMat, collider: false);
        Box(open, "Jamb_L", new Vector3(-dw * 0.5f + 0.01f, dh * 0.5f, -t * 0.5f), new Vector3(0.02f, dh, t), trimMat, collider: false);
        Box(open, "Jamb_R", new Vector3(dw * 0.5f - 0.01f, dh * 0.5f, -t * 0.5f), new Vector3(0.02f, dh, t), trimMat, collider: false);
        Box(open, "Jamb_Top", new Vector3(0f, dh - 0.01f, -t * 0.5f), new Vector3(dw, 0.02f, t), trimMat, collider: false);
        open.gameObject.SetActive(false);

        Doorway door = go.AddComponent<Doorway>();
        door.EditorSetup(Doorway.DoorwayType.Standard, new Vector2(dw, dh),
            new[] { open.gameObject }, new[] { sealedWall });
        return sealedWall.transform;
    }

    // ================================================================== Layout (đặt đồ)

    private class Layout
    {
        public readonly RoomDef def;
        public readonly Transform root, furniture;
        public readonly float w, d;
        public readonly List<string> problems;
        public Material floorMat;

        private readonly List<Rect> solids = new List<Rect>();
        private readonly List<Rect> doorZones = new List<Rect>();
        private readonly List<(Edge edge, float a, float b)> wallUse = new List<(Edge, float, float)>();

        public Layout(RoomDef def, Transform root, Transform furniture, float w, float d, List<string> problems)
        {
            this.def = def; this.root = root; this.furniture = furniture;
            this.w = w; this.d = d; this.problems = problems;
        }

        public float HalfOut(Edge e) => IsNS(e) ? d * 0.5f : w * 0.5f;
        public float Length(Edge e) => IsNS(e) ? w : d;
        /// <summary>Khoảng cách từ tâm phòng tới mặt trong của tường.</summary>
        public float Inner(Edge e) => HalfOut(e) - RoomGrid.WallThickness;

        public float MinX => -w * 0.5f + RoomGrid.WallThickness;
        public float MaxX => w * 0.5f - RoomGrid.WallThickness;
        public float MinZ => -d * 0.5f + RoomGrid.WallThickness;
        public float MaxZ => d * 0.5f - RoomGrid.WallThickness;

        /// <summary>Hình chữ nhật (XZ) sát mặt trong tường, rộng 'width' dọc tường, sâu 'depth' vào phòng.</summary>
        public Rect WallRect(Edge e, float along, float width, float depth)
        {
            float inner = Inner(e);
            switch (e)
            {
                case Edge.North: return new Rect(along - width * 0.5f, inner - depth, width, depth);
                case Edge.South: return new Rect(along - width * 0.5f, -inner, width, depth);
                case Edge.East: return new Rect(inner - depth, along - width * 0.5f, depth, width);
                default: return new Rect(-inner, along - width * 0.5f, depth, width);
            }
        }

        public void AddDoor(Edge e, float along)
        {
            // Vùng trước cửa phải trống: rộng hơn cửa 0.3m mỗi bên, sâu 1.4m
            doorZones.Add(WallRect(e, along, RoomGrid.DoorWidth + 0.6f, 1.4f));
            UseWall(e, along - RoomGrid.DoorWidth * 0.5f - 0.15f, along + RoomGrid.DoorWidth * 0.5f + 0.15f);
        }

        public void AddSolid(Rect r) => solids.Add(r);
        public void UseWall(Edge e, float a, float b) => wallUse.Add((e, a, b));

        public bool InDoorZone(Rect r)
        {
            foreach (Rect z in doorZones)
            {
                if (z.Overlaps(r)) return true;
            }
            return false;
        }

        public bool HitsSolid(Rect r)
        {
            foreach (Rect s in solids)
            {
                if (s.Overlaps(r)) return true;
            }
            return false;
        }

        public bool WallUsed(Edge e, float a, float b)
        {
            foreach (var u in wallUse)
            {
                if (u.edge == e && u.a < b && u.b > a) return true;
            }
            return false;
        }

        public bool FreeSpot(Vector2 p, float r, bool avoidDoors)
        {
            if (p.x - r < MinX || p.x + r > MaxX || p.y - r < MinZ || p.y + r > MaxZ) return false;
            var rect = new Rect(p.x - r, p.y - r, r * 2f, r * 2f);
            if (HitsSolid(rect)) return false;
            return !avoidDoors || !InDoorZone(rect);
        }

        // -------------------------------------------------------------- Đặt prefab

        private GameObject Spawn(string name, float scale)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{PackFolder}/{name}.prefab");
            bool pack = prefab != null;
            if (prefab == null) prefab = FurnitureGenerator.Load(name);
            if (prefab == null)
            {
                problems.Add($"{def.name}: thiếu prefab '{name}'");
                return null;
            }

            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, furniture);
            float s = scale > 0f ? scale : pack ? PackScale : 1f;
            go.transform.localScale = prefab.transform.localScale * s;
            return go;
        }

        private static Bounds RB(GameObject go)
        {
            Renderer[] rs = go.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            Bounds b = rs[0].bounds;
            foreach (Renderer r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        private static Rect Footprint(Bounds b) => new Rect(b.min.x, b.min.z, b.size.x, b.size.z);

        /// <summary>Kiểm tra va chạm, thêm collider; trả về null nếu đồ chắn cửa (đã xoá).</summary>
        private Placed Finish(GameObject go, string name, bool solid, bool collider)
        {
            Bounds b = RB(go);
            if (solid)
            {
                Rect fp = Footprint(b);
                if (InDoorZone(fp))
                {
                    problems.Add($"{def.name}: '{name}' chắn lối vào cửa -> bỏ");
                    Object.DestroyImmediate(go);
                    return null;
                }
                if (HitsSolid(new Rect(fp.x + 0.02f, fp.y + 0.02f, fp.width - 0.04f, fp.height - 0.04f)))
                    problems.Add($"{def.name}: '{name}' chồng lên đồ khác");
                solids.Add(fp);
            }

            if (collider && go.GetComponent<Collider>() == null) FitCollider(go, b);
            go.isStatic = false;
            return new Placed { go = go, bounds = b };
        }

        private static float EdgeYaw(Edge e) => e switch
        {
            Edge.North => 180f, // mặt trước (+Z) quay vào phòng
            Edge.South => 0f,
            Edge.East => -90f,
            _ => 90f,
        };

        /// <summary>Đồ đứng sát tường, lưng chạm tường, mặt quay vào phòng.</summary>
        public Placed Against(string name, Edge e, float along, float y = 0f, float scale = -1f,
            float gap = 0.05f, bool solid = true, bool collider = true, float inset = 0f)
        {
            GameObject go = Spawn(name, scale);
            if (go == null) return null;
            go.transform.localRotation = Quaternion.Euler(0f, EdgeYaw(e), 0f);
            go.transform.localPosition = Vector3.zero;

            Bounds b = RB(go);
            float wall = Inner(e) - gap - inset;
            Vector3 delta = Vector3.up * (y - b.min.y);
            switch (e)
            {
                case Edge.North: delta += new Vector3(along - b.center.x, 0f, wall - b.max.z); break;
                case Edge.South: delta += new Vector3(along - b.center.x, 0f, -wall - b.min.z); break;
                case Edge.East: delta += new Vector3(wall - b.max.x, 0f, along - b.center.z); break;
                default: delta += new Vector3(-wall - b.min.x, 0f, along - b.center.z); break;
            }
            go.transform.localPosition += delta;

            Placed p = Finish(go, name, solid, collider);
            if (p != null)
            {
                Bounds pb = p.bounds;
                float a = IsNS(e) ? pb.min.x : pb.min.z;
                float bb = IsNS(e) ? pb.max.x : pb.max.z;
                UseWall(e, a, bb);
            }
            return p;
        }

        /// <summary>Đồ treo tường (tranh, gương, đồng hồ), tâm ở độ cao yCenter.</summary>
        public Placed Mount(string name, Edge e, float along, float yCenter, float scale = -1f, float inset = 0f)
        {
            Placed p = Against(name, e, along, 0f, scale, 0.06f, solid: false, collider: false, inset: inset);
            if (p == null) return null;
            float dy = yCenter - p.bounds.center.y;
            p.go.transform.localPosition += Vector3.up * dy;
            p.bounds.center += Vector3.up * dy;
            return p;
        }

        /// <summary>Đồ đặt tự do giữa phòng: tâm đáy tại (x, z), xoay yaw độ.</summary>
        public Placed Free(string name, float x, float z, float yaw, float y = 0f, float scale = -1f,
            bool solid = true, bool collider = true)
        {
            GameObject go = Spawn(name, scale);
            if (go == null) return null;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localPosition = Vector3.zero;
            Bounds b = RB(go);
            go.transform.localPosition += new Vector3(x - b.center.x, y - b.min.y, z - b.center.z);
            return Finish(go, name, solid, collider);
        }

        /// <summary>Thảm: không collider, không chặn gì.</summary>
        public Placed Rug(string name, float x, float z, float yaw, float scale = -1f) =>
            Free(name, x, z, yaw, 0.002f, scale, solid: false, collider: false);

        /// <summary>Đồ nhỏ đặt lên mặt trên của 'host', lệch (dx, dz) theo trục phòng.</summary>
        public Placed On(Placed host, string name, float dx = 0f, float dz = 0f, float yaw = 0f, float scale = DecorScale)
        {
            if (host == null) return null;
            GameObject go = Spawn(name, scale);
            if (go == null) return null;
            go.transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            go.transform.localPosition = Vector3.zero;
            Bounds b = RB(go);
            Vector3 target = new Vector3(host.bounds.center.x + dx, host.bounds.max.y, host.bounds.center.z + dz);
            go.transform.localPosition += new Vector3(target.x - b.center.x, target.y - b.min.y, target.z - b.center.z);
            return Finish(go, name, false, false);
        }

        // -------------------------------------------------------------- Kiến trúc trong layout

        /// <summary>Lò sưởi giả: khối ống khói nhô ra khỏi tường + bệ + bục đá. Trả về độ nhô.</summary>
        public float Fireplace(Edge e, float along)
        {
            const float width = 1.7f, depth = 0.45f;
            float h = RoomGrid.WallHeight;
            Transform parent = Child(root, "Fireplace");

            void P(string n, float wdt, float y0, float y1, float d0, float d1, Material mat, bool col)
            {
                // d0..d1: khoảng cách tính từ mặt trong tường vào phòng
                Vector3 outward = Outward(e);
                Vector3 axis = IsNS(e) ? Vector3.right : Vector3.forward;
                float inner = Inner(e);
                Vector3 pos = outward * (inner - (d0 + d1) * 0.5f) + axis * along + Vector3.up * ((y0 + y1) * 0.5f);
                Vector3 size = IsNS(e) ? new Vector3(wdt, y1 - y0, d1 - d0) : new Vector3(d1 - d0, y1 - y0, wdt);
                Box(parent, n, pos, size, mat, col);
            }

            P("ChimneyBreast", width, 0f, h, 0f, depth, wallMat, true);
            P("Surround", 1.35f, 0.12f, 1.2f, depth, depth + 0.03f, stoneMat, false);
            P("Firebox", 0.8f, 0.12f, 0.85f, depth + 0.03f, depth + 0.035f, darkMat, false);
            P("Mantel", 1.9f, 1.2f, 1.28f, depth - 0.02f, depth + 0.16f, trimMat, false);
            P("Hearth", 1.8f, 0f, 0.1f, depth, depth + 0.45f, stoneMat, true);

            UseWall(e, along - width * 0.5f - 0.1f, along + width * 0.5f + 0.1f);
            Rect r = WallRect(e, along, 1.9f, depth + 0.45f);
            if (InDoorZone(r)) problems.Add($"{def.name}: lò sưởi chắn cửa");
            solids.Add(r);
            return depth;
        }

        /// <summary>Tường lửng (cao ~1.1m) chia khu trong phòng lớn, chạy dọc trục Z tại x.</summary>
        public Placed HalfWall(float x, float z0, float z1, float height = 1.1f)
        {
            Transform parent = Child(root, "HalfWall");
            const float th = 0.16f;
            float len = z1 - z0;
            float zc = (z0 + z1) * 0.5f;
            Box(parent, "Wall", new Vector3(x, height * 0.5f, zc), new Vector3(th, height, len), wallMat);
            Box(parent, "Cap", new Vector3(x, height + 0.03f, zc), new Vector3(th + 0.08f, 0.06f, len + 0.08f), trimMat, collider: false);
            Box(parent, "Base_L", new Vector3(x - th * 0.5f - 0.0125f, 0.07f, zc), new Vector3(0.025f, 0.14f, len), trimMat, collider: false);
            Box(parent, "Base_R", new Vector3(x + th * 0.5f + 0.0125f, 0.07f, zc), new Vector3(0.025f, 0.14f, len), trimMat, collider: false);
            var r = new Rect(x - th * 0.5f - 0.04f, z0 - 0.04f, th + 0.08f, len + 0.08f);
            if (InDoorZone(r)) problems.Add($"{def.name}: tường lửng chắn cửa");
            solids.Add(r);
            var b = new Bounds(new Vector3(x, (height + 0.06f) * 0.5f, zc), new Vector3(th + 0.08f, height + 0.06f, len + 0.08f));
            return new Placed { go = parent.gameObject, bounds = b };
        }

        /// <summary>Cửa chính giả (đóng chặt) trên tường, chỉ để trang trí sảnh.</summary>
        public void FrontDoor(Edge e, float along)
        {
            Transform parent = Child(root, "FrontDoor");
            float dw = 1.1f, dh = 2.2f;
            Vector3 outward = Outward(e);
            Vector3 axis = IsNS(e) ? Vector3.right : Vector3.forward;
            float inner = Inner(e);

            void P(string n, float a, float wdt, float y0, float y1, float depth, Material mat)
            {
                Vector3 pos = outward * (inner - depth * 0.5f) + axis * (along + a) + Vector3.up * ((y0 + y1) * 0.5f);
                Vector3 size = IsNS(e) ? new Vector3(wdt, y1 - y0, depth) : new Vector3(depth, y1 - y0, wdt);
                Box(parent, n, pos, size, mat, collider: false);
            }

            P("Door", 0f, dw, 0f, dh, 0.06f, beamMat);
            P("PanelTop", 0f, dw - 0.3f, 1.3f, 2.0f, 0.08f, beamMat);
            P("PanelBottom", 0f, dw - 0.3f, 0.2f, 1.1f, 0.08f, beamMat);
            P("Casing_L", -dw * 0.5f - 0.05f, 0.1f, 0f, dh + 0.1f, 0.07f, trimMat);
            P("Casing_R", dw * 0.5f + 0.05f, 0.1f, 0f, dh + 0.1f, 0.07f, trimMat);
            P("Casing_Top", 0f, dw + 0.2f, dh, dh + 0.1f, 0.07f, trimMat);
            P("Knob", dw * 0.5f - 0.12f, 0.06f, 1.0f, 1.08f, 0.13f, chromeMat);
            P("Peephole", 0f, 0.04f, 1.6f, 1.64f, 0.1f, chromeMat);
            UseWall(e, along - dw * 0.5f - 0.2f, along + dw * 0.5f + 0.2f);
            solids.Add(WallRect(e, along, dw + 0.2f, 0.6f)); // chừa trống trước cửa

            // Cửa chính = lối RA về: nhấn E khi đã làm đủ việc (ExitDoor). Collider trên gốc, layer Interactable
            parent.gameObject.layer = LayerMask.NameToLayer("Interactable");
            var exitCol = parent.gameObject.AddComponent<BoxCollider>();
            Vector3 exitCenter = outward * (inner - 0.05f) + axis * along + Vector3.up * (dh * 0.5f);
            exitCol.center = exitCenter;
            exitCol.size = IsNS(e) ? new Vector3(dw + 0.1f, dh, 0.12f) : new Vector3(0.12f, dh, dw + 0.1f);
            parent.gameObject.AddComponent<ExitDoor>();
        }

        // -------------------------------------------------------------- Kiểm tra cho spawn point

        public bool WallSpotFree(Edge e, float along)
        {
            if (WallUsed(e, along - 0.7f, along + 0.7f)) return false;
            Rect r = WallRect(e, along, 1.2f, 0.9f);
            if (HitsSolid(r) || InDoorZone(r)) return false;
            float lim = Length(e) * 0.5f - RoomGrid.WallThickness - 0.6f;
            return along >= -lim && along <= lim;
        }
    }

    private class Placed
    {
        public GameObject go;
        public Bounds bounds;
    }

    /// <summary>BoxCollider ở gốc bao toàn bộ renderer (bounds theo trục phòng, đổi về local).</summary>
    private static void FitCollider(GameObject go, Bounds world)
    {
        Matrix4x4 toLocal = go.transform.worldToLocalMatrix;
        Vector3 c = world.center, e = world.extents;
        var b = new Bounds(toLocal.MultiplyPoint3x4(c), Vector3.zero);
        for (int i = 0; i < 8; i++)
        {
            Vector3 corner = c + Vector3.Scale(e, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            b.Encapsulate(toLocal.MultiplyPoint3x4(corner));
        }
        var col = go.AddComponent<BoxCollider>();
        col.center = b.center;
        col.size = b.size;
    }

    // ================================================================== Bố cục từng phòng
    // Trục: x = Đông(+)/Tây(-), z = Bắc(+)/Nam(-). Mặt trong tường cách tâm (cells*4/2 - 0.2) m.

    private static void Foyer(Layout L)
    {
        // Phòng 8x8, cửa: Bắc ô 0 (x=-2), Đông ô 1 (z=+2), Tây ô 1 (z=+2). Tường Nam là cửa chính giả.
        L.FrontDoor(Edge.South, -2f);
        L.Against("Hanger", Edge.South, -3.3f);
        var console = L.Against("Side_table_1", Edge.South, 2.0f);
        L.On(console, "Vase_2", -0.3f);
        L.On(console, "Night_light_3", 0.35f, 0f, 0f, 2.8f);
        L.Mount("Mirror", Edge.South, 2.0f, 1.7f);
        L.Free("Lamp_Tall", 3.35f, -3.35f, 0f);
        L.Rug("Carpet_2", 0f, -0.4f, 0f);

        var cabinet = L.Against("Nightstand_2", Edge.North, 1.5f);
        L.On(cabinet, "PottedPlant_Small_2", -0.45f, 0f, 0f, 2.6f);
        L.On(cabinet, "DeskClock_2", 0.4f);
        L.Mount("Painting_Modern_2", Edge.North, 1.5f, 1.75f);
        // Tường Tây (phía Nam cột ốp) để trống cho giá treo dụng cụ (RenovationDirector.HangToolsOnRack)
        L.Mount("Painting_Modern_3", Edge.East, -1.2f, 1.65f);
    }

    private static void HallStraight(Layout L)
    {
        // 4x8, cửa Nam + Bắc ở giữa
        var table = L.Against("Side_table_1", Edge.West, 0.4f);
        L.On(table, "Vase_3", 0f, -0.3f);
        L.On(table, "Night_light_2", 0f, 0.3f, 0f, 2.8f);
        L.Mount("Painting_Modern_1", Edge.West, 0.4f, 1.7f);
        L.Against("PottedPlant_Tall_2", Edge.East, -1.6f);
        L.Mount("Painting_Modern_3", Edge.East, 1.8f, 1.65f);
        L.Rug("Carpet_1", 0f, 0f, 90f);
    }

    private static void HallCorner(Layout L)
    {
        // 4x4, cửa Nam + Đông -> góc Tây Bắc trống
        L.Free("PottedPlant_Tall_3", -1.25f, 1.25f, 0f);
        L.Mount("Painting_Modern_2", Edge.North, 0.5f, 1.7f);
    }

    private static void HallT(Layout L)
    {
        // 4x4, cửa Nam + Đông + Tây -> tường Bắc trống
        var table = L.Against("Side_table_1", Edge.North, 0f);
        L.On(table, "Night_light_3", -0.3f, 0f, 0f, 2.8f);
        L.On(table, "Book_2", 0.25f, 0f, 90f);
        L.On(table, "Book_5", 0.33f, 0f, 90f);
        L.Mount("Painting_Modern_2", Edge.North, 0f, 1.85f);
    }

    private static void HallCross(Layout L)
    {
        L.Free("PottedPlant_Small_3", -1.45f, 1.45f, 0f, 0f, 3.5f);
        L.Free("PottedPlant_Small_1", 1.45f, -1.45f, 0f, 0f, 3.5f);
    }

    private static void LivingRoom(Layout L)
    {
        // 8x8, cửa: Nam ô 0 (x=-2), Bắc ô 1 (x=+2), Đông ô 0 (z=-2). Tường Tây = tường TV.
        var stand = L.Against("Nightstand_1", Edge.West, 0f);
        L.On(stand, "TV_Modern", 0f, 0f, 90f, PackScale);
        L.On(stand, "DVD_Player", 0.05f, 0.55f, 90f);
        L.On(stand, "Console_Modern", 0.05f, -0.6f, 90f);
        L.Against("Stereo_Speaker", Edge.West, -1.05f);
        L.Against("Stereo_Speaker", Edge.West, 1.05f);

        L.Rug("Carpet_2", -1.4f, 0f, 90f);
        var table = L.Free("Table", -1.4f, 0f, 90f);
        L.On(table, "Vase_2", 0f, 0.25f);
        L.On(table, "TV_remote_control", 0.1f, -0.2f, 30f);
        L.On(table, "Newspaper", -0.15f, -0.25f, 80f);
        L.Free("Sofa_2Seat", 0.25f, 0f, -90f);
        L.Free("Armchair_Classic", -1.4f, 2.15f, 180f);
        L.Free("Armchair_Classic", -1.4f, -1.9f, 0f);
        var end1 = L.Free("Night_stand_2", 0.3f, 1.25f, -90f);
        L.On(end1, "Night_light_1", 0f, 0f, 0f, 2.8f);
        var end2 = L.Free("Night_stand_2", 0.3f, -1.25f, -90f);
        L.On(end2, "Mug", 0f, 0f);

        var shelf = L.Against("Bookshelf_Tall", Edge.North, -1.9f);
        L.On(shelf, "Box_Open", -0.5f, 0f, 0f, 2.6f);
        L.On(shelf, "Vase_1", 0.5f, 0f);

        float fp = L.Fireplace(Edge.East, 1.4f);
        L.Mount("Painting_Modern_1", Edge.East, 1.4f, 1.95f, -1f, fp);
        L.Free("Lamp_Tall", -3.4f, 3.4f, 0f);
        L.Free("PottedPlant_Tall_2", 3.35f, -3.45f, 0f);
        L.Mount("Clock_WallRound", Edge.North, 0f, 2.15f);
    }

    private static void Bedroom(Layout L)
    {
        // 8x8, cửa: Nam ô 0 (x=-2), Đông ô 1 (z=+2)
        L.Against("Bed_Double", Edge.North, 0.6f);
        var ns1 = L.Against("Night_stand_2", Edge.North, -0.7f);
        L.On(ns1, "Night_light_2", 0f, 0f, 0f, 2.8f);
        L.On(ns1, "Book_7", 0.12f, 0.1f, 90f);
        var ns2 = L.Against("Night_stand_2", Edge.North, 1.9f);
        L.On(ns2, "Night_light_2", 0f, 0f, 0f, 2.8f);
        L.On(ns2, "DeskClock_1", 0f, -0.12f, 180f);
        L.Mount("Painting_Modern_1", Edge.North, 0.6f, 1.85f);
        L.Rug("Carpet_1", 0.6f, 0.75f, 0f);

        var dresser = L.Against("Dresser", Edge.West, 0f);
        L.On(dresser, "Vase_3", 0f, -0.35f);
        L.On(dresser, "Box_Open", 0f, 0.35f);
        L.Mount("Mirror", Edge.West, 0f, 1.6f);
        L.Free("Armchair_Classic_2", -3.25f, -1.7f, 90f);
        L.Free("PottedPlant_Tall_3", 3.2f, -3.2f, 0f);
    }

    private static void BedroomSmall(Layout L)
    {
        // 4x8, cửa Nam giữa
        L.Against("Bed_Single", Edge.North, -1.2f);
        var ns = L.Against("Night_stand_2", Edge.North, -0.25f);
        L.On(ns, "Night_light_1", 0f, 0f, 0f, 2.6f);
        L.Mount("Painting_Modern_3", Edge.North, 0.9f, 1.7f);

        var desk = L.Against("Desk", Edge.East, 0f);
        L.On(desk, "Night_light_3", 0f, 0.4f, 0f, 2.6f);
        L.On(desk, "Book_3", 0f, -0.1f, 0f);
        L.On(desk, "Gamepad_Classic", -0.05f, -0.4f, 70f);
        L.Free("Dining_Chair", 0.75f, 0.1f, 90f);
        L.Rug("Carpet_1", -0.3f, -0.3f, 90f, 2.8f);
        L.Against("Hanger", Edge.West, -2.6f);
    }

    private static void Bathroom(Layout L)
    {
        // 4x4, cửa Nam giữa
        L.Against("Bathtub", Edge.North, -0.92f);
        var toilet = L.Against("Toilet", Edge.East, 1.0f);
        L.Against("Sink_Pedestal", Edge.West, -0.4f);
        L.Mount("Mirror", Edge.West, -0.4f, 1.6f, 2.8f);
        L.Against("TowelRack", Edge.West, 0.75f, 0.8f, -1f, 0.03f, solid: false, collider: false);
        L.Rug("Carpet_1", -0.92f, 0.55f, 0f, 1.8f);
        L.On(toilet, "PottedPlant_Small_3", 0.2f, 0f, 0f, 2.2f);
    }

    private static void Kitchen(Layout L)
    {
        // 8x4, cửa: Nam ô 0 (x=-2), Đông ô 0 (z=0). Dãy bếp dọc tường Bắc.
        L.Against("Fridge", Edge.North, -3.37f);
        var c1 = L.Against("Kitchen_Counter", Edge.North, -2.47f);
        L.Against("Kitchen_Sink", Edge.North, -1.47f);
        var c3 = L.Against("Kitchen_Counter", Edge.North, -0.47f);
        L.Against("Kitchen_Stove", Edge.North, 0.4f);
        L.Against("Kitchen_UpperCabinet", Edge.North, -2.47f, 1.5f, -1f, 0.05f, solid: false, collider: false);
        L.Against("Kitchen_UpperCabinet", Edge.North, -1.47f, 1.5f, -1f, 0.05f, solid: false, collider: false);
        L.Against("Kitchen_UpperCabinet", Edge.North, -0.47f, 1.5f, -1f, 0.05f, solid: false, collider: false);
        L.On(c1, "Mug", -0.2f, 0.05f);
        L.On(c1, "Vase_1", 0.25f, -0.05f);
        L.On(c3, "PottedPlant_Small_1", 0.1f, 0f, 0f, 2.4f);

        var table = L.Free("Dining_Table", 1.3f, -0.75f, 0f);
        L.On(table, "Vase_2", 0f, 0f, 0f, 2.4f);
        L.Free("Dining_Chair", 0.9f, -0.1f, 180f);
        L.Free("Dining_Chair", 1.7f, -0.1f, 180f);
        L.Free("Dining_Chair", 0.9f, -1.4f, 0f);
        L.Free("Dining_Chair", 1.7f, -1.4f, 0f);
        L.Free("Dining_Chair", 0.2f, -0.75f, 90f);
        L.Mount("Clock_WallRound", Edge.North, 2.6f, 2.0f, 2.8f);
    }

    private static void Study(Layout L)
    {
        // 4x4, cửa Nam giữa
        var desk = L.Against("Desk", Edge.North, -0.6f);
        L.On(desk, "Night_light_3", -0.45f, 0f, 0f, 2.6f);
        L.On(desk, "Book_1", 0.15f, 0.05f, 90f);
        L.On(desk, "Book_4", 0.22f, 0.05f, 90f);
        L.On(desk, "Newspaper", -0.05f, -0.05f, 10f);
        L.Free("Dining_Chair", -0.45f, 0.72f, 0f);
        var shelf = L.Against("Bookshelf_Tall", Edge.East, 0.7f);
        L.On(shelf, "Box_2", 0f, 0.4f, 0f, 2.8f);
        L.Free("Armchair_Classic", -1.38f, 0.25f, 90f);
        L.Mount("Painting_Modern_3", Edge.West, 0.25f, 1.85f);
        L.Mount("Clock_WallRound", Edge.North, -0.6f, 2.15f, 2.6f);
    }

    private static void Storage(Layout L)
    {
        // 4x12, cửa: Nam giữa, Tây ô 2 (z=+4)
        var s1 = L.Against("Shelf_Metal", Edge.East, -3.2f);
        var s2 = L.Against("Shelf_Metal", Edge.East, 0f);
        var s3 = L.Against("Shelf_Metal", Edge.East, 3.2f);
        L.On(s1, "Box_1", 0f, 0f, 0f, 3f);
        L.On(s2, "Box_2", 0f, 0.2f, 0f, 3f);
        L.On(s3, "Box_Open", 0f, 0f, 0f, 3f);
        var w1 = L.Against("Shelf_Metal", Edge.West, 0.5f);
        L.On(w1, "Box_2", 0f, -0.2f, 10f, 3f);

        var b1 = L.Free("Box_1", -1.35f, -3.0f, 8f);
        L.On(b1, "Box_2", 0f, 0f, -12f, PackScale);
        L.Free("Box_Open", -1.35f, -2.25f, 25f);
        L.Free("Box_1", -1.3f, -4.0f, -15f);
        var shelf = L.Against("Bookshelf_Tall", Edge.North, 0.7f);
        L.On(shelf, "Box_Open", 0.4f, 0f, 0f, 2.8f);
        L.Free("Stool_2", 0.9f, 4.4f, 20f, 0f, PackScale);
    }

    private static void LivingDining(Layout L)
    {
        // 12x8, cửa: Nam ô 1 (x=0), Bắc ô 0 (x=-4) + ô 2 (x=+4), Tây ô 0 (z=-2), Đông ô 1 (z=+2)
        // Khu tiếp khách (Tây) | tường lửng | khu ăn (Đông)
        var half = L.HalfWall(0f, 0.4f, 2.6f);
        L.On(half, "PottedPlant_Small_2", 0f, 0.5f, 0f, 2.6f);

        var stand = L.Against("Nightstand_1", Edge.West, 1.5f);
        L.On(stand, "TV_Retro", 0f, 0f, 90f, 2.8f);
        L.Rug("Carpet_2", -2.2f, 1.5f, 90f);
        var table = L.Free("Table", -2.2f, 1.5f, 90f);
        L.On(table, "Newspaper", 0f, 0.2f, 15f);
        L.On(table, "Mug", 0.1f, -0.25f);
        L.Free("Sofa_2Seat", -0.65f, 1.5f, -90f);
        L.Free("Armchair_Classic_2", -2.2f, -0.6f, 0f);
        L.Free("Lamp_Tall", -0.6f, 3.3f, 0f);
        var shelf = L.Against("Bookshelf_Tall", Edge.South, -3.3f);
        L.On(shelf, "Box_1", 0.4f, 0f, 0f, 2.4f);

        var dt = L.Free("Dining_Table", 3f, -0.8f, 0f);
        L.On(dt, "Vase_3", 0f, 0f, 0f, 2.6f);
        L.On(dt, "Mug", 0.45f, 0.15f);
        L.Free("Dining_Chair", 2.6f, -0.05f, 180f);
        L.Free("Dining_Chair", 3.4f, -0.05f, 180f);
        L.Free("Dining_Chair", 2.6f, -1.55f, 0f);
        L.Free("Dining_Chair", 3.4f, -1.55f, 0f);
        L.Free("Dining_Chair", 1.95f, -0.8f, 90f);
        L.Free("Dining_Chair", 4.05f, -0.8f, -90f);
        var side = L.Against("Nightstand_2", Edge.South, 3.4f);
        L.On(side, "Night_light_3", -0.5f, 0f, 0f, 2.8f);
        L.On(side, "Vase_1", 0.45f, 0f);
        L.Mount("Painting_Modern_2", Edge.South, 3.4f, 1.75f);
        L.Free("PottedPlant_Tall_1", 5.15f, -3.1f, 0f);
    }

    private static void Utility(Layout L)
    {
        // 4x4 phòng cầu dao, cửa Nam giữa, cầu dao ở tường Bắc
        L.Against("WashingMachine", Edge.West, 0.6f);
        var shelf = L.Against("Shelf_Metal", Edge.East, 0.3f);
        L.On(shelf, "Box_2", 0f, 0f, 0f, 3f);
        var box = L.Free("Box_1", -1.45f, -1.0f, 6f);
        L.On(box, "Box_Open", 0f, 0f, -20f, 3f);
    }

    // ================================================================== Spawn point

    private static readonly Vector2[] FloorOffsets =
    {
        new Vector2(0.7f, -0.7f), new Vector2(-0.7f, 0.7f), new Vector2(0f, 0f), new Vector2(1.1f, 1.1f),
        new Vector2(-1.1f, -1.1f), new Vector2(1.1f, -1.1f), new Vector2(-1.1f, 1.1f), new Vector2(0f, 1.2f), new Vector2(0f, -1.2f),
    };

    private static readonly Vector2[] PropOffsets =
    {
        new Vector2(-0.8f, 0.8f), new Vector2(0.9f, 0.9f), new Vector2(-0.9f, -0.9f), new Vector2(0.9f, -0.9f), new Vector2(0f, 0f),
    };

    private static readonly float[] WallOffsets = { 0f, -0.6f, 0.6f, -1.0f, 1.0f };

    private static void PlaceSpawnPoints(Layout L, Transform spawnRoot)
    {
        RoomDef def = L.def;
        float c = RoomGrid.CellSize;
        bool isRoomLike = def.category == RoomModule.RoomCategory.Room || def.category == RoomModule.RoomCategory.Start;
        var used = new List<Vector2>();

        bool FarFromUsed(Vector2 p, float dist)
        {
            foreach (Vector2 u in used)
            {
                if ((u - p).sqrMagnitude < dist * dist) return false;
            }
            return true;
        }

        // Người chơi xuất hiện quanh tâm sảnh (đặt trước để các điểm khác né ra)
        if (def.category == RoomModule.RoomCategory.Start)
        {
            Vector2[] offs = { new Vector2(-0.8f, -0.8f), new Vector2(0.8f, -0.8f), new Vector2(-0.8f, 0.8f), new Vector2(0.8f, 0.8f) };
            foreach (Vector2 o in offs)
            {
                if (!L.FreeSpot(o, 0.4f, false)) L.problems.Add($"{def.name}: chỗ xuất hiện {o} bị đồ chắn");
                Spawn(spawnRoot, RoomSpawnPoint.SpawnType.PlayerSpawn, new Vector3(o.x, 0f, o.y), Vector3.forward, 0.5f);
                used.Add(o);
            }
        }

        for (int ix = 0; ix < def.cells.x; ix++)
        {
            for (int iz = 0; iz < def.cells.y; iz++)
            {
                var center = new Vector2(-L.w * 0.5f + c * (ix + 0.5f), -L.d * 0.5f + c * (iz + 0.5f));

                // Vết bẩn trên sàn
                foreach (Vector2 o in FloorOffsets)
                {
                    Vector2 p = center + o;
                    if (!L.FreeSpot(p, 0.55f, false) || !FarFromUsed(p, 0.9f)) continue;
                    Spawn(spawnRoot, RoomSpawnPoint.SpawnType.FloorTask, new Vector3(p.x, 0f, p.y), Vector3.forward, 0.6f);
                    used.Add(p);
                    break;
                }

                // Vật cản / đồ tiếp tế: không chắn cửa
                if (!isRoomLike) continue;
                foreach (Vector2 o in PropOffsets)
                {
                    Vector2 p = center + o;
                    if (!L.FreeSpot(p, 0.75f, true) || !FarFromUsed(p, 1.1f)) continue;
                    Spawn(spawnRoot, RoomSpawnPoint.SpawnType.Prop, new Vector3(p.x, 0f, p.y), Vector3.back, 0.9f);
                    used.Add(p);
                    break;
                }
            }
        }

        // Điểm việc trên tường (cửa sổ, ô lắp, tủ trốn): chỉ chỗ tường trống
        int wallCount = 0;
        foreach (Edge edge in AllEdges)
        {
            bool ns = IsNS(edge);
            int cellCount = ns ? def.cells.x : def.cells.y;
            float length = L.Length(edge);
            Vector3 outward = Outward(edge);
            Vector3 along = ns ? Vector3.right : Vector3.forward;
            float inner = L.Inner(edge);

            for (int i = 0; i < cellCount; i++)
            {
                float cellCenter = -length * 0.5f + c * (i + 0.5f);
                foreach (float o in WallOffsets)
                {
                    float a = cellCenter + o;
                    if (!L.WallSpotFree(edge, a)) continue;
                    Vector3 pos = outward * (inner - 0.05f) + along * a + Vector3.up * 1.3f;
                    Spawn(spawnRoot, RoomSpawnPoint.SpawnType.WallTask, pos, -outward, 0.6f);
                    L.UseWall(edge, a - 0.7f, a + 0.7f);
                    wallCount++;
                    break;
                }
            }
        }

        if (def.category == RoomModule.RoomCategory.Room)
        {
            if (wallCount == 0) L.problems.Add($"{def.name}: không còn chỗ tường trống cho WallTask");

            // Góc phòng: chỗ quái xuất hiện + đồ kỷ niệm (chọn góc còn trống)
            var corners = new[]
            {
                new Vector2(-L.w * 0.5f + 1f, L.d * 0.5f - 1f), new Vector2(L.w * 0.5f - 1f, L.d * 0.5f - 1f),
                new Vector2(L.w * 0.5f - 1f, -L.d * 0.5f + 1f), new Vector2(-L.w * 0.5f + 1f, -L.d * 0.5f + 1f),
            };
            var extra = new List<Vector2>(corners);
            foreach (Vector2 o in FloorOffsets) extra.Add(o); // dự phòng: quanh tâm phòng

            Vector2? monster = PickSpot(L, extra, 0.45f, used, false);
            if (monster.HasValue)
            {
                Vector2 m = monster.Value;
                Spawn(spawnRoot, RoomSpawnPoint.SpawnType.MonsterSpawn, new Vector3(m.x, 0f, m.y), new Vector3(-m.x, 0f, -m.y), 0.8f);
                used.Add(m);
            }
            else L.problems.Add($"{def.name}: không có chỗ cho MonsterSpawn");

            Vector2? memo = PickSpot(L, extra, 0.35f, used, false);
            if (memo.HasValue)
            {
                Vector2 m = memo.Value;
                Spawn(spawnRoot, RoomSpawnPoint.SpawnType.Memorabilia, new Vector3(m.x, 0f, m.y), new Vector3(-m.x, 0f, -m.y), 0.5f);
            }
        }
    }

    private static Vector2? PickSpot(Layout L, List<Vector2> candidates, float r, List<Vector2> used, bool avoidDoors)
    {
        foreach (Vector2 p in candidates)
        {
            if (!L.FreeSpot(p, r, avoidDoors)) continue;
            bool near = false;
            foreach (Vector2 u in used)
            {
                if ((u - p).sqrMagnitude < 0.8f) near = true;
            }
            if (!near) return p;
        }
        return null;
    }

    // ================================================================== Đèn

    private static Vector3 AddLight(Transform lightsRoot, Transform spawnRoot, string name, Vector3 xzOffset, float range, bool shadows)
    {
        float h = RoomGrid.WallHeight;

        var go = new GameObject(name);
        go.transform.SetParent(lightsRoot, false);
        go.transform.localPosition = new Vector3(xzOffset.x, h - 0.3f, xzOffset.z);

        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.range = range;
        l.intensity = 2.2f;
        l.color = new Color(1f, 0.84f, 0.62f);
        l.shadows = shadows ? LightShadows.Soft : LightShadows.None; // ShadowBudget chỉ cho vài đèn gần đổ bóng

        go.AddComponent<FlickerLight>();
        SafeLight safe = go.AddComponent<SafeLight>();
        var so = new SerializedObject(safe);
        so.FindProperty("occluders").intValue = 1; // Default: tường chắn sáng
        so.ApplyModifiedPropertiesWithoutUndo();

        // Chụp đèn + bóng đèn (PowerSystem đổi độ sáng của 'Bulb' theo trạng thái đèn)
        Box(go.transform, "Fixture", new Vector3(0f, 0.22f, 0f), new Vector3(0.4f, 0.08f, 0.4f), ceilingMat, collider: false);
        Box(go.transform, "Bulb", new Vector3(0f, 0.16f, 0f), new Vector3(0.22f, 0.05f, 0.22f), GetBulbMaterial(), collider: false);

        Spawn(spawnRoot, RoomSpawnPoint.SpawnType.CeilingTask, go.transform.localPosition + Vector3.up * 0.2f, Vector3.down, 0.4f);
        return go.transform.localPosition;
    }

    /// <summary>Đèn khẩn cấp đỏ phía trên cửa (bên trong phòng) để ánh sáng hắt ra hành lang.</summary>
    private static void AddEmergencyBeacon(Transform parent, Vector3 localPos)
    {
        var go = new GameObject("EmergencyBeacon");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;

        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.range = 7f;
        l.intensity = 3f;
        l.color = new Color(1f, 0.25f, 0.08f);
        l.shadows = LightShadows.None;

        Transform lamp = Box(go.transform, "Lamp", new Vector3(0f, 0.12f, 0f), new Vector3(0.18f, 0.1f, 0.1f), GetBeaconMaterial(), collider: false);

        EmergencyBeacon beacon = go.AddComponent<EmergencyBeacon>();
        var so = new SerializedObject(beacon);
        so.FindProperty("lampRenderer").objectReferenceValue = lamp.GetComponent<Renderer>();
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    private static Material bulbMat, beaconMat;

    private static Material GetBulbMaterial() =>
        bulbMat != null ? bulbMat : bulbMat = EmissiveMaterial("LP_Bulb", new Color(1f, 0.92f, 0.75f), new Color(2.4f, 2f, 1.4f));

    private static Material GetBeaconMaterial() =>
        beaconMat != null ? beaconMat : beaconMat = EmissiveMaterial("LP_Beacon", new Color(1f, 0.3f, 0.15f), new Color(3f, 0.6f, 0.2f));

    // ================================================================== Material + texture

    /// <summary>Material URP Lit (Assets/Art/Rooms/Materials), tuỳ chọn texture xám để RoomPainter nhuộm màu.</summary>
    private static Material FlatMaterial(string name, Color color, float smoothness, Texture2D tex = null)
    {
        const string dir = "Assets/Art/Rooms/Materials";
        string path = $"{dir}/{name}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        bool create = m == null;
        if (create)
        {
            EnsureFolder(dir);
            m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
        }

        m.SetColor("_BaseColor", color);
        m.SetFloat("_Smoothness", smoothness);
        m.SetFloat("_Metallic", 0f);
        m.SetTexture("_BaseMap", tex);
        m.mainTexture = tex;

        if (create) AssetDatabase.CreateAsset(m, path);
        else EditorUtility.SetDirty(m);
        return m;
    }

    private static Material EmissiveMaterial(string name, Color baseColor, Color emission)
    {
        const string dir = "Assets/Art/Lowpoly/Materials";
        string path = $"{dir}/{name}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null) return m;

        EnsureFolder(dir);
        m = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
        m.SetColor("_BaseColor", baseColor);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", emission);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    // Texture 256px = TextureMeters (2m) để khớp UV theo mét của mesh hộp. Gần trắng -> màu do _BaseColor quyết định.

    private static Texture2D WoodTexture() => MakeTexture("Room_WoodPlanks", (x, y, rnd) =>
    {
        const int plank = 32;                 // 0.25m mỗi tấm ván
        int row = y / plank;
        var r = new System.Random(row * 7919 + 17);
        int offset = r.Next(0, 256);
        int len = 128;                        // 1m mỗi đoạn ván
        int u = (x + offset) % 256;
        int seg = u / len;
        var rs = new System.Random(row * 131 + seg * 31 + 5);
        float tone = 0.8f + (float)rs.NextDouble() * 0.2f;
        float grain = 0.04f * Mathf.Sin((u * 0.09f) + (y % plank) * 0.9f + seg * 3f) + 0.03f * Mathf.Sin(u * 0.31f + row);
        float v = tone + grain;
        if (y % plank < 2 || u % len < 2) v *= 0.55f; // khe ván
        return new Color(v, v, v);
    });

    private static Texture2D FloorTileTexture() => MakeTexture("Room_FloorTiles", (x, y, rnd) =>
    {
        const int tile = 64;                  // 0.5m gạch caro
        bool dark = ((x / tile) + (y / tile)) % 2 == 1;
        float v = dark ? 0.55f : 1f;
        v += ((float)rnd.NextDouble() - 0.5f) * 0.03f;
        if (x % tile < 2 || y % tile < 2) v = 0.7f;
        return new Color(v, v, v);
    });

    private static Texture2D WallTileTexture() => MakeTexture("Room_WallTiles", (x, y, rnd) =>
    {
        const int tile = 32;                  // 0.25m gạch ốp
        int lx = x % tile, ly = y % tile;
        float v = 1f;
        if (lx < 2 || ly < 2) v = 0.68f;     // ron gạch
        else if (lx == 2 || ly == 2) v = 0.92f;
        else if (lx == tile - 1 || ly == tile - 1) v = 1f;
        return new Color(v, v, v);
    });

    private static Texture2D MakeTexture(string name, Func<int, int, System.Random, Color> pixel)
    {
        EnsureFolder(TexFolder);
        string path = $"{TexFolder}/{name}.png";
        const int size = 256;
        var tex = new Texture2D(size, size, TextureFormat.RGB24, false);
        var rnd = new System.Random(name.GetHashCode());
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
            px[y * size + x] = pixel(x, y, rnd);
        tex.SetPixels(px);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);

        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        if (importer != null)
        {
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.filterMode = FilterMode.Bilinear;
            importer.anisoLevel = 4;
            importer.mipmapEnabled = true;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // ================================================================== Tiện ích

    private static Transform Child(Transform parent, string name)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    private static RoomSpawnPoint Spawn(Transform parent, RoomSpawnPoint.SpawnType type, Vector3 localPos, Vector3 forward, float radius)
    {
        var go = new GameObject($"Spawn_{type}");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localRotation = Quaternion.LookRotation(forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward, Vector3.up);

        RoomSpawnPoint p = go.AddComponent<RoomSpawnPoint>();
        p.type = type;
        p.radius = radius;
        return p;
    }

    private static Transform Box(Transform parent, string name, Vector3 localPos, Vector3 size, Material mat, bool collider = true)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;

        go.AddComponent<MeshFilter>().sharedMesh = GetBoxMesh(size);
        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        if (mat != null) mr.sharedMaterial = mat;

        if (collider) go.AddComponent<BoxCollider>().size = size;
        return go.transform;
    }

    private static Mesh GetBoxMesh(Vector3 size)
    {
        string key = $"Box_{size.x:0.###}x{size.y:0.###}x{size.z:0.###}".Replace(',', '.');
        if (MeshCache.TryGetValue(key, out Mesh cached) && cached != null) return cached;

        string path = $"{MeshFolder}/{key}.asset";
        Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(path);
        if (mesh == null)
        {
            mesh = CreateBoxMesh(size, TextureMeters);
            mesh.name = key;
            AssetDatabase.CreateAsset(mesh, path);
        }

        MeshCache[key] = mesh;
        return mesh;
    }

    /// <summary>Hộp có tâm tại gốc, UV tính theo mét để texture lặp đều.</summary>
    private static Mesh CreateBoxMesh(Vector3 size, float texMeters)
    {
        Vector3 half = size * 0.5f;
        Vector3[] normals = { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back };

        var verts = new List<Vector3>(24);
        var norms = new List<Vector3>(24);
        var uvs = new List<Vector2>(24);
        var tris = new List<int>(36);

        foreach (Vector3 n in normals)
        {
            Vector3 v = Mathf.Abs(n.y) > 0.5f ? Vector3.forward : Vector3.up; // trục "lên" của mặt
            Vector3 u = Vector3.Cross(n, v);                                  // trục "phải" khi nhìn từ ngoài vào

            float hu = Mathf.Abs(Vector3.Dot(u, half));
            float hv = Mathf.Abs(Vector3.Dot(v, half));
            Vector3 center = Vector3.Scale(n, half);

            int start = verts.Count;
            Vector2[] corners = { new Vector2(-1, -1), new Vector2(-1, 1), new Vector2(1, 1), new Vector2(1, -1) };
            foreach (Vector2 k in corners)
            {
                verts.Add(center + u * (k.x * hu) + v * (k.y * hv));
                norms.Add(n);
                uvs.Add(new Vector2((k.x * hu + hu) / texMeters, (k.y * hv + hv) / texMeters));
            }

            // Unity: tam giác theo chiều kim đồng hồ khi nhìn từ phía trước là mặt trước
            tris.Add(start); tris.Add(start + 1); tris.Add(start + 2);
            tris.Add(start); tris.Add(start + 2); tris.Add(start + 3);
        }

        var mesh = new Mesh();
        mesh.SetVertices(verts);
        mesh.SetNormals(norms);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        return mesh;
    }

    private static void CreateOrUpdateSet(List<RoomModule> rooms)
    {
        RoomModuleSet set = AssetDatabase.LoadAssetAtPath<RoomModuleSet>(SetPath);
        if (set == null)
        {
            set = ScriptableObject.CreateInstance<RoomModuleSet>();
            AssetDatabase.CreateAsset(set, SetPath);
        }

        set.EditorSetRooms(rooms);
        EditorUtility.SetDirty(set);
        AssetDatabase.SaveAssets();
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;

        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
