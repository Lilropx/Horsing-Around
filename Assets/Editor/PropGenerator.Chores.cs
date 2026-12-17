using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// Prefab cho 4 việc vặt (Resources/Chores), RenovationDirector nạp theo tên:
///  - Đồ cầm: LightBulb (light_bulb), TrashBag (trash_bag), PaintRoller (paint_roller).
///  - Nhiệm vụ: TrashBin (thùng rác ở sảnh), SqueakyBoard (ván sàn kêu), PaintPatch (mảng tường bong tróc).
///  - Bóng đèn cháy không cần prefab: BulbSocket được gắn thẳng lên đèn trần lúc sinh nhà.
/// Menu: Tools > Horsing Around > Generate Chore Props (Generate Lowpoly Props cũng gọi).
/// </summary>
public static partial class PropGenerator
{
    private const string ChoreDir = "Assets/Resources/Chores";

    [MenuItem("Tools/Horsing Around/Generate Chore Props")]
    private static void ChoresMenu()
    {
        GenerateChores();
        EditorUtility.DisplayDialog("Chore Props", $"Đã tạo prefab trong:\n{ChoreDir}", "OK");
    }

    public static void GenerateChores()
    {
        layerInteractable = Layer("Interactable");
        layerHitable = Layer("Hitable");
        box = GetOrCreateMesh("LP_Box", BuildBox);
        bool ownScene = !previewScene.IsValid();
        if (ownScene) previewScene = EditorSceneManager.NewPreviewScene();
        try
        {
            CreateChoreProps();
        }
        finally
        {
            if (ownScene) EditorSceneManager.ClosePreviewScene(previewScene);
        }
        AssetDatabase.SaveAssets();
    }

    private const string TaskModelDir = "Assets/Art/TaskModels";

