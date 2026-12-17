using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Dựng prefab hàng của cửa hàng HauntMart vào Assets/Resources/Shop/:
///  - Dụng cụ cũ / mới: biến thể của búa, búa tạ, cây lau có sẵn (đổi màu vật liệu + thông số).
///  - Đồ chống quái: flashbang, nước thánh, thánh giá, còi hơi (ghép từ khối cơ bản).
/// Menu: Tools > Horsing Around > Build Shop Items.
/// </summary>
public static class ShopItemBuilder
{
    private const string Dir = "Assets/Resources/Shop";
    private const string MatDir = "Assets/Resources/Shop/Materials";

    [MenuItem("Tools/Horsing Around/Build Shop Items")]
    private static void Menu() => EditorUtility.DisplayDialog("Shop items", Build(), "OK");

    public static string Build()
    {
        System.IO.Directory.CreateDirectory(MatDir);
        var log = new List<string>();

        log.Add(Variant("Assets/Prefabs/Props/Hammer.prefab", "UsedHammer", "Second-hand Hammer", new Color(0.62f, 0.48f, 0.38f), 0.35f,
            so => { F(so, "cooldown", 0.55f); F(so, "swingTime", 0.42f); }));
        log.Add(Variant("Assets/Prefabs/Props/Hammer.prefab", "ProHammer", "ProStrike Hammer", new Color(1f, 0.55f, 0.12f), 0.55f,
            so => { F(so, "cooldown", 0.22f); F(so, "swingTime", 0.2f); I(so, "nailHitsPerSwing", 2); Mul(so, "damage", 1.5f); }));
        log.Add(Variant("Assets/Prefabs/Props/Sledgehammer.prefab", "UsedSledgehammer", "Dented Sledgehammer", new Color(0.6f, 0.46f, 0.36f), 0.35f,
            so => { F(so, "cooldown", 1.2f); F(so, "swingTime", 0.7f); Mul(so, "damage", 0.75f); }));
        log.Add(Variant("Assets/Prefabs/Props/ScrubBrush.prefab", "UsedMop", "Hand-me-down Mop", new Color(0.6f, 0.58f, 0.5f), 0.45f,
            so => { F(so, "cleanPower", 0.65f); TintRef(so, "stickMaterial", new Color(0.6f, 0.58f, 0.5f), 0.45f, "UsedMop"); TintRef(so, "headMaterial", new Color(0.6f, 0.58f, 0.5f), 0.45f, "UsedMop"); TintRef(so, "strandMaterial", new Color(0.55f, 0.5f, 0.42f), 0.6f, "UsedMop"); }));
        log.Add(Variant("Assets/Prefabs/Props/ScrubBrush.prefab", "TurboMop", "TurboMop 3000", new Color(1f, 0.85f, 0.1f), 0.6f,
            so => { F(so, "cleanPower", 2.3f); F(so, "cleanRadius", 0.62f); I(so, "strandCount", 20); TintRef(so, "headMaterial", new Color(1f, 0.85f, 0.1f), 0.7f, "TurboMop"); TintRef(so, "strandMaterial", new Color(0.2f, 0.9f, 1f), 0.8f, "TurboMop"); TintRef(so, "stickMaterial", new Color(0.15f, 0.15f, 0.18f), 0.7f, "TurboMop"); }));

        log.Add(Flashbang());
        log.Add(HolyWater());
        log.Add(Crucifix());
        log.Add(AirHorn());
        log.Add(BugSpray());
        AssetDatabase.SaveAssets();
        return string.Join("\n", log);
    }

    // ================================================================ Biến thể dụng cụ có sẵn

    private static string Variant(string src, string name, string prompt, Color tint, float amount, System.Action<SerializedObject> tune)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(src);
        if (prefab == null) return "MISSING " + src;
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        PrefabUtility.UnpackPrefabInstance(go, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        go.name = name;
        go.GetComponent<PickableItem>().promptMessage = prompt;
        foreach (Renderer r in go.GetComponentsInChildren<Renderer>(true))
        {
            Material[] mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++) mats[i] = Tinted(mats[i], tint, amount, name);
            r.sharedMaterials = mats;
        }
        UsableItem tool = go.GetComponent<UsableItem>();
        if (tool != null)
        {
            var so = new SerializedObject(tool);
            tune(so);
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        return Save(go, name);
    }

