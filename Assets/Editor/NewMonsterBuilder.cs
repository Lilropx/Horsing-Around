using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Dựng prefab 4 quái mới với HÌNH TẠM (khối cơ bản + VFX) để chạy được gameplay trước khi có model thật:
/// DustBunny (chỉ VFX), LampMoth (chỉ VFX), NosyNeighbor, SheetLurker. Rồi đăng ký vào MonsterDirector của scene đang mở
/// và danh sách prefab của NetMonsterProxy (client dựng bóng quái).
/// Thay model thật: giữ nguyên tên các con của "Model" (Head, HandL, HandR, Fog, Sheet...) hoặc sửa script *Visual tương ứng.
/// Tools > Horsing Around > Monsters > Build New Monsters
/// </summary>
public static class NewMonsterBuilder
{
    private const string Folder = "Assets/Prefabs/Monsters";
    private const string MatFolder = "Assets/Prefabs/Monsters/Materials";

    [MenuItem("Tools/Horsing Around/Monsters/Build New Monsters")]
    public static string Build()
    {
        if (!AssetDatabase.IsValidFolder(MatFolder)) AssetDatabase.CreateFolder(Folder, "Materials");
        var made = new List<GameObject>
        {
            Save(DustBunny()), Save(LampMoth()), Save(Neighbor()), Save(Lurker()),
        };
        string reg = Register(made);
        AssetDatabase.SaveAssets();
        return "built " + made.Count + " prefabs; " + reg;
    }

    // ================================================================ Vật liệu

    private static Material Lit(string name, Color c, float smooth = 0.2f, Color? emission = null)
    {
        string path = $"{MatFolder}/{name}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        if (emission.HasValue) { m.EnableKeyword("_EMISSION"); m.SetColor("_EmissionColor", emission.Value); m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None; }
        m.SetFloat("_Cull", 0f); // 2 mặt (cánh bướm, tấm vải)
        EditorUtility.SetDirty(m);
        return m;
    }

    private static Material Particle(string name, Color c)
    {
        string path = $"{MatFolder}/{name}.mat";
        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")); AssetDatabase.CreateAsset(m, path); }
        m.SetColor("_BaseColor", c);
        m.SetTexture("_BaseMap", AssetDatabase.GetBuiltinExtraResource<Texture2D>("Default-Particle.psd"));
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetInt("_ZWrite", 0);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = 3000;
        EditorUtility.SetDirty(m);
        return m;
    }

    // ================================================================ Khung chung

    private static GameObject Root<T>(string name, float radius, float height, float speed) where T : MonsterBase
    {
        var root = new GameObject(name);
        var agent = root.AddComponent<NavMeshAgent>();
        agent.radius = radius;
        agent.height = height;
        agent.speed = speed;
        agent.angularSpeed = 360f;
        agent.acceleration = 12f;
        agent.stoppingDistance = 0.2f;
        root.AddComponent<T>();
        var model = new GameObject("Model");
        model.transform.SetParent(root.transform, false);
        return root;
    }

    private static Transform Model(GameObject root) => root.transform.Find("Model");