    /// <summary>
    /// Gắn các phần của model task dựng trong Blender (ArtSource/task_models.py -> Art/TaskModels/*.fbx) vào parent,
    /// gán lại material LP_* theo tên. Không có FBX thì trả null để dùng hình khối cũ.
    /// </summary>
    private static System.Collections.Generic.Dictionary<string, Transform> TaskFbx(string name, Transform parent,
        System.Collections.Generic.Dictionary<string, Material> mats, Vector3 offset)
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>($"{TaskModelDir}/{name}.fbx");
        if (fbx == null) return null;
        GameObject inst = Object.Instantiate(fbx);
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(inst, previewScene);
        var parts = new System.Collections.Generic.Dictionary<string, Transform>();
        var children = new System.Collections.Generic.List<Transform>();
        foreach (Transform c in inst.transform) children.Add(c);
        foreach (Transform c in children)
        {
            c.SetParent(parent, false);
            c.localPosition += offset;
            c.gameObject.layer = parent.gameObject.layer;
            parts[c.name] = c;
            if (c.TryGetComponent(out Renderer r) && r.sharedMaterial != null && mats.TryGetValue(r.sharedMaterial.name, out Material m)) r.sharedMaterial = m;
        }
        Object.DestroyImmediate(inst);
        return parts;
    }

    private static void CreateChoreProps()
    {
        Mesh cyl = GetOrCreateMesh("LP_Prism12", () => BuildPrism(12));
        Material bulbGlass = Mat("LP_BulbGlass", new Color(1f, 0.95f, 0.75f), 0.8f, 0f, false, new Color(0.9f, 0.75f, 0.35f));
        Material brass = Mat("LP_Brass", new Color(0.78f, 0.62f, 0.3f), 0.7f, 0.9f);
        Material bagMat = Mat("LP_TrashBag", new Color(0.06f, 0.06f, 0.07f), 0.75f);
        Material tieMat = Mat("LP_BagTie", new Color(0.9f, 0.75f, 0.1f), 0.3f);
        Material binMat = Mat("LP_BinGreen", new Color(0.12f, 0.42f, 0.2f), 0.35f);
        Material binDark = Mat("LP_BinDark", new Color(0.07f, 0.2f, 0.1f), 0.2f);
        Material rollerFoam = Mat("LP_RollerFoam", new Color(0.92f, 0.9f, 0.84f), 0.1f);
        Material paintYellow = Mat("LP_ToolYellow", new Color(1f, 0.8f, 0.08f), 0.4f);
        Material metalMat = Mat("LP_Metal", new Color(0.42f, 0.44f, 0.47f), 0.55f, 0.8f);
        Material boardWood = Mat("LP_Wood", new Color(0.55f, 0.36f, 0.2f), 0.2f);
        Material gap = Mat("LP_Hole", new Color(0.03f, 0.03f, 0.035f), 0f);
        Material chrome = Mat("LP_Chrome", new Color(0.85f, 0.86f, 0.88f), 0.85f, 1f);
        Material peel = Mat("LP_PeelingPaint", new Color(0.52f, 0.47f, 0.36f), 0.05f);
        Material peelFlake = Mat("LP_PeelFlake", new Color(0.7f, 0.66f, 0.55f), 0.05f);
        Material mould = Mat("LP_Mould", new Color(0.2f, 0.24f, 0.12f), 0.1f);
        Material sprayRed = Mat("LP_SprayRed", new Color(0.75f, 0.06f, 0.05f), 0.3f);
        Material sprayBlue = Mat("LP_SprayBlue", new Color(0.1f, 0.25f, 0.8f), 0.3f);
        Material woodGrain = Mat("LP_WoodGrain", new Color(0.3f, 0.19f, 0.1f), 0.15f);
        Material rust = Mat("LP_Rust", new Color(0.35f, 0.18f, 0.08f), 0.2f, 0.3f);
        Material brick = Mat("LP_Brick", new Color(0.6f, 0.24f, 0.15f), 0.1f);   // dùng chung với tường đập (PropGenerator.Variants)
        Material mortar = Mat("LP_Mortar", new Color(0.72f, 0.7f, 0.64f), 0.05f);
        // Material trong FBX (Blender) cùng tên -> gán lại bằng material LP_* của dự án
        var lp = new System.Collections.Generic.Dictionary<string, Material>
        {
            { "LP_Wood", boardWood }, { "LP_WoodGrain", woodGrain }, { "LP_Hole", gap }, { "LP_Rust", rust },
            { "LP_PeelingPaint", peel }, { "LP_PeelFlake", peelFlake }, { "LP_Brick", brick }, { "LP_Mortar", mortar },
            { "LP_TrashBag", bagMat }, { "LP_BagTie", tieMat }, { "LP_BinGreen", binMat }, { "LP_BinDark", binDark },
        };

        // ----- Bóng đèn
        {
            GameObject root = NewPickable("LightBulb", BulbSocket.BulbId, "Light Bulb", 0.1f, out Transform model);
            Part(model, "Glass", cyl, bulbGlass, new Vector3(0f, 0.035f, 0f), new Vector3(0.07f, 0.07f, 0.07f));
            Part(model, "Neck", cyl, bulbGlass, new Vector3(0f, -0.005f, 0f), new Vector3(0.04f, 0.03f, 0.04f));
            Part(model, "Screw", cyl, brass, new Vector3(0f, -0.03f, 0f), new Vector3(0.032f, 0.03f, 0.032f));
            Part(model, "Tip", cyl, metalMat, new Vector3(0f, -0.048f, 0f), new Vector3(0.015f, 0.008f, 0.015f));
            FitCollider(root);
            HoldPose(root, new Vector3(0.05f, -0.03f, 0.05f), Vector3.zero);
            SaveTo(root, ChoreDir, "LightBulb");
        }

        // ----- Túi rác (nặng)
        {
            GameObject root = NewPickable("TrashBag", TrashBin.BagId, "Trash Bag (throw it in the bin)", 3f, out Transform model);
            if (TaskFbx("TrashBag_Model", model, lp, new Vector3(0f, -0.02f, 0f)) == null) // model Blender: túi phồng méo, cổ buộc có tai
            {
            Part(model, "Bag", cyl, bagMat, new Vector3(0f, 0f, 0f), new Vector3(0.34f, 0.3f, 0.3f));
            Part(model, "Top", cyl, bagMat, new Vector3(0f, 0.18f, 0f), new Vector3(0.2f, 0.08f, 0.18f));
            Part(model, "Knot", box, bagMat, new Vector3(0f, 0.25f, 0f), new Vector3(0.06f, 0.07f, 0.06f), new Vector3(0f, 45f, 0f));
            Part(model, "Tie", box, tieMat, new Vector3(0f, 0.225f, 0f), new Vector3(0.08f, 0.015f, 0.08f));
            Part(model, "Lump", box, bagMat, new Vector3(0.1f, 0.02f, 0.06f), new Vector3(0.14f, 0.16f, 0.14f), new Vector3(10f, 30f, 5f));
            }
            FitCollider(root);
            HoldPose(root, new Vector3(0.05f, -0.12f, 0.15f), Vector3.zero);
            SaveTo(root, ChoreDir, "TrashBag");
        }

        // ----- Con lăn sơn
        {
            GameObject root = NewPickable("PaintRoller", PaintPatch.RollerId, "Paint Roller", 0.6f, out Transform model);
            Part(model, "Handle", cyl, paintYellow, new Vector3(0f, -0.12f, 0f), new Vector3(0.035f, 0.24f, 0.035f));
            Part(model, "Shaft", box, metalMat, new Vector3(0f, 0.03f, 0f), new Vector3(0.012f, 0.08f, 0.012f));
            Part(model, "Arm", box, metalMat, new Vector3(0.06f, 0.07f, 0f), new Vector3(0.12f, 0.012f, 0.012f));
            Part(model, "Roller", cyl, rollerFoam, new Vector3(0.13f, 0.07f, 0f), new Vector3(0.06f, 0.2f, 0.06f), new Vector3(0f, 0f, 90f));
            FitCollider(root);
            HoldPose(root, new Vector3(0.06f, -0.04f, 0.1f), new Vector3(-30f, 0f, 0f));
            SaveTo(root, ChoreDir, "PaintRoller");
        }

        // ----- Thùng rác (miệng mở, thấp để người chơi ~1m ném vào được)
        {
            GameObject root = NewRoot("TrashBin", 2); // Ignore Raycast: trigger ở gốc không chặn tia tương tác
            const float w = 0.8f, d = 0.65f, h = 0.6f, t = 0.04f;
            Transform Wall(string n, Vector3 pos, Vector3 size, Material m)
            {
                Transform p = Part(root.transform, n, box, m, pos, size);
                p.gameObject.layer = 0;
                p.gameObject.AddComponent<BoxCollider>();
                return p;
            }
            Wall("Bottom", new Vector3(0f, t * 0.5f, 0f), new Vector3(w, t, d), binDark);
            Wall("Front", new Vector3(0f, h * 0.5f, -d * 0.5f), new Vector3(w, h, t), binMat);
            Wall("Back", new Vector3(0f, h * 0.5f, d * 0.5f), new Vector3(w, h, t), binMat);
            Wall("Left", new Vector3(-w * 0.5f, h * 0.5f, 0f), new Vector3(t, h, d), binMat);
            Wall("Right", new Vector3(w * 0.5f, h * 0.5f, 0f), new Vector3(t, h, d), binMat);
            var binParts = TaskFbx("TrashBin_Model", root.transform, lp, Vector3.zero);
            if (binParts != null)
            {
                // Model Blender (thân loe, gân, vành, nắp mở, bánh xe, tay kéo): vách cũ chỉ còn làm collider
                foreach (string n in new[] { "Bottom", "Front", "Back", "Left", "Right" })
                {
                    Transform wall = root.transform.Find(n);
                    Object.DestroyImmediate(wall.GetComponent<MeshRenderer>());
                    Object.DestroyImmediate(wall.GetComponent<MeshFilter>());
                }
                foreach (Transform p in binParts.Values) p.gameObject.layer = 0;
                // Nắp mở dựng sau lưng cũng chiếm chỗ: collider để đồ đặt sau (giá dựng tấm, kệ...) không chồng lên
                var lidCol = new GameObject("LidCollider");
                lidCol.layer = 0;
                lidCol.transform.SetParent(root.transform, false);
                lidCol.transform.localPosition = new Vector3(0f, h + 0.3f, d * 0.5f + 0.12f);
                lidCol.transform.localRotation = Quaternion.Euler(-72f, 0f, 0f);
                lidCol.AddComponent<BoxCollider>().size = new Vector3(w + 0.04f, 0.035f, d + 0.04f);
            }
            else
            {
            Transform lid = Part(root.transform, "LidOpen", box, binDark, new Vector3(0f, h + 0.22f, d * 0.5f + 0.06f), new Vector3(w, t, d), new Vector3(-70f, 0f, 0f));
            lid.gameObject.layer = 0;
            Part(root.transform, "Rim", box, binDark, new Vector3(0f, h, -d * 0.5f), new Vector3(w + 0.02f, 0.03f, t + 0.02f)).gameObject.layer = 0;
            for (int i = 0; i < 2; i++)
                Part(root.transform, "Wheel", cyl, gap, new Vector3((i == 0 ? -1 : 1) * (w * 0.5f - 0.08f), 0.06f, d * 0.5f), new Vector3(0.12f, 0.04f, 0.12f), new Vector3(0f, 0f, 90f)).gameObject.layer = 0;
            }

            var trig = root.AddComponent<BoxCollider>();
            trig.isTrigger = true;
            trig.center = new Vector3(0f, h * 0.5f, 0f);
            trig.size = new Vector3(w - 2f * t, h - 0.04f, d - 2f * t);

            var labelGo = new GameObject("Label", typeof(RectTransform));
            labelGo.transform.SetParent(root.transform, false);
            labelGo.transform.localPosition = new Vector3(0f, h * 0.5f - 0.03f, -d * 0.5f - t * 0.5f - 0.03f); // trước gân của model mới
            var tmp = labelGo.AddComponent<TextMeshPro>();
            tmp.rectTransform.sizeDelta = new Vector2(w * 0.85f, h * 0.7f);
            tmp.text = "TRASH\n0/3";
            tmp.enableAutoSizing = true;
            tmp.fontSizeMin = 0.2f;
            tmp.fontSizeMax = 1.2f;
            tmp.color = new Color(0.95f, 0.95f, 0.85f);
            tmp.alignment = TextAlignmentOptions.Center;

            var bin = root.AddComponent<TrashBin>();
            var so = new SerializedObject(bin);
            so.FindProperty("label").objectReferenceValue = tmp;
            so.ApplyModifiedPropertiesWithoutUndo();
            SaveTo(root, ChoreDir, "TrashBin");
        }

        // ----- Ván sàn kêu
        {
            GameObject root = NewRoot("SqueakyBoard", 2); // trigger bắt bước chân, không chặn tia búa
            var trig = root.AddComponent<BoxCollider>();
            trig.isTrigger = true;
            trig.center = new Vector3(0f, 0.25f, 0f);
            trig.size = new Vector3(0.45f, 0.5f, 1.4f);

            Transform plank;
            var boardParts = TaskFbx("SqueakyBoard_Model", root.transform, lp, Vector3.zero);
            if (boardParts != null)
            {
                // Model Blender: ván tách đôi ở 1 đầu, vân gỗ tối, dằm gỗ, đinh cong gỉ, khe tối bên dưới
                foreach (Transform p in boardParts.Values) p.gameObject.layer = 0;
                plank = boardParts["Plank"];
                boardParts["Grain"].SetParent(plank, true);      // vênh cùng tấm ván
                boardParts["Splinters"].SetParent(plank, true);
                plank.localRotation = Quaternion.Euler(0f, 0f, 2.5f);
                plank.gameObject.layer = layerHitable;
                plank.gameObject.AddComponent<BoxCollider>();
            }
            else
            {
            Transform gapT = Part(root.transform, "Gap", box, gap, new Vector3(0f, 0.002f, 0f), new Vector3(0.38f, 0.004f, 1.36f));
            gapT.gameObject.layer = 0;
            plank = Part(root.transform, "Plank", box, boardWood, new Vector3(0f, 0.022f, 0f), new Vector3(0.32f, 0.025f, 1.3f), new Vector3(0f, 0f, 2.5f));
            plank.gameObject.layer = layerHitable;
            plank.gameObject.AddComponent<BoxCollider>();
            // Đinh cũ lòi lên + vị trí 3 đinh mới (ẩn tới khi đóng)
            Part(root.transform, "OldNail", cyl, metalMat, new Vector3(0.1f, 0.045f, 0.58f), new Vector3(0.015f, 0.03f, 0.015f), new Vector3(20f, 0f, 0f)).gameObject.layer = 0;
            }
            var nails = new GameObject[3];
            for (int i = 0; i < 3; i++)
            {
                Transform n = Part(root.transform, "Nail" + i, cyl, chrome, new Vector3(0f, 0.037f, -0.45f + i * 0.45f), new Vector3(0.035f, 0.006f, 0.035f));
                n.gameObject.layer = 0;
                nails[i] = n.gameObject;
            }
            var sb = root.AddComponent<SqueakyBoard>();
            var so = new SerializedObject(sb);
            so.FindProperty("board").objectReferenceValue = plank.GetComponent<Renderer>();
            SerializedProperty arr = so.FindProperty("nailHeads");
            arr.arraySize = nails.Length;
            for (int i = 0; i < nails.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = nails[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            SaveTo(root, ChoreDir, "SqueakyBoard");
        }

        // ----- Mảng tường bong tróc + vẽ bậy (+Z vào tường, mặt tường ở z = 0)
        {
            const float w = 1.3f, h = 1.0f;
            GameObject root = NewRoot("PaintPatch", layerInteractable);
            var col = root.AddComponent<BoxCollider>();
            col.center = new Vector3(0f, 0f, -0.03f);
            col.size = new Vector3(w, h, 0.06f);

            var graffiti = new System.Collections.Generic.List<Renderer>();
            Transform patch;
            var patchParts = TaskFbx("PaintPatch_Model", root.transform, lp, Vector3.zero);
            if (patchParts != null)
            {
                // Model Blender: lớp sơn rách mép, lỗ lộ gạch + vữa, vảy sơn cong vểnh. Sơn xong: gạch / vảy biến mất, lớp sơn đổi màu
                patch = patchParts["Peeling"];
                foreach (var kv in patchParts)
                    if (kv.Key != "Peeling") graffiti.Add(kv.Value.GetComponent<Renderer>());
                graffiti.Add(Part(root.transform, "Mould", box, mould, new Vector3(0.39f, -0.3f, -0.009f), new Vector3(0.42f, 0.16f, 0.003f), new Vector3(0f, 0f, -6f)).GetComponent<Renderer>());
            }
            else
            {
            patch = Part(root.transform, "Peeling", box, peel, new Vector3(0f, 0f, -0.006f), new Vector3(w, h, 0.01f));
            var rnd = new System.Random(7);
            for (int i = 0; i < 9; i++)
            {
                float x = (float)(rnd.NextDouble() - 0.5) * (w - 0.2f), y = (float)(rnd.NextDouble() - 0.5) * (h - 0.2f);
                float s = 0.06f + (float)rnd.NextDouble() * 0.12f;
                graffiti.Add(Part(patch, "Flake" + i, box, peelFlake, new Vector3(x / w, y / h, -0.6f), new Vector3(s / w, s * 0.7f / h, 0.4f), new Vector3(0f, 0f, (float)rnd.NextDouble() * 90f)).GetComponent<Renderer>());
            }
            graffiti.Add(Part(patch, "Mould", box, mould, new Vector3(0.3f, -0.38f, -0.5f), new Vector3(0.35f, 0.18f, 0.3f)).GetComponent<Renderer>());
            }
            graffiti.Add(Part(root.transform, "Spray1", box, sprayRed, new Vector3(-0.15f, 0.15f, -0.014f), new Vector3(0.7f, 0.06f, 0.004f), new Vector3(0f, 0f, 18f)).GetComponent<Renderer>());
            graffiti.Add(Part(root.transform, "Spray2", box, sprayRed, new Vector3(-0.1f, 0.0f, -0.014f), new Vector3(0.5f, 0.06f, 0.004f), new Vector3(0f, 0f, -25f)).GetComponent<Renderer>());
            graffiti.Add(Part(root.transform, "Spray3", box, sprayBlue, new Vector3(0.3f, 0.25f, -0.015f), new Vector3(0.06f, 0.4f, 0.004f), new Vector3(0f, 0f, 8f)).GetComponent<Renderer>());
            graffiti.Add(Part(root.transform, "Spray4", box, sprayBlue, new Vector3(0.38f, 0.1f, -0.015f), new Vector3(0.2f, 0.06f, 0.004f)).GetComponent<Renderer>());
            foreach (Transform c in root.GetComponentsInChildren<Transform>()) c.gameObject.layer = layerInteractable;

            var pp = root.AddComponent<PaintPatch>();
            var so = new SerializedObject(pp);
            so.FindProperty("patch").objectReferenceValue = patch.GetComponent<Renderer>();
            SerializedProperty arr = so.FindProperty("graffiti");
            arr.arraySize = graffiti.Count;
            for (int i = 0; i < graffiti.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = graffiti[i];
            so.ApplyModifiedPropertiesWithoutUndo();
            SaveTo(root, ChoreDir, "PaintPatch");
        }
    }
}
