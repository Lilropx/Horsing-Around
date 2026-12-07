using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Chuẩn bị model + animation quái trong Assets/Monster để dùng trong game:
///  1. Import setting: đổi tên clip (bỏ tiền tố "Rig|"), bật lặp cho clip đi/chạy/idle/nhào bột.
///  2. Tạo Animator Controller cho Baker Cat và Thợ mù (Assets/Monster/Animators).
/// LevelPropsGenerator gọi Prepare() rồi dùng các model này thay cho hình khối tạm.
/// Menu: Tools > Horsing Around > Setup Monster Models (chạy luôn Generate Level Props).
/// </summary>
public static class MonsterModelSetup
{
    public const string CatFbx = "Assets/Monster/ChefCat_Animated.fbx";
    public const string WorkerFbx = "Assets/Monster/UndeadWorker_Animated.fbx";
    public const string ShadeFbx = "Assets/Monster/ShadowCreature.fbx";
    public const string SharkFbx = "Assets/Monster/FloorShark_Animated.fbx";

    private const string ControllerDir = "Assets/Monster/Animators";
    public const string CatController = ControllerDir + "/BakerCat.controller";
    public const string WorkerController = ControllerDir + "/BlindWorker.controller";
    public const string SharkController = ControllerDir + "/FloorShark.controller";

    private static readonly HashSet<string> LoopClips = new HashSet<string>
    {
        "Cat_Idle_Sit", "Cat_Idle_Groom", "Cat_Run", "Cat_Knead_Attack",
        "Worker_Idle_Listen", "Worker_Idle_Sniff", "Worker_Walk", "Worker_Chase",
        "Swim", "SwimFast", "Idle", // Land Shark
    };

    [MenuItem("Tools/Horsing Around/Setup Monster Models")]
    private static void Menu()
    {
        Prepare();
        LevelPropsGenerator.GenerateAll();
        EditorUtility.DisplayDialog("Monster Models", "Đã cấu hình animation, tạo Animator Controller và dựng lại prefab quái.", "OK");
    }

    /// <summary>Cấu hình import + tạo controller (gọi nhiều lần không sao).</summary>
    public const string SmokeMaterialPath = "Assets/Monster/FX/ShadeSmoke.mat";
    private const string SmokeTexturePath = "Assets/Monster/FX/SmokePuff.png";

    public static void Prepare()
    {
        ConfigureClips(CatFbx);
        ConfigureClips(WorkerFbx);
        ConfigureClips(SharkFbx);
        RemapMaterials(SharkFbx, "SharkSkin", "SharkBelly", "SharkMouth", "SharkTeeth", "SharkEye", "Wood", "Metal");
        MakeReadable(ShadeFbx); // particle khói phát ra từ bề mặt mesh -> mesh phải đọc được
        MakeReadable(CatFbx);   // Outline (viền sáng khi nhìn vào mèo để vuốt ve) cần đọc mesh
        EnsureSmokeMaterial();
        EnsureFolder(ControllerDir);
        if (AssetDatabase.LoadAssetAtPath<GameObject>(CatFbx) != null) BuildCatController();
        if (AssetDatabase.LoadAssetAtPath<GameObject>(WorkerFbx) != null) BuildWorkerController();
        if (AssetDatabase.LoadAssetAtPath<GameObject>(SharkFbx) != null) BuildSharkController();
        AssetDatabase.SaveAssets();
    }

    // ================================================================ Import

    private static void ConfigureClips(string fbx)
    {
        if (!(AssetImporter.GetAtPath(fbx) is ModelImporter imp)) return;

        ModelImporterClipAnimation[] clips = imp.clipAnimations.Length > 0 ? imp.clipAnimations : imp.defaultClipAnimations;
        bool changed = false;
        foreach (ModelImporterClipAnimation c in clips)
        {
            string clean = c.name.Contains("|") ? c.name.Substring(c.name.LastIndexOf('|') + 1) : c.name;
            bool loop = LoopClips.Contains(clean);
            AnimationEvent[] events = WantedEvents(fbx, clean);
            if (events != null && !SameEvents(c.events, events))
            {
                c.events = events;
                changed = true;
            }
            if (c.name != clean || c.loopTime != loop || !c.lockRootRotation || !c.keepOriginalPositionY)
            {
                c.name = clean;
                c.loopTime = loop;
                c.loopPose = loop;
                // Animation in-place: không để clip tự xoay / tự nâng hạ gốc (NavMeshAgent lo di chuyển)
                c.lockRootRotation = true;
                c.lockRootHeightY = true;
                c.keepOriginalPositionY = true;
                c.keepOriginalOrientation = true;
                changed = true;
            }
        }

        if (!changed && imp.animationType == ModelImporterAnimationType.Generic) return;
        imp.animationType = ModelImporterAnimationType.Generic;
        imp.clipAnimations = clips;
        imp.SaveAndReimport();
    }

