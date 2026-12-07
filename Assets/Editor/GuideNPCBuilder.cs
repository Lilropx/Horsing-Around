using TMPro;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Dựng prefab NPC hướng dẫn (Assets/Resources/Characters/GuideNPC.prefab) từ model nhân vật:
/// bỏ Camera / Light đi kèm file .blend, thu nhỏ cho cao ~1.05 m (người chơi ~1 m), collider, bong bóng thoại, GuideNPC.
/// Clip "Idle" / "Point" trong file model (hoặc Resources/Guide) được tự gán.
/// Menu: Tools > Horsing Around > Build Guide NPC. Chạy lại sau khi thêm animation vào model.
/// </summary>
public static class GuideNPCBuilder
{
    public const string ModelPath = "Assets/NewCharacter36 applyvVerCutcolorONE.blend";
    public const string PrefabPath = "Assets/Resources/Characters/GuideNPC.prefab";
    private const float TargetHeight = 1.05f;

    [MenuItem("Tools/Horsing Around/Build Guide NPC")]
    private static void Menu() => EditorUtility.DisplayDialog("Guide NPC", Build(), "OK");

    public static string Build()
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        if (model == null) return "Không thấy model: " + ModelPath;

        var root = new GameObject("GuideNPC");
        root.layer = LayerMask.NameToLayer("Interactable");
        var body = (GameObject)PrefabUtility.InstantiatePrefab(model);
        PrefabUtility.UnpackPrefabInstance(body, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        body.name = "Model";
        body.transform.SetParent(root.transform, false);
        foreach (Camera c in body.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(c.gameObject);
        foreach (Light l in body.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(l.gameObject);

        // Thu nhỏ theo chiều cao thật của mesh, chân chạm đất
        Bounds b = Bounds(body);
        float k = TargetHeight / Mathf.Max(0.01f, b.size.y);
        body.transform.localScale = Vector3.one * k;
        b = Bounds(body);
        body.transform.localPosition = new Vector3(0f, -b.min.y, 0f);
        foreach (Renderer r in body.GetComponentsInChildren<Renderer>(true))
        {
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            if (r is SkinnedMeshRenderer smr) smr.updateWhenOffscreen = true; // dáng tay tự tạo bằng code
        }

        Animator anim = body.GetComponent<Animator>();
        if (anim == null) anim = body.AddComponent<Animator>();
        anim.applyRootMotion = false;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        if (anim.avatar == null)
            foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(ModelPath))
                if (o is Avatar av) { anim.avatar = av; break; }

        var col = root.AddComponent<CapsuleCollider>();
        col.radius = 0.22f;
        col.height = TargetHeight;
        col.center = new Vector3(0f, TargetHeight * 0.5f, 0f);

        // Bong bóng thoại: nền tối + chữ, quay về camera lúc chạy
        var bubbleRoot = new GameObject("Bubble").transform;
        bubbleRoot.SetParent(root.transform, false);
        bubbleRoot.localPosition = new Vector3(0f, TargetHeight + 0.32f, 0f);
        var bg = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.DestroyImmediate(bg.GetComponent<Collider>());
        bg.name = "Panel";
        bg.transform.SetParent(bubbleRoot, false);
        bg.transform.localPosition = new Vector3(0f, 0f, 0.005f);
        bg.transform.localScale = new Vector3(0.95f, 0.42f, 1f);
        const string matPath = "Assets/Resources/Characters/GuideBubble.mat";
        System.IO.Directory.CreateDirectory("Assets/Resources/Characters");
        var bgMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        bool newMat = bgMat == null;
        if (newMat) bgMat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        bgMat.SetColor("_BaseColor", new Color(0.06f, 0.05f, 0.05f, 0.82f));
        bgMat.SetFloat("_Surface", 1f);
        bgMat.SetOverrideTag("RenderType", "Transparent");
        bgMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        bgMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        bgMat.SetInt("_ZWrite", 0);
        bgMat.renderQueue = 3000;
        bgMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        if (newMat) AssetDatabase.CreateAsset(bgMat, matPath);
        else EditorUtility.SetDirty(bgMat);
        bg.GetComponent<Renderer>().sharedMaterial = bgMat;
        var textGo = new GameObject("Text", typeof(RectTransform));
        textGo.transform.SetParent(bubbleRoot, false);
        var tmp = textGo.AddComponent<TextMeshPro>();
        tmp.rectTransform.sizeDelta = new Vector2(0.88f, 0.38f);
        tmp.enableAutoSizing = true;
        tmp.fontSizeMin = 0.3f;
        tmp.fontSizeMax = 1.2f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = new Color(0.95f, 0.93f, 0.88f);
        tmp.text = "SUPERVISOR";
        // Chữ TMP dựng hướng về -Z: lật bong bóng để mặt chữ quay về phía camera khi LookRotation(bubble - cam)
        bubbleRoot.localRotation = Quaternion.identity;

        var npc = root.AddComponent<GuideNPC>();
        var so = new SerializedObject(npc);
        so.FindProperty("animator").objectReferenceValue = anim;
        so.FindProperty("bubble").objectReferenceValue = tmp;
        so.FindProperty("bubbleRoot").objectReferenceValue = bubbleRoot;
        string clips = "";
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(ModelPath))
        {
            if (!(o is AnimationClip c) || c.name.StartsWith("__preview")) continue;
            string n = c.name.ToLowerInvariant();
            if (n.Contains("idle")) { so.FindProperty("idleClip").objectReferenceValue = c; clips += " idle=" + c.name; }
            else if (n.Contains("point") || n.Contains("guide") || n.Contains("show")) { so.FindProperty("pointClip").objectReferenceValue = c; clips += " point=" + c.name; }
        }
        so.ApplyModifiedPropertiesWithoutUndo();

        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        return $"Đã tạo {PrefabPath} (scale {k:0.000}){(clips.Length > 0 ? " clips:" + clips : " - chưa có animation, dùng dáng tự tạo")}";
    }

    private static Bounds Bounds(GameObject g)
    {
        Renderer[] rs = g.GetComponentsInChildren<Renderer>();
        Bounds b = rs[0].bounds;
        foreach (Renderer r in rs) b.Encapsulate(r.bounds);
        return b;
    }
}