    private static void F(SerializedObject so, string field, float v) { SerializedProperty p = so.FindProperty(field); if (p != null) p.floatValue = v; }
    private static void I(SerializedObject so, string field, int v) { SerializedProperty p = so.FindProperty(field); if (p != null) p.intValue = v; }
    private static void Mul(SerializedObject so, string field, float k) { SerializedProperty p = so.FindProperty(field); if (p != null) p.floatValue *= k; }

    private static void TintRef(SerializedObject so, string field, Color tint, float amount, string tag)
    {
        SerializedProperty p = so.FindProperty(field);
        if (p != null && p.objectReferenceValue is Material m) p.objectReferenceValue = Tinted(m, tint, amount, tag);
    }

    private static Material Tinted(Material src, Color tint, float amount, string tag)
    {
        if (src == null) return null;
        string path = $"{MatDir}/{tag}_{src.name.Replace(" (Instance)", "")}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(src); AssetDatabase.CreateAsset(m, path); }
        else m.CopyPropertiesFromMaterial(src);
        Color c = src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : Color.white;
        Color t = Color.Lerp(c, new Color(c.r * tint.r * 1.4f, c.g * tint.g * 1.4f, c.b * tint.b * 1.4f) * 0.5f + tint * 0.5f, amount);
        t.a = c.a;
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", t);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", Mathf.Lerp(m.GetFloat("_Smoothness"), tag.StartsWith("Used") ? 0.1f : 0.6f, 0.6f));
        EditorUtility.SetDirty(m);
        return m;
    }

    // ================================================================ Đồ chống quái (ghép khối)

    private static string Flashbang()
    {
        GameObject root = Root("Flashbang", "Flashbang (throw it!)", "flashbang", 0.4f, new Vector3(0.05f, -0.04f, 0.06f), new Vector3(0f, 0f, 10f));
        Part(root, PrimitiveType.Cylinder, "Body", new Vector3(0f, 0.065f, 0f), new Vector3(0.055f, 0.055f, 0.055f), Vector3.zero, Mat("FB_Body", new Color(0.24f, 0.3f, 0.2f), 0.25f));
        Part(root, PrimitiveType.Cylinder, "Cap", new Vector3(0f, 0.13f, 0f), new Vector3(0.04f, 0.012f, 0.04f), Vector3.zero, Mat("FB_Metal", new Color(0.6f, 0.62f, 0.64f), 0.7f, 0.8f));
        Part(root, PrimitiveType.Cube, "Lever", new Vector3(0.03f, 0.085f, 0f), new Vector3(0.008f, 0.09f, 0.018f), new Vector3(0f, 0f, -8f), Mat("FB_Metal", new Color(0.6f, 0.62f, 0.64f), 0.7f, 0.8f));
        Part(root, PrimitiveType.Cylinder, "Ring", new Vector3(-0.018f, 0.145f, 0f), new Vector3(0.025f, 0.003f, 0.025f), new Vector3(90f, 0f, 0f), Mat("FB_Metal", new Color(0.6f, 0.62f, 0.64f), 0.7f, 0.8f));
        Part(root, PrimitiveType.Cube, "Stripe", new Vector3(0f, 0.1f, 0f), new Vector3(0.057f, 0.01f, 0.057f), Vector3.zero, Mat("FB_Stripe", new Color(0.95f, 0.8f, 0.1f), 0.3f));
        Box(root, new Vector3(0f, 0.07f, 0f), new Vector3(0.06f, 0.15f, 0.06f));
        root.AddComponent<Flashbang>();
        return Save(root, "Flashbang");
    }

    private static string HolyWater()
    {
        GameObject root = Root("HolyWater", "Holy Water (throw it!)", "holy_water", 0.5f, new Vector3(0.05f, -0.05f, 0.06f), Vector3.zero);
        Material glass = Mat("HW_Glass", new Color(0.55f, 0.8f, 1f, 0.55f), 0.9f, 0f, true);
        Part(root, PrimitiveType.Cylinder, "Bottle", new Vector3(0f, 0.07f, 0f), new Vector3(0.07f, 0.07f, 0.07f), Vector3.zero, glass);
        Part(root, PrimitiveType.Cylinder, "Neck", new Vector3(0f, 0.16f, 0f), new Vector3(0.028f, 0.025f, 0.028f), Vector3.zero, glass);
        Part(root, PrimitiveType.Cylinder, "Cork", new Vector3(0f, 0.19f, 0f), new Vector3(0.024f, 0.012f, 0.024f), Vector3.zero, Mat("HW_Cork", new Color(0.55f, 0.38f, 0.22f), 0.1f));
        Material white = Mat("HW_Label", new Color(0.97f, 0.95f, 0.88f), 0.2f);
        Part(root, PrimitiveType.Cube, "CrossV", new Vector3(0f, 0.075f, -0.035f), new Vector3(0.012f, 0.06f, 0.004f), Vector3.zero, white);
        Part(root, PrimitiveType.Cube, "CrossH", new Vector3(0f, 0.088f, -0.035f), new Vector3(0.036f, 0.012f, 0.004f), Vector3.zero, white);
        Box(root, new Vector3(0f, 0.095f, 0f), new Vector3(0.07f, 0.19f, 0.07f));
        root.AddComponent<HolyWater>();
        return Save(root, "HolyWater");
    }

    private static string Crucifix()
    {
        GameObject root = Root("Crucifix", "Blessed Crucifix", "crucifix", 0.6f, new Vector3(0.02f, 0.02f, 0.08f), Vector3.zero);
        var model = new GameObject("Model");
        model.transform.SetParent(root.transform, false);
        model.layer = root.layer;
        Material wood = Mat("CR_Wood", new Color(0.42f, 0.25f, 0.13f), 0.35f);
        Material gold = Mat("CR_Gold", new Color(1f, 0.8f, 0.35f), 0.8f, 0.9f);
        Part(model, PrimitiveType.Cube, "Vertical", new Vector3(0f, 0.13f, 0f), new Vector3(0.035f, 0.27f, 0.025f), Vector3.zero, wood);
        Part(model, PrimitiveType.Cube, "Horizontal", new Vector3(0f, 0.19f, 0f), new Vector3(0.16f, 0.035f, 0.025f), Vector3.zero, wood);
        Part(model, PrimitiveType.Cube, "InlayV", new Vector3(0f, 0.13f, -0.0135f), new Vector3(0.012f, 0.24f, 0.003f), Vector3.zero, gold);
        Part(model, PrimitiveType.Cube, "InlayH", new Vector3(0f, 0.19f, -0.0135f), new Vector3(0.13f, 0.012f, 0.003f), Vector3.zero, gold);
        var lg = new GameObject("Glow");
        lg.transform.SetParent(model.transform, false);
        lg.transform.localPosition = new Vector3(0f, 0.18f, -0.06f);
        var light = lg.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = new Color(1f, 0.85f, 0.5f);
        light.range = 3.5f;
        light.intensity = 0f;
        light.enabled = false;
        Box(root, new Vector3(0f, 0.13f, 0f), new Vector3(0.16f, 0.27f, 0.03f));
        Crucifix c = root.AddComponent<Crucifix>();
        var so = new SerializedObject(c);
        so.FindProperty("model").objectReferenceValue = model.transform;
        so.FindProperty("glow").objectReferenceValue = light;
        so.ApplyModifiedPropertiesWithoutUndo();
        return Save(root, "Crucifix");
    }

    private static string AirHorn()
    {
        GameObject root = Root("AirHorn", "Air Horn", "air_horn", 0.5f, new Vector3(0.05f, -0.03f, 0.08f), new Vector3(0f, 0f, 0f));
        Part(root, PrimitiveType.Cylinder, "Can", new Vector3(0f, 0.065f, 0f), new Vector3(0.06f, 0.065f, 0.06f), Vector3.zero, Mat("AH_Can", new Color(0.85f, 0.12f, 0.1f), 0.5f, 0.3f));
        Part(root, PrimitiveType.Cylinder, "Valve", new Vector3(0f, 0.14f, 0f), new Vector3(0.03f, 0.012f, 0.03f), Vector3.zero, Mat("AH_Black", new Color(0.12f, 0.12f, 0.13f), 0.4f));
        Material horn = Mat("AH_Horn", new Color(0.95f, 0.95f, 0.92f), 0.5f);
        Part(root, PrimitiveType.Cylinder, "Tube", new Vector3(0f, 0.16f, 0.05f), new Vector3(0.02f, 0.05f, 0.02f), new Vector3(90f, 0f, 0f), horn);
        Part(root, PrimitiveType.Cylinder, "Bell", new Vector3(0f, 0.16f, 0.11f), new Vector3(0.055f, 0.015f, 0.055f), new Vector3(90f, 0f, 0f), horn);
        Box(root, new Vector3(0f, 0.08f, 0.03f), new Vector3(0.065f, 0.17f, 0.13f));
        root.AddComponent<AirHorn>();
        return Save(root, "AirHorn");
    }

    private static string BugSpray()
    {
        GameObject root = Root("BugSpray", "KILL-IT Bug Spray", "bug_spray", 0.4f, new Vector3(0.05f, -0.04f, 0.08f), Vector3.zero);
        Part(root, PrimitiveType.Cylinder, "Can", new Vector3(0f, 0.09f, 0f), new Vector3(0.055f, 0.09f, 0.055f), Vector3.zero, Mat("BS_Can", new Color(0.15f, 0.65f, 0.2f), 0.6f, 0.4f));
        Part(root, PrimitiveType.Cylinder, "Label", new Vector3(0f, 0.09f, 0f), new Vector3(0.057f, 0.04f, 0.057f), Vector3.zero, Mat("BS_Label", new Color(0.95f, 0.85f, 0.1f), 0.3f));
        Part(root, PrimitiveType.Sphere, "Shoulder", new Vector3(0f, 0.18f, 0f), new Vector3(0.055f, 0.025f, 0.055f), Vector3.zero, Mat("BS_Metal", new Color(0.75f, 0.75f, 0.78f), 0.8f, 0.9f));
        Part(root, PrimitiveType.Cube, "Nozzle", new Vector3(0f, 0.2f, 0.012f), new Vector3(0.02f, 0.02f, 0.03f), Vector3.zero, Mat("BS_Cap", new Color(0.9f, 0.15f, 0.1f), 0.4f));
        Box(root, new Vector3(0f, 0.1f, 0f), new Vector3(0.06f, 0.21f, 0.06f));
        root.AddComponent<BugSpray>();
        return Save(root, "BugSpray");
    }

    // ================================================================ Tiện ích

    private static GameObject Root(string name, string prompt, string id, float mass, Vector3 holdOffset, Vector3 holdEuler)
    {
        var root = new GameObject(name);
        root.layer = LayerMask.NameToLayer("Interactable");
        var rb = root.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        var pi = root.AddComponent<PickableItem>();
        pi.itemId = id;
        pi.promptMessage = prompt;
        pi.holdOffset = holdOffset;
        pi.holdEuler = holdEuler;
        return root;
    }

    private static void Part(GameObject parent, PrimitiveType type, string name, Vector3 pos, Vector3 scale, Vector3 euler, Material mat)
    {
        GameObject p = GameObject.CreatePrimitive(type);
        p.name = name;
        Object.DestroyImmediate(p.GetComponent<Collider>());
        p.transform.SetParent(parent.transform, false);
        p.transform.localPosition = pos;
        p.transform.localScale = scale;
        p.transform.localEulerAngles = euler;
        p.layer = parent.layer;
        var r = p.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
    }

    private static void Box(GameObject root, Vector3 center, Vector3 size)
    {
        var b = root.AddComponent<BoxCollider>();
        b.center = center;
        b.size = size;
    }

    private static Material Mat(string name, Color c, float smooth, float metal = 0f, bool transparent = false)
    {
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        m.SetFloat("_Metallic", metal);
        if (transparent)
        {
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    private static string Save(GameObject go, string name)
    {
        string path = $"{Dir}/{name}.prefab";
        PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
        return "OK " + path;
    }
}