    /// <summary>
    /// Animation Event cần có trong clip (thời điểm normalized 0..1). Land Shark "Bite": frame 10 / 18 = 0.556,
    /// gọi OnBiteHit trên FloorSharkAnimEvents (cùng object với Animator).
    /// </summary>
    private static AnimationEvent[] WantedEvents(string fbx, string clip)
    {
        if (fbx == SharkFbx && clip == "Bite")
            return new[] { new AnimationEvent { functionName = "OnBiteHit", time = 10f / 18f } };
        return null;
    }

    private static bool SameEvents(AnimationEvent[] a, AnimationEvent[] b)
    {
        if (a == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++)
            if (a[i].functionName != b[i].functionName || Mathf.Abs(a[i].time - b[i].time) > 0.001f) return false;
        return true;
    }

    /// <summary>Dùng material LP_&lt;tên&gt; có sẵn trong dự án thay cho material nhúng trong FBX (cùng màu, cùng shader URP).</summary>
    private static void RemapMaterials(string fbx, params string[] names)
    {
        if (!(AssetImporter.GetAtPath(fbx) is ModelImporter imp)) return;
        Dictionary<AssetImporter.SourceAssetIdentifier, Object> current = imp.GetExternalObjectMap();
        bool changed = false;
        foreach (string n in names)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Art/Lowpoly/Materials/LP_{n}.mat");
            if (mat == null) continue;
            var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), n);
            if (current.TryGetValue(id, out Object have) && have == mat) continue;
            imp.AddRemap(id, mat);
            changed = true;
        }
        if (changed) imp.SaveAndReimport();
    }

    private static void MakeReadable(string fbx)
    {
        if (!(AssetImporter.GetAtPath(fbx) is ModelImporter imp) || imp.isReadable) return;
        imp.isReadable = true;
        imp.SaveAndReimport();
    }

    /// <summary>Material hạt khói: URP Particles/Unlit, trong suốt, ảnh đốm tròn mờ.</summary>
    public static Material EnsureSmokeMaterial()
    {
        EnsureFolder("Assets/Monster/FX");

        if (AssetDatabase.LoadAssetAtPath<Texture2D>(SmokeTexturePath) == null)
        {
            const int s = 64;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false);
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(s * 0.5f, s * 0.5f)) / (s * 0.5f);
                    float a = Mathf.Clamp01(1f - d);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            File.WriteAllBytes(SmokeTexturePath, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(SmokeTexturePath);
            if (AssetImporter.GetAtPath(SmokeTexturePath) is TextureImporter ti)
            {
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.SaveAndReimport();
            }
        }

        Material m = AssetDatabase.LoadAssetAtPath<Material>(SmokeMaterialPath);
        if (m != null) return m;

        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (shader == null) return null;
        m = new Material(shader) { name = "ShadeSmoke" };
        m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(SmokeTexturePath));
        m.SetColor("_BaseColor", Color.white);
        // Trong suốt, trộn alpha
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 0f);
        m.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        m.SetFloat("_ZWrite", 0f);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        AssetDatabase.CreateAsset(m, SmokeMaterialPath);
        return m;
    }

    private static AnimationClip Clip(string fbx, string name)
    {
        foreach (Object o in AssetDatabase.LoadAllAssetsAtPath(fbx))
            if (o is AnimationClip c && c.name == name) return c;
        Debug.LogWarning($"[MonsterModelSetup] Không tìm thấy clip '{name}' trong {fbx}");
        return null;
    }

    // ================================================================ Controller

    /// <summary>
    /// Baker Cat. Tham số: Speed (float, m/s), RunMul (float), Groom (trigger), Petted (trigger), Kneading (bool).
    /// Idle_Sit (mặc định) &lt;-&gt; Idle_Groom; Run khi Speed &gt; 0.3; Petted / Knead từ mọi trạng thái.
    /// </summary>
    private static void BuildCatController()
    {
        AnimatorController ac = NewController(CatController);
        ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ac.AddParameter("RunMul", AnimatorControllerParameterType.Float);
        ac.AddParameter("Groom", AnimatorControllerParameterType.Trigger);
        ac.AddParameter("Petted", AnimatorControllerParameterType.Trigger);
        ac.AddParameter("Kneading", AnimatorControllerParameterType.Bool);
        SetDefaultFloat(ac, "RunMul", 1f);

        AnimatorStateMachine sm = ac.layers[0].stateMachine;
        AnimatorState sit = State(sm, "Idle_Sit", Clip(CatFbx, "Cat_Idle_Sit"), new Vector3(300, 0));
        AnimatorState groom = State(sm, "Idle_Groom", Clip(CatFbx, "Cat_Idle_Groom"), new Vector3(300, -100));
        AnimatorState run = State(sm, "Run", Clip(CatFbx, "Cat_Run"), new Vector3(550, 0));
        run.speedParameter = "RunMul";
        run.speedParameterActive = true;
        AnimatorState petted = State(sm, "Petted", Clip(CatFbx, "Cat_Petted"), new Vector3(300, 120));
        AnimatorState knead = State(sm, "Knead", Clip(CatFbx, "Cat_Knead_Attack"), new Vector3(550, 120));
        sm.defaultState = sit;

        Trans(sit, groom, 0.25f).AddCondition(AnimatorConditionMode.If, 0, "Groom");
        Exit(groom, sit, 0.3f);
        foreach (AnimatorState idle in new[] { sit, groom })
            Trans(idle, run, 0.15f).AddCondition(AnimatorConditionMode.Greater, 0.3f, "Speed");
        Trans(run, sit, 0.25f).AddCondition(AnimatorConditionMode.Less, 0.2f, "Speed");

        Any(sm, petted, 0.15f).AddCondition(AnimatorConditionMode.If, 0, "Petted");
        Exit(petted, sit, 0.25f);

        AnimatorStateTransition toKnead = Any(sm, knead, 0.15f);
        toKnead.AddCondition(AnimatorConditionMode.If, 0, "Kneading");
        Trans(knead, sit, 0.3f).AddCondition(AnimatorConditionMode.IfNot, 0, "Kneading");
    }

    /// <summary>
    /// Thợ mù. Tham số: Speed (float), MoveMul (float), Chasing (bool), Smash (trigger), Sniff (trigger).
    /// Idle_Listen (mặc định) &lt;-&gt; Idle_Sniff; Walk khi Speed &gt; 0.2; Chase khi Chasing; Smash từ mọi trạng thái.
    /// </summary>
    private static void BuildWorkerController()
    {
        AnimatorController ac = NewController(WorkerController);
        ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ac.AddParameter("MoveMul", AnimatorControllerParameterType.Float);
        ac.AddParameter("Chasing", AnimatorControllerParameterType.Bool);
        ac.AddParameter("Smash", AnimatorControllerParameterType.Trigger);
        ac.AddParameter("Sniff", AnimatorControllerParameterType.Trigger);
        SetDefaultFloat(ac, "MoveMul", 1f);

        AnimatorStateMachine sm = ac.layers[0].stateMachine;
        AnimatorState listen = State(sm, "Idle_Listen", Clip(WorkerFbx, "Worker_Idle_Listen"), new Vector3(300, 0));
        AnimatorState sniff = State(sm, "Idle_Sniff", Clip(WorkerFbx, "Worker_Idle_Sniff"), new Vector3(300, -100));
        AnimatorState walk = State(sm, "Walk", Clip(WorkerFbx, "Worker_Walk"), new Vector3(550, 0));
        walk.speedParameter = "MoveMul";
        walk.speedParameterActive = true;
        AnimatorState chase = State(sm, "Chase", Clip(WorkerFbx, "Worker_Chase"), new Vector3(550, 120));
        AnimatorState smash = State(sm, "Smash", Clip(WorkerFbx, "Worker_Smash"), new Vector3(300, 120));
        sm.defaultState = listen;

        Trans(listen, sniff, 0.25f).AddCondition(AnimatorConditionMode.If, 0, "Sniff");
        Exit(sniff, listen, 0.3f);

        foreach (AnimatorState idle in new[] { listen, sniff })
        {
            AnimatorStateTransition t = Trans(idle, walk, 0.2f);
            t.AddCondition(AnimatorConditionMode.Greater, 0.2f, "Speed");
            t.AddCondition(AnimatorConditionMode.IfNot, 0, "Chasing");
        }
        Trans(walk, listen, 0.25f).AddCondition(AnimatorConditionMode.Less, 0.15f, "Speed");

        Any(sm, chase, 0.15f).AddCondition(AnimatorConditionMode.If, 0, "Chasing");
        Trans(chase, listen, 0.25f).AddCondition(AnimatorConditionMode.IfNot, 0, "Chasing");

        Any(sm, smash, 0.1f).AddCondition(AnimatorConditionMode.If, 0, "Smash");
        Exit(smash, listen, 0.2f);
    }

    /// <summary>
    /// Land Shark. Tham số: Speed (float), Surfaced (bool), Breach (trigger), Bite (trigger).
    /// Swim (mặc định, dưới sàn) &lt;-&gt; Idle khi đứng yên; SwimFast khi trồi lên (Surfaced);
    /// Breach / Bite từ mọi trạng thái; lặn xuống (Surfaced = false) thì chơi Dive rồi về Swim.
    /// </summary>
    private static void BuildSharkController()
    {
        AnimatorController ac = NewController(SharkController);
        ac.AddParameter("Speed", AnimatorControllerParameterType.Float);
        ac.AddParameter("Surfaced", AnimatorControllerParameterType.Bool);
        ac.AddParameter("Breach", AnimatorControllerParameterType.Trigger);
        ac.AddParameter("Bite", AnimatorControllerParameterType.Trigger);

        AnimatorStateMachine sm = ac.layers[0].stateMachine;
        AnimatorState swim = State(sm, "Swim", Clip(SharkFbx, "Swim"), new Vector3(300, 0));
        AnimatorState idle = State(sm, "Idle", Clip(SharkFbx, "Idle"), new Vector3(300, -110));
        AnimatorState fast = State(sm, "SwimFast", Clip(SharkFbx, "SwimFast"), new Vector3(580, 0));
        AnimatorState breach = State(sm, "Breach", Clip(SharkFbx, "Breach"), new Vector3(580, -130));
        AnimatorState bite = State(sm, "Bite", Clip(SharkFbx, "Bite"), new Vector3(580, 130));
        AnimatorState dive = State(sm, "Dive", Clip(SharkFbx, "Dive"), new Vector3(300, 130));
        sm.defaultState = swim;

        AnimatorStateTransition t = Trans(swim, idle, 0.3f);
        t.AddCondition(AnimatorConditionMode.Less, 0.15f, "Speed");
        t.AddCondition(AnimatorConditionMode.IfNot, 0, "Surfaced");
        Trans(idle, swim, 0.25f).AddCondition(AnimatorConditionMode.Greater, 0.3f, "Speed");

        foreach (AnimatorState under in new[] { swim, idle })
            Trans(under, fast, 0.2f).AddCondition(AnimatorConditionMode.If, 0, "Surfaced");
        Trans(fast, dive, 0.15f).AddCondition(AnimatorConditionMode.IfNot, 0, "Surfaced");
        Exit(dive, swim, 0.25f);

        Any(sm, breach, 0.1f).AddCondition(AnimatorConditionMode.If, 0, "Breach");
        Exit(breach, fast, 0.15f);

        Any(sm, bite, 0.08f).AddCondition(AnimatorConditionMode.If, 0, "Bite");
        Exit(bite, fast, 0.15f);
    }

    // ================================================================ Helpers

    /// <summary>
    /// Dùng lại file controller có sẵn (giữ nguyên GUID + object) và xoá sạch bên trong để dựng lại.
    /// KHÔNG xoá file rồi tạo mới: prefab đang tham chiếu object cũ sẽ bị mất controller (NULL).
    /// </summary>
    private static AnimatorController NewController(string path)
    {
        AnimatorController ac = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        if (ac == null) return AnimatorController.CreateAnimatorControllerAtPath(path);

        ac.parameters = new AnimatorControllerParameter[0];
        AnimatorStateMachine sm = ac.layers[0].stateMachine;
        foreach (AnimatorStateTransition t in sm.anyStateTransitions) sm.RemoveAnyStateTransition(t);
        foreach (ChildAnimatorState s in sm.states) sm.RemoveState(s.state);
        foreach (ChildAnimatorStateMachine sub in sm.stateMachines) sm.RemoveStateMachine(sub.stateMachine);
        EditorUtility.SetDirty(ac);
        return ac;
    }

    private static void SetDefaultFloat(AnimatorController ac, string name, float value)
    {
        AnimatorControllerParameter[] ps = ac.parameters;
        foreach (AnimatorControllerParameter p in ps) if (p.name == name) p.defaultFloat = value;
        ac.parameters = ps;
    }

    private static AnimatorState State(AnimatorStateMachine sm, string name, Motion motion, Vector3 pos)
    {
        AnimatorState s = sm.AddState(name, pos);
        s.motion = motion;
        s.writeDefaultValues = true;
        return s;
    }

    private static AnimatorStateTransition Trans(AnimatorState from, AnimatorState to, float blend)
    {
        AnimatorStateTransition t = from.AddTransition(to);
        t.hasExitTime = false;
        t.duration = blend;
        return t;
    }

    /// <summary>Chạy hết clip rồi tự quay về 'to'.</summary>
    private static void Exit(AnimatorState from, AnimatorState to, float blend)
    {
        AnimatorStateTransition t = from.AddTransition(to);
        t.hasExitTime = true;
        t.exitTime = 0.95f;
        t.duration = blend;
    }

    private static AnimatorStateTransition Any(AnimatorStateMachine sm, AnimatorState to, float blend)
    {
        AnimatorStateTransition t = sm.AddAnyStateTransition(to);
        t.hasExitTime = false;
        t.duration = blend;
        t.canTransitionToSelf = false;
        return t;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }
}