    /// <summary>
    /// Model lowpoly dựng trong Blender (ArtSource/NeighborLurker.blend): mỗi bộ phận là một mesh rời đúng tên mà script *Visual
    /// điều khiển (Head, HandL, HandR, Sheet, AngryForm...). Chép các bộ phận vào 'model'. Không có file -> false (dùng hình tạm).
    /// </summary>
    private static bool UseFbxParts(Transform model, string fbxPath)
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(fbxPath);
        if (fbx == null) return false;
        GameObject inst = Object.Instantiate(fbx);
        var parts = new List<Transform>();
        foreach (Transform c in inst.transform) parts.Add(c);
        foreach (Transform c in parts) c.SetParent(model, false);
        Object.DestroyImmediate(inst);
        return true;
    }

    private const string ModelDir = "Assets/Art/MonsterModels";

    private static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
    {
        GameObject g = GameObject.CreatePrimitive(type);
        g.name = name;
        Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        g.GetComponent<Renderer>().sharedMaterial = mat;
        return g;
    }

    private static ParticleSystem Particles(string name, Transform parent, Vector3 pos, Material mat, float rate, Vector2 life, Vector2 size,
        Vector2 speed, float radius, Color color, float gravity = 0f)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life.x, life.y);
        main.startSize = new ParticleSystem.MinMaxCurve(size.x, size.y);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
        main.startColor = color;
        main.gravityModifier = gravity;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.maxParticles = 200;
        var em = ps.emission; em.rateOverTime = rate;
        var sh = ps.shape; sh.shapeType = ParticleSystemShapeType.Sphere; sh.radius = radius;
        var col = ps.colorOverLifetime; col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        go.GetComponent<ParticleSystemRenderer>().sharedMaterial = mat;
        return ps;
    }

    // ================================================================ Bụi Bông (chỉ VFX + mắt)

    private static GameObject DustBunny()
    {
        GameObject root = Root<DustBunny>("DustBunny", 0.35f, 0.5f, 2.4f);
        Transform model = Model(root);
        model.gameObject.AddComponent<DustBunnyVisual>();
        Material fluff = Particle("DustFluff", new Color(0.6f, 0.56f, 0.5f, 0.9f));
        Material core = Lit("DustCore", new Color(0.45f, 0.42f, 0.38f), 0f);
        Material white = Lit("EyeWhite", Color.white, 0.6f, new Color(0.25f, 0.25f, 0.25f));
        Material black = Lit("EyeBlack", Color.black, 0.8f);
        Vector3[] spots = { new Vector3(0.25f, 0f, 0.1f), new Vector3(-0.22f, 0f, 0.18f), new Vector3(0.05f, 0f, -0.25f), new Vector3(-0.15f, 0f, -0.1f) };
        for (int i = 0; i < spots.Length; i++)
        {
            var b = new GameObject("Bunny" + i).transform;
            b.SetParent(model, false);
            b.localPosition = spots[i] + Vector3.up * 0.14f;
            float s = 0.2f + 0.04f * i;
            Prim(PrimitiveType.Sphere, "Core", b, Vector3.zero, Vector3.one * s, core);
            Particles("Fuzz", b, Vector3.zero, fluff, 40f, new Vector2(0.3f, 0.6f), new Vector2(0.06f, 0.14f), new Vector2(0.02f, 0.08f), s * 0.55f, new Color(0.7f, 0.66f, 0.6f, 0.9f));
            foreach (float side in new[] { -1f, 1f })
            {
                GameObject eye = Prim(PrimitiveType.Sphere, "Eye", b, new Vector3(side * s * 0.22f, s * 0.12f, s * 0.42f), Vector3.one * s * 0.28f, white);
                Prim(PrimitiveType.Sphere, "Pupil", eye.transform, new Vector3(0f, 0f, 0.35f), Vector3.one * 0.5f, black);
            }
        }
        return root;
    }

    // ================================================================ Bướm Đèn (chỉ VFX + cánh)

    private static GameObject LampMoth()
    {
        GameObject root = Root<LampMoth>("LampMoth", 0.3f, 1.5f, 1.8f);
        Transform model = Model(root);
        model.gameObject.AddComponent<LampMothVisual>();
        Material wing = Lit("MothWing", new Color(0.86f, 0.8f, 0.66f), 0.05f, new Color(0.12f, 0.1f, 0.07f));
        Material scales = Particle("MothDust", new Color(0.85f, 0.78f, 0.6f, 0.6f));
        for (int i = 0; i < 12; i++)
        {
            var m = new GameObject("Moth" + i).transform;
            m.SetParent(model, false);
            m.localPosition = new Vector3(Mathf.Cos(i) * 0.8f, 1.3f, Mathf.Sin(i) * 0.8f);
            Prim(PrimitiveType.Quad, "WingL", m, new Vector3(-0.5f, 0f, 0f), new Vector3(1f, 0.7f, 1f), wing).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            Prim(PrimitiveType.Quad, "WingR", m, new Vector3(0.5f, 0f, 0f), new Vector3(1f, 0.7f, 1f), wing).transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        }
        Particles("WingDust", model, Vector3.up * 1.3f, scales, 25f, new Vector2(0.8f, 1.6f), new Vector2(0.02f, 0.05f), new Vector2(0.05f, 0.2f), 0.7f, new Color(0.9f, 0.82f, 0.62f, 0.7f), 0.05f);
        return root;
    }

    // ================================================================ Hàng Xóm Tò Mò (hình tạm)

    private static GameObject Neighbor()
    {
        GameObject root = Root<NosyNeighbor>("NosyNeighbor", 0.3f, 1.8f, 0f);
        root.AddComponent<NosyNeighborVisual>();
        Transform model = Model(root);
        Material coat = Lit("NeighborCoat", new Color(0.18f, 0.2f, 0.22f), 0.1f);
        Material skin = Lit("NeighborSkin", new Color(0.72f, 0.74f, 0.68f), 0.35f, new Color(0.05f, 0.06f, 0.05f));
        Material black = Lit("EyeBlack", Color.black, 0.8f);
        Material fog = Particle("WindowFog", new Color(0.9f, 0.95f, 1f, 0.35f));
        if (!UseFbxParts(model, ModelDir + "/NosyNeighbor_Model.fbx"))
        {
            Prim(PrimitiveType.Capsule, "Body", model, new Vector3(0f, 0.95f, 0f), new Vector3(0.55f, 0.5f, 0.35f), coat);
            GameObject head = Prim(PrimitiveType.Sphere, "Head", model, new Vector3(0f, 1.58f, 0.05f), new Vector3(0.34f, 0.4f, 0.34f), skin);
            foreach (float side in new[] { -1f, 1f })
                Prim(PrimitiveType.Sphere, "Eye", head.transform, new Vector3(side * 0.22f, 0.08f, 0.42f), new Vector3(0.22f, 0.26f, 0.1f), black);
            Prim(PrimitiveType.Sphere, "Mouth", head.transform, new Vector3(0f, -0.25f, 0.44f), new Vector3(0.3f, 0.08f, 0.08f), black);
            Prim(PrimitiveType.Sphere, "HandL", model, new Vector3(-0.28f, 1.4f, 0.28f), new Vector3(0.14f, 0.18f, 0.05f), skin);
            Prim(PrimitiveType.Sphere, "HandR", model, new Vector3(0.28f, 1.4f, 0.28f), new Vector3(0.14f, 0.18f, 0.05f), skin);
        }
        Particles("Fog", model, new Vector3(0f, 1.45f, 0.33f), fog, 6f, new Vector2(1.2f, 2f), new Vector2(0.15f, 0.3f), new Vector2(0f, 0.02f), 0.05f, new Color(0.92f, 0.96f, 1f, 0.35f));
        return root;
    }

    // ================================================================ Kẻ Dưới Tấm Phủ (hình tạm)

    private static GameObject Lurker()
    {
        GameObject root = Root<SheetLurker>("SheetLurker", 0.45f, 1.2f, 1.6f);
        root.AddComponent<SheetLurkerVisual>();
        var cc = root.AddComponent<CapsuleCollider>();
        cc.radius = 0.5f; cc.height = 1.1f; cc.center = new Vector3(0f, 0.55f, 0f);
        Transform model = Model(root);
        Material cloth = Lit("DustSheet", new Color(0.82f, 0.8f, 0.74f), 0.05f);
        Material arm = Lit("LurkerArm", new Color(0.32f, 0.3f, 0.3f), 0.2f);
        Material mist = Particle("ColdMist", new Color(0.75f, 0.85f, 1f, 0.25f));
        if (UseFbxParts(model, ModelDir + "/SheetLurker_Model.fbx"))
        {
            foreach (string n in new[] { "HandL", "HandR", "Sheet/AngryForm" })
            {
                Transform t = model.Find(n);
                if (t != null) t.gameObject.SetActive(false);
            }
        }
        else
        {
            Prim(PrimitiveType.Sphere, "Sheet", model, new Vector3(0f, 0.45f, 0f), new Vector3(1.05f, 0.9f, 0.85f), cloth);
            Prim(PrimitiveType.Cylinder, "Hem", model, new Vector3(0f, 0.08f, 0f), new Vector3(1.1f, 0.08f, 0.9f), cloth);
            GameObject hl = Prim(PrimitiveType.Capsule, "HandL", model, new Vector3(-0.3f, 0.75f, 0.55f), new Vector3(0.12f, 0.45f, 0.12f), arm);
            GameObject hr = Prim(PrimitiveType.Capsule, "HandR", model, new Vector3(0.3f, 0.75f, 0.55f), new Vector3(0.12f, 0.45f, 0.12f), arm);
            hl.transform.localRotation = hr.transform.localRotation = Quaternion.Euler(70f, 0f, 0f);
            hl.SetActive(false); hr.SetActive(false);
        }
        Particles("Mist", model, new Vector3(0f, 0.2f, 0f), mist, 3f, new Vector2(2f, 3.5f), new Vector2(0.25f, 0.5f), new Vector2(0.02f, 0.06f), 0.5f, new Color(0.78f, 0.88f, 1f, 0.22f), -0.02f);

        var pull = new GameObject("PullZone");
        pull.transform.SetParent(model, false);
        pull.transform.localPosition = new Vector3(0f, 0.6f, 0f);
        int layer = LayerMask.NameToLayer("Interactable");
        if (layer >= 0) pull.layer = layer;
        var pc = pull.AddComponent<BoxCollider>();
        pc.isTrigger = true;
        pc.size = new Vector3(1.3f, 1.3f, 1.3f);
        pull.AddComponent<LurkerPullInteractable>();
        return root;
    }

    // ================================================================ Lưu + đăng ký

    private static GameObject Save(GameObject root)
    {
        string path = $"{Folder}/{root.name}.prefab";
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return prefab;
    }

    private static string Register(List<GameObject> prefabs)
    {
        string log = "";
        // MonsterDirector trong scene đang mở
        MonsterDirector dir = Object.FindFirstObjectByType<MonsterDirector>();
        if (dir != null)
        {
            var so = new SerializedObject(dir);
            SerializedProperty list = so.FindProperty("monsters");
            foreach (GameObject p in prefabs)
            {
                MonsterBase mb = p.GetComponent<MonsterBase>();
                int idx = -1;
                for (int i = 0; i < list.arraySize; i++)
                    if (list.GetArrayElementAtIndex(i).FindPropertyRelative("prefab").objectReferenceValue == mb) idx = i;
                if (idx < 0) { idx = list.arraySize; list.InsertArrayElementAtIndex(idx); }
                SerializedProperty e = list.GetArrayElementAtIndex(idx);
                e.FindPropertyRelative("prefab").objectReferenceValue = mb;
                e.FindPropertyRelative("required").boolValue = false;
                e.FindPropertyRelative("weight").floatValue = 1f;
                e.FindPropertyRelative("maxCount").intValue = 2;
                e.FindPropertyRelative("extraCountAtDifficulty").floatValue = 1f;
                e.FindPropertyRelative("cost").intValue = mb.Tier == MonsterBase.MonsterTier.Easy ? 1 : 2;
                e.FindPropertyRelative("minDifficulty").floatValue = mb.Tier == MonsterBase.MonsterTier.Easy ? 0.2f : mb.Tier == MonsterBase.MonsterTier.Medium ? 0.4f : 0.55f;
                e.FindPropertyRelative("anchored").boolValue = !(mb is NosyNeighbor); // hàng xóm không ngủ ở phòng neo
            }
            so.ApplyModifiedProperties();
            EditorSceneManager.MarkSceneDirty(dir.gameObject.scene);
            EditorSceneManager.SaveScene(dir.gameObject.scene);
            log += "director entries=" + list.arraySize + "; ";
        }
        else log += "no MonsterDirector in open scene; ";

        // NetMonsterProxy: client dựng bóng quái theo tên prefab
        const string proxyPath = "Assets/Resources/Net/NetMonsterProxy.prefab";
        GameObject proxyRoot = PrefabUtility.LoadPrefabContents(proxyPath);
        NetMonsterProxy proxy = proxyRoot.GetComponent<NetMonsterProxy>();
        var pso = new SerializedObject(proxy);
        SerializedProperty arr = pso.FindProperty("monsterPrefabs");
        foreach (GameObject p in prefabs)
        {
            bool has = false;
            for (int i = 0; i < arr.arraySize; i++) if (arr.GetArrayElementAtIndex(i).objectReferenceValue == p) has = true;
            if (has) continue;
            arr.InsertArrayElementAtIndex(arr.arraySize);
            arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = p;
        }
        pso.ApplyModifiedProperties();
        PrefabUtility.SaveAsPrefabAsset(proxyRoot, proxyPath);
        PrefabUtility.UnloadPrefabContents(proxyRoot);
        log += "proxy prefabs=" + arr.arraySize;
        return log;
    }
}
