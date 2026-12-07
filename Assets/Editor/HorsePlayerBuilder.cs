using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Dựng prefab model người chơi (Assets/Resources/Characters/HorsePlayer.prefab) từ HorseHandyman_Animated.fbx:
///  - Đặt lại tên clip ("HorseHandyman_Rig|Walk" -> "Walk") + bật lặp cho clip đi / chạy / đứng / cầm đồ.
///  - Thu nhỏ cho cao ~1 m (cỡ người chơi), gắn HorseAvatarRig + danh sách clip.
/// Menu: Tools > Horsing Around > Build Horse Player. Chạy lại sau khi sửa model / thêm animation.
/// </summary>
public static class HorsePlayerBuilder
{
    public const string ModelPath = "Assets/HorseHandyman_Animated.fbx";
    public const string PrefabPath = "Assets/Resources/Characters/HorsePlayer.prefab";
    public const float TargetHeight = 1.0f;

    private static readonly HashSet<string> Looping = new HashSet<string>
    {
        "Idle", "Walk", "Walk_Back", "Strafe_L", "Strafe_R", "Run", "Crouch_Idle", "Crouch_Walk", "Fall",
        "Hold_Small", "Carry_Big", "Scrub", "Scared_Idle"
    };

    [MenuItem("Tools/Horsing Around/Build Horse Player")]
    private static void Menu() => EditorUtility.DisplayDialog("Horse Player", Build(), "OK");

    public static string Build()
    {
        var imp = AssetImporter.GetAtPath(ModelPath) as ModelImporter;
        if (imp == null) return "Không thấy model: " + ModelPath;
        ConfigureImporter(imp);

        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ModelPath);
        AnimationClip[] clips = AssetDatabase.LoadAllAssetsAtPath(ModelPath).OfType<AnimationClip>()
            .Where(c => !c.name.StartsWith("__preview")).OrderBy(c => c.name).ToArray();

        var root = new GameObject("HorsePlayer");
        var body = (GameObject)PrefabUtility.InstantiatePrefab(model);
        PrefabUtility.UnpackPrefabInstance(body, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        body.name = "Model";
        body.transform.SetParent(root.transform, false);
        foreach (Camera c in body.GetComponentsInChildren<Camera>(true)) Object.DestroyImmediate(c.gameObject);
        foreach (Light l in body.GetComponentsInChildren<Light>(true)) Object.DestroyImmediate(l.gameObject);

        // Chiều cao thật từ mesh -> thu về ~1 m
        float height = 1.93f;
        var smr = body.GetComponentInChildren<SkinnedMeshRenderer>();
        if (smr != null) { Bounds b = smr.bounds; height = Mathf.Max(0.5f, b.max.y - Mathf.Min(0f, b.min.y)); }
        body.transform.localScale = Vector3.one * (TargetHeight / height);
        foreach (SkinnedMeshRenderer s in body.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            s.updateWhenOffscreen = true;
            s.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }

        var anim = body.GetComponent<Animator>();
        if (anim == null) anim = body.AddComponent<Animator>();
        anim.runtimeAnimatorController = null;
        anim.applyRootMotion = false;
        anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

        var rig = body.AddComponent<HorseAvatarRig>();
        rig.modelHeight = height;
        var so = new SerializedObject(rig);
        SerializedProperty arr = so.FindProperty("clips");
        arr.arraySize = clips.Length;
        for (int i = 0; i < clips.Length; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = clips[i];
        so.ApplyModifiedPropertiesWithoutUndo();

        System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(PrefabPath));
        PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
        Object.DestroyImmediate(root);
        AssetDatabase.SaveAssets();
        return $"Đã dựng {PrefabPath}\nCao gốc {height:0.00} m -> {TargetHeight} m, {clips.Length} clip: {string.Join(", ", clips.Select(c => c.name))}";
    }

    private static void ConfigureImporter(ModelImporter imp)
    {
        bool dirty = false;
        if (imp.animationType != ModelImporterAnimationType.Generic) { imp.animationType = ModelImporterAnimationType.Generic; dirty = true; }
        if (!imp.isReadable) { imp.isReadable = true; dirty = true; }
        if (dirty) imp.SaveAndReimport();

        ModelImporterClipAnimation[] src = imp.clipAnimations.Length > 0 ? imp.clipAnimations : imp.defaultClipAnimations;
        bool changed = imp.clipAnimations.Length == 0;
        foreach (ModelImporterClipAnimation c in src)
        {
            string shortName = c.name.Contains("|") ? c.name.Substring(c.name.LastIndexOf('|') + 1) : c.name;
            bool loop = Looping.Contains(shortName);
            if (c.name != shortName) { c.name = shortName; changed = true; }
            if (c.loopTime != loop) { c.loopTime = loop; changed = true; }
            if (loop && !c.loopPose) { c.loopPose = true; changed = true; }
        }
        if (changed)
        {
            imp.clipAnimations = src;
            imp.SaveAndReimport();
        }
    }
}
