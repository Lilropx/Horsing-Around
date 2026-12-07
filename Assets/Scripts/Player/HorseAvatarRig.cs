using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

/// <summary>Cách cầm một món đồ (người khác nhìn thấy).</summary>
public enum HoldStyle { None, Hand, Tool, Mop, Big, Hang }

/// <summary>
/// Model "thợ đầu ngựa" của người chơi (người khác nhìn thấy). Chạy animation bằng Playables (không cần Animator Controller):
///  - Lớp chân / toàn thân: đứng, đi (tới / lùi / ngang), chạy, ngồi, đi khom, rơi - trộn theo vận tốc thật.
///  - Lớp thân trên: tư thế cầm đồ theo loại đồ (đồ nhỏ 1 tay, ván / tấm panel 2 tay, cây lau).
///  - Hành động 1 lần: đóng búa, tương tác, ném, ăn (thân trên); nhặt, bị đánh, hí, tiếp đất, chết (toàn thân).
///  - Sau animation: ngẩng / cúi đầu theo hướng nhìn, há miệng khi nói, đuôi ve vẩy, tai giật.
///  - Ổ cầm đồ (socket) bám theo xương tay: búa vung theo tay, ván bê giữa hai tay.
/// Màu: áo hoodie (màu người chơi), lông ngựa (bộ màu), quần yếm.
/// </summary>
[DisallowMultipleComponent]
public partial class HorseAvatarRig : MonoBehaviour
{
    [SerializeField] private AnimationClip[] clips;
    [Tooltip("Chiều cao model gốc (m) - để thu nhỏ đúng cỡ người chơi")]
    public float modelHeight = 1.93f;

    // ---------------------------------------------------------------- Đầu vào (NetPlayerAvatar / menu xem trước cập nhật mỗi frame)
    [System.NonSerialized] public Vector3 Velocity;
    [System.NonSerialized] public bool Crouch, Airborne, Scrubbing, Dead, Talking;
    [System.NonSerialized] public float Pitch;
    [System.NonSerialized] public HoldStyle Style;

    public bool DeathDone => Dead && deathTime >= deathLen - 0.02f;

    private Animator animator;
    private PlayableGraph graph;
    private AnimationMixerPlayable loco, hold, upperAct, fullAct;
    private AnimationLayerMixerPlayable layers;
    private readonly List<AnimationClipPlayable> locoClips = new List<AnimationClipPlayable>(), holdClips = new List<AnimationClipPlayable>();
    private readonly List<AnimationClipPlayable> upperClips = new List<AnimationClipPlayable>(), fullClips = new List<AnimationClipPlayable>();
    private readonly float[] locoW = new float[9];
    private readonly float[] holdW = new float[3];
    private float holdLayerW;

    private static readonly string[] LocoNames = { "Idle", "Walk", "Walk_Back", "Strafe_L", "Strafe_R", "Run", "Crouch_Idle", "Crouch_Walk", "Fall" };
    private static readonly string[] HoldNames = { "Hold_Small", "Carry_Big", "Scrub" };
    private static readonly string[] UpperNames = { "Hammer", "Interact", "Throw", "Eat" };
    private static readonly string[] FullNames = { "Pickup", "Hit_React", "Emote_Neigh", "Land", "Death" };

    private int upperIdx = -1, fullIdx = -1;
    private float upperT, upperLen, fullT, fullLen;
    private bool deathPlaying;
    private float deathTime, deathLen = 1.5f;

    private Transform hips, spine2, neck, head, jaw, earL, earR, handL, handR;
    private readonly Transform[] tail = new Transform[4];
    private Quaternion calibSmall = Quaternion.identity, calibMop = Quaternion.identity;
    private Transform heldRoot, handSocket, mopSocket, bigSocket, hangSocket;
    private SkinnedMeshRenderer[] skins;
    private bool visible = true;
    private float shownPitch, earTimer = 2f, earFlick, earSide, tailPhase;
    private bool built;

    // ================================================================ Dựng

    private void Awake() => Build();

    private void Build()
    {
        if (built) return;
        built = true;
        skins = GetComponentsInChildren<SkinnedMeshRenderer>(true);
        foreach (SkinnedMeshRenderer s in skins) s.updateWhenOffscreen = true;
        hips = Find("Hips"); spine2 = Find("Spine2"); neck = Find("Neck"); head = Find("Head");
        jaw = Find("Jaw"); earL = Find("Ear_L"); earR = Find("Ear_R"); handL = Find("LeftHand"); handR = Find("RightHand");
        for (int i = 0; i < 4; i++) tail[i] = Find("Tail_0" + (i + 1));

        Calibrate();
        BuildFace();

        animator = GetComponent<Animator>();
        if (animator == null) animator = gameObject.AddComponent<Animator>();
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; // cần dáng chết để nướng xác, socket tay cần xương đúng
        animator.runtimeAnimatorController = null;

        graph = PlayableGraph.Create(name + "_Horse");
        graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        loco = MakeMixer(LocoNames, locoClips);
        hold = MakeMixer(HoldNames, holdClips);
        upperAct = MakeMixer(UpperNames, upperClips);
        fullAct = MakeMixer(FullNames, fullClips);
        layers = AnimationLayerMixerPlayable.Create(graph, 4);
        graph.Connect(loco, 0, layers, 0);
        graph.Connect(hold, 0, layers, 1);
        graph.Connect(upperAct, 0, layers, 2);
        graph.Connect(fullAct, 0, layers, 3);
        layers.SetInputWeight(0, 1f);
        AvatarMask upper = UpperMask();
        layers.SetLayerMaskFromAvatarMask(1, upper);
        layers.SetLayerMaskFromAvatarMask(2, upper);
        AnimationClip death = Clip("Death");
        if (death != null) deathLen = death.length;
        var output = AnimationPlayableOutput.Create(graph, "Horse", animator);
        output.SetSourcePlayable(layers);
        graph.Play();

        BuildSockets();
    }

    private AnimationMixerPlayable MakeMixer(string[] names, List<AnimationClipPlayable> list)
    {
        var mixer = AnimationMixerPlayable.Create(graph, names.Length);
        for (int i = 0; i < names.Length; i++)
        {
            AnimationClip c = Clip(names[i]);
            AnimationClipPlayable p = c != null ? AnimationClipPlayable.Create(graph, c) : AnimationClipPlayable.Create(graph, new AnimationClip());
            p.SetApplyFootIK(false);
            graph.Connect(p, 0, mixer, i);
            mixer.SetInputWeight(i, 0f);
            list.Add(p);
        }
        return mixer;
    }

    private AnimationClip Clip(string clipName)
    {
        if (clips == null) return null;
        foreach (AnimationClip c in clips)
            if (c != null && (c.name == clipName || c.name.EndsWith("|" + clipName))) return c;
        return null;
    }

    private Transform Find(string boneName)
    {
        foreach (Transform t in GetComponentsInChildren<Transform>(true)) if (t.name == boneName) return t;
        return null;
    }

    /// <summary>Mặt nạ thân trên: Spine trở lên (tay, cổ, đầu). Chân + hông + đuôi giữ theo lớp đi / chạy.</summary>
    private AvatarMask UpperMask()
    {
        var mask = new AvatarMask();
        Transform spine = Find("Spine");
        var all = GetComponentsInChildren<Transform>(true);
        mask.transformCount = all.Length;
        for (int i = 0; i < all.Length; i++)
        {
            mask.SetTransformPath(i, PathOf(all[i]));
            mask.SetTransformActive(i, spine != null && all[i].IsChildOf(spine));
        }
        return mask;
    }

    private string PathOf(Transform t)
    {
        if (t == transform) return "";
        string p = t.name;
        for (Transform x = t.parent; x != null && x != transform; x = x.parent) p = x.name + "/" + p;
        return p;
    }

    /// <summary>
    /// Lấy tư thế cầm đồ mẫu (khung đầu của Hold_Small / Scrub) để biết xoay của bàn tay -> socket đặt đồ theo hướng mong muốn
    /// (đầu búa chĩa lên-trước, đầu cây lau chĩa xuống sàn) mà vẫn đi theo cổ tay khi vung.
    /// </summary>
    private void Calibrate()
    {
        if (handR == null) return;
        Quaternion inv = Quaternion.Inverse(transform.rotation);
        AnimationClip small = Clip("Hold_Small"), scrub = Clip("Scrub"), idle = Clip("Idle");
        if (small != null)
        {
            small.SampleAnimation(gameObject, 0f);
            calibSmall = Quaternion.Inverse(inv * handR.rotation) * Aim(new Vector3(0f, 1f, 0.55f));
        }
        if (scrub != null)
        {
            scrub.SampleAnimation(gameObject, 0f);
            calibMop = Quaternion.Inverse(inv * handR.rotation) * Aim(new Vector3(0.1f, -0.6f, 0.8f));
        }
        if (idle != null) idle.SampleAnimation(gameObject, 0f);
        FindHammerImpact();
        if (idle != null) idle.SampleAnimation(gameObject, 0f);
    }

    /// <summary>Khung "búa chạm": tay phải xuống thấp nhất sau khi đã giơ cao nhất trong clip Hammer.</summary>
    private void FindHammerImpact()
    {
        AnimationClip c = Clip("Hammer");
        if (c == null) return;
        const int N = 48;
        var ys = new float[N + 1];
        int iMax = 0;
        for (int i = 0; i <= N; i++)
        {
            c.SampleAnimation(gameObject, c.length * i / N);
            ys[i] = transform.InverseTransformPoint(handR.position).y;
            if (ys[i] > ys[iMax]) iMax = i;
        }
        int iMin = -1;
        for (int i = iMax + 1; i <= N; i++) if (iMin < 0 || ys[i] < ys[iMin]) iMin = i;
        hammerImpact = iMin > 0 ? c.length * iMin / N : c.length * 0.5f;
    }

    /// <summary>Xoay (theo hệ model) có trục +Y = hướng đầu dụng cụ, +Z ~ phía trước.</summary>
    private static Quaternion Aim(Vector3 headDir)
    {
        headDir.Normalize();
        return Quaternion.LookRotation(Vector3.Cross(Vector3.right, headDir), headDir);
    }

    private void BuildSockets()
    {
        // Ổ cầm đồ không nằm dưới model (model bị thu nhỏ) -> đồ giữ đúng kích thước thật
        Transform parent = transform.parent != null ? transform.parent : transform;
        heldRoot = new GameObject("HeldItems").transform;
        heldRoot.SetParent(parent, false);
        handSocket = Socket("HandSocket");
        mopSocket = Socket("MopSocket");
        bigSocket = Socket("BigSocket");
        hangSocket = Socket("HangSocket");
    }

    private Transform Socket(string n)
    {
        var t = new GameObject(n).transform;
        t.SetParent(heldRoot, false);
        return t;
    }

    private void OnDestroy()
    {
        if (graph.IsValid()) graph.Destroy();
        if (heldRoot != null && heldRoot.parent != transform) Destroy(heldRoot.gameObject);
    }

    // ================================================================ Điều khiển

    public void PlayAction(AvatarAction a) => PlayAction(a, 0f, 0f);

    /// <summary>
    /// impactDelay / duration (giây): dụng cụ vung - bao lâu sau khi bắt đầu vung thì chạm đích, cả cú vung dài bao lâu (ở máy người vung).
    /// Lệnh tới lúc người kia BẮT ĐẦU vung, tiếng "cốp" tới sau đúng impactDelay -> tua clip cho búa chạm đúng lúc đó.
    /// </summary>
    public void PlayAction(AvatarAction a, float impactDelay, float duration)
    {
        if (!built) Build();
        if (Dead) return;
        switch (a)
        {
            case AvatarAction.Hammer: StartHammer(impactDelay, duration); break;
            case AvatarAction.Interact: StartUpper(1); break;
            case AvatarAction.Throw: StartUpper(2); break;
            case AvatarAction.Eat: StartUpper(3); break;
            case AvatarAction.Pickup: StartFull(0); break;
            case AvatarAction.Hit: StartFull(1); break;
            case AvatarAction.Emote: StartFull(2); break;
            case AvatarAction.Land: if (fullIdx < 0) StartFull(3); break;
        }
    }

    private float hammerImpact = -1f, upperPost = 1f, upperImpactAt = -1f;
    private bool impactDone;

    private void StartHammer(float delay, float duration)
    {
        AnimationClip c = upperClips[0].GetAnimationClip();
        float len = c != null ? c.length : 0.6f;
        float ti = hammerImpact > 0f ? hammerImpact : len * 0.5f;
        float window = Mathf.Min(ti, 0.3f);                 // phần giơ búa được thấy trước cú đập
        float d = Mathf.Max(delay, 0.08f);
        float recover = Mathf.Max(0.15f, (duration > delay ? duration - delay : 0.25f) + 0.05f);
        StartUpper(0);
        upperClips[0].SetTime(ti - window);
        upperClips[0].SetSpeed(window / d);                 // nhanh dần cho khớp nhịp vung thật
        upperPost = (len - ti) / recover;                   // thu búa về kịp trước cú tiếp theo
        upperImpactAt = ti;
        impactDone = false;
        HeldTool()?.Swing(d + 0.1f);
    }

    /// <summary>Dụng cụ đang hiện trên tay phải (có hiệu ứng vung).</summary>
    private ToolSwingFx HeldTool()
    {
        if (handSocket == null) return null;
        foreach (Transform t in handSocket)
            if (t.gameObject.activeInHierarchy && t.TryGetComponent(out ToolSwingFx fx)) return fx;
        return null;
    }

    private static int impactMask = -2;

    /// <summary>Búa chạm: có vật thật ở đầu búa (tường, ván, đinh) thì toé tia lửa + bụi.</summary>
    private void HammerImpact()
    {
        ToolSwingFx fx = HeldTool();
        if (fx == null || fx.Tip == null || !visible) return;
        if (impactMask == -2) impactMask = ~LayerMask.GetMask("Player", "HeldItem", "Ignore Raycast", "Debris");
        Vector3 p = fx.Tip.position;
        Collider[] hits = Physics.OverlapSphere(p, 0.16f, impactMask, QueryTriggerInteraction.Ignore);
        foreach (Collider h in hits)
        {
            if (h.transform.IsChildOf(transform.parent != null ? transform.parent : transform)) continue;
            Vector3 cp = h.ClosestPoint(p);
            Vector3 n = p - cp;
            ToolSwingFx.Burst(cp, n.sqrMagnitude > 1e-6f ? n : -transform.forward, fx.name.ToLowerInvariant().Contains("sledge"));
            return;
        }
    }

    private void StartUpper(int i)
    {
        upperIdx = i;
        upperT = 0f;
        upperLen = Mathf.Max(0.1f, upperClips[i].GetAnimationClip().length);
        upperClips[i].SetTime(0);
        upperClips[i].SetSpeed(1);
        upperImpactAt = -1f;
        for (int k = 0; k < upperClips.Count; k++) upperAct.SetInputWeight(k, k == i ? 1f : 0f);
    }

    private void StartFull(int i)
    {
        fullIdx = i;
        fullT = 0f;
        fullLen = Mathf.Max(0.1f, fullClips[i].GetAnimationClip().length);
        fullClips[i].SetTime(0);
        fullClips[i].SetSpeed(1);
        for (int k = 0; k < fullClips.Count; k++) fullAct.SetInputWeight(k, k == i ? 1f : 0f);
    }

    public void SetVisible(bool on)
    {
        if (visible == on) return;
        visible = on;
        if (skins == null) skins = GetComponentsInChildren<SkinnedMeshRenderer>(true);
        foreach (SkinnedMeshRenderer s in skins) if (s != null) s.enabled = on;
        SetFaceVisible(on);
    }

    public bool Visible => visible;

    private void Update()
    {
        if (!graph.IsValid()) return;
        float dt = Time.deltaTime;
        UpdateLoco(dt);
        UpdateHold(dt);
        UpdateActions(dt);
    }

    private void UpdateLoco(float dt)
    {
        Vector3 v = Velocity;
        v.y = 0f;
        float speed = v.magnitude;
        Vector3 fwd = transform.forward, right = transform.right;
        float f = Vector3.Dot(v, fwd), r = Vector3.Dot(v, right);
        var want = new float[9];
        if (Airborne) want[8] = 1f;
        else if (Crouch)
        {
            float m = Mathf.Clamp01((speed - 0.2f) / 0.6f);
            want[6] = 1f - m;
            want[7] = m;
        }
        else
        {
            float m = Mathf.Clamp01((speed - 0.25f) / 0.8f);
            want[0] = 1f - m;
            float wF = Mathf.Max(f, 0f), wB = Mathf.Max(-f, 0f), wL = Mathf.Max(-r, 0f), wR = Mathf.Max(r, 0f);
            float sum = wF + wB + wL + wR;
            if (sum > 0.001f)
            {
                float run = Mathf.Clamp01((speed - 5.8f) / 1.5f);
                want[1] = m * wF / sum * (1f - run);
                want[5] = m * wF / sum * run;
                want[2] = m * wB / sum;
                want[3] = m * wL / sum;
                want[4] = m * wR / sum;
            }
            else want[0] = 1f;
        }
        float k = 1f - Mathf.Exp(-12f * dt);
        float total = 0f;
        for (int i = 0; i < 9; i++) { locoW[i] = Mathf.Lerp(locoW[i], want[i], k); total += locoW[i]; }
        for (int i = 0; i < 9; i++) loco.SetInputWeight(i, total > 0.0001f ? locoW[i] / total : (i == 0 ? 1f : 0f));

        // Nhịp chân theo tốc độ thật (đi 5 m/s, chạy 8, khom 2.5 - người chơi cao ~1 m nên bước rất nhanh)
        float walkRate = Mathf.Clamp(speed / 3.6f, 0.75f, 1.9f);
        for (int i = 1; i <= 4; i++) locoClips[i].SetSpeed(walkRate);
        locoClips[5].SetSpeed(Mathf.Clamp(speed / 7f, 0.85f, 1.6f));
        locoClips[7].SetSpeed(Mathf.Clamp(speed / 2.2f, 0.7f, 1.6f));
    }

    private void UpdateHold(float dt)
    {
        int idx = -1;
        switch (Style)
        {
            case HoldStyle.Hand: case HoldStyle.Tool: case HoldStyle.Hang: idx = 0; break;
            case HoldStyle.Big: idx = 1; break;
            case HoldStyle.Mop: idx = 2; break;
        }
        float k = 1f - Mathf.Exp(-10f * dt);
        for (int i = 0; i < 3; i++)
        {
            holdW[i] = Mathf.Lerp(holdW[i], i == idx ? 1f : 0f, k);
            hold.SetInputWeight(i, holdW[i]);
        }
        holdLayerW = Mathf.Lerp(holdLayerW, idx >= 0 && !Dead ? 1f : 0f, k);
        layers.SetInputWeight(1, holdLayerW);
        // Cây lau: đứng yên thì giữ khung đầu, đang lau thì cọ liên tục
        holdClips[2].SetSpeed(Scrubbing ? 1.3 : 0);
    }

    private void UpdateActions(float dt)
    {
        // Thân trên
        float uw = 0f;
        if (upperIdx >= 0)
        {
            upperT += dt;
            AnimationClipPlayable cp = upperClips[upperIdx];
            float clipT = (float)cp.GetTime();
            float speed = (float)cp.GetSpeed();
            if (upperIdx == 0 && !impactDone && upperImpactAt > 0f && clipT >= upperImpactAt)
            {
                impactDone = true;
                cp.SetSpeed(upperPost);
                speed = upperPost;
                HammerImpact();
            }
            if (clipT >= upperLen - 0.001f) upperIdx = -1;
            else uw = Mathf.Min(Mathf.Clamp01(upperT / 0.05f), Mathf.Clamp01((upperLen - clipT) / (0.12f * Mathf.Max(0.1f, speed))));
        }
        layers.SetInputWeight(2, Dead ? 0f : uw);

        // Toàn thân (chết giữ khung cuối)
        if (Dead && !deathPlaying)
        {
            deathPlaying = true;
            StartFull(4);
            deathTime = 0f;
        }
        else if (!Dead && deathPlaying)
        {
            deathPlaying = false;
            fullIdx = -1;
        }
        float fw = 0f;
        if (deathPlaying)
        {
            deathTime = Mathf.Min(deathTime + dt, deathLen);
            if (deathTime >= deathLen - 0.02f) { fullClips[4].SetTime(deathLen - 0.01f); fullClips[4].SetSpeed(0); }
            fw = Mathf.Clamp01(deathTime / 0.1f);
        }
        else if (fullIdx >= 0)
        {
            fullT += dt;
            if (fullT >= fullLen) fullIdx = -1;
            else fw = Mathf.Min(Mathf.Clamp01(fullT / 0.08f), Mathf.Clamp01((fullLen - fullT) / 0.15f));
        }
        layers.SetInputWeight(3, fw);
    }

    // ================================================================ Sau animation: đầu, miệng, tai, đuôi + ổ cầm đồ

    private void LateUpdate()
    {
        if (!graph.IsValid()) return;
        float dt = Time.deltaTime;
        float aliveW = Dead ? 0f : 1f - layers.GetInputWeight(3) * 0.8f;

        // Ngẩng / cúi theo hướng nhìn (chia cho ngực, cổ, đầu)
        shownPitch = Mathf.Lerp(shownPitch, Mathf.Clamp(Pitch, -70f, 70f), 1f - Mathf.Exp(-12f * dt));
        Vector3 right = transform.right;
        float p = shownPitch * aliveW;
        if (spine2 != null) spine2.rotation = Quaternion.AngleAxis(p * 0.25f, right) * spine2.rotation;
        if (neck != null) neck.rotation = Quaternion.AngleAxis(p * 0.3f, right) * neck.rotation;
        if (head != null) head.rotation = Quaternion.AngleAxis(p * 0.45f, right) * head.rotation;

        UpdateFace(dt, right); // miệng theo giọng nói, mắt liếc, chớp mắt (HorseAvatarRig.Face.cs)

        // Tai giật ngẫu nhiên
        earTimer -= dt;
        if (earTimer <= 0f) { earTimer = Random.Range(1.8f, 5f); earFlick = 1f; earSide = Random.value < 0.5f ? -1f : 1f; }
        earFlick = Mathf.MoveTowards(earFlick, 0f, dt * 4f);
        float flick = Mathf.Sin(earFlick * Mathf.PI) * 25f;
        if (!Dead)
        {
            Vector3 fwd = transform.forward;
            if (earL != null && earSide < 0f) earL.rotation = Quaternion.AngleAxis(flick, fwd) * earL.rotation;
            if (earR != null && earSide > 0f) earR.rotation = Quaternion.AngleAxis(-flick, fwd) * earR.rotation;
        }

        // Đuôi ve vẩy, chạy nhanh thì vẩy mạnh + nhấc lên
        float speed = new Vector2(Velocity.x, Velocity.z).magnitude;
        tailPhase += dt * (2.2f + speed * 0.9f);
        float swing = (10f + Mathf.Min(speed, 8f) * 3f) * (Dead ? 0f : 1f);
        float lift = Mathf.Min(speed, 8f) * 3.5f;
        for (int i = 0; i < 4; i++)
        {
            if (tail[i] == null) continue;
            float s = Mathf.Sin(tailPhase - i * 0.7f) * swing * (0.5f + i * 0.25f) / 2f;
            tail[i].rotation = Quaternion.AngleAxis(s, transform.up) * Quaternion.AngleAxis(-lift * (i == 0 ? 1f : 0.3f), right) * tail[i].rotation;
        }

        UpdateSockets();
    }

    private void UpdateSockets()
    {
        if (heldRoot == null || handR == null) return;
        float s = transform.lossyScale.y;
        Vector3 palmR = handR.position + handR.up * 0.075f * s;
        handSocket.SetPositionAndRotation(palmR, handR.rotation * calibSmall);
        mopSocket.SetPositionAndRotation(palmR, handR.rotation * calibMop);
        Quaternion yaw = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
        hangSocket.SetPositionAndRotation(palmR, yaw);
        Vector3 palmL = handL != null ? handL.position + handL.up * 0.075f * s : palmR;
        Vector3 mid = (palmL + palmR) * 0.5f + transform.forward * 0.05f * s;
        mid.y = Mathf.Max(mid.y, transform.position.y + 0.52f * s * modelHeight); // ôm ngang ngực, không lê sát đất
        bigSocket.SetPositionAndRotation(mid, yaw * Quaternion.Euler(-8f, 0f, 0f));
    }

    // ================================================================ Cầm đồ

    private static readonly Dictionary<int, HoldStyle> styleCache = new Dictionary<int, HoldStyle>();

    public static HoldStyle StyleFor(PickableItem item)
    {
        if (item == null) return HoldStyle.None;
        int key = item.GetInstanceID();
        if (styleCache.TryGetValue(key, out HoldStyle cached)) return cached;
        HoldStyle s = ComputeStyle(item);
        styleCache[key] = s;
        return s;
    }

    private static HoldStyle ComputeStyle(PickableItem item)
    {
        if (item.GetComponent<MopTool>() != null) return HoldStyle.Mop;
        if (item.GetComponent<HammerTool>() != null) return HoldStyle.Tool;
        string id = item.itemId ?? "";
        if (id == "paint_roller") return HoldStyle.Tool;
        if (id == "trash_bag") return HoldStyle.Hang;
        if (id.StartsWith("panel") || id == "wall_panel" || id == "glass_pane" || id == "plank" || id.StartsWith("plywood")) return HoldStyle.Big;
        Bounds b = LocalBounds(item.transform, out _);
        return Mathf.Max(b.size.x, b.size.y, b.size.z) > 0.6f ? HoldStyle.Big : HoldStyle.Hand;
    }

    public bool Holds(Transform item) => item != null && heldRoot != null && item.parent != null && item.parent.parent == heldRoot;

    /// <summary>Gắn món đồ vào đúng ổ (theo loại) và xoay cho cầm "đúng kiểu": cán búa trong lòng bàn tay, tấm ván ngang trước ngực...</summary>
    public void Attach(PickableItem item)
    {
        if (!built) Build();
        HoldStyle style = StyleFor(item);
        Transform socket = style == HoldStyle.Mop ? mopSocket : style == HoldStyle.Big ? bigSocket : style == HoldStyle.Hang ? hangSocket : handSocket;
        Transform t = item.transform;
        RestoreScale(t);
        t.SetParent(socket, false);
        Bounds b = LocalBounds(t, out List<(Bounds b, float area)> parts);
        Vector3 size = b.size;
        Quaternion rot = Quaternion.identity;
        Vector3 pivot = b.center;
        int[] order = { 0, 1, 2 };
        System.Array.Sort(order, (x, y) => size[y].CompareTo(size[x])); // dài -> ngắn
        Vector3 Axis(int i) => i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;

        switch (style)
        {
            case HoldStyle.Tool:
            case HoldStyle.Mop:
            {
                // Trục dài -> +Y của ổ (hướng đầu dụng cụ); đầu nặng (to) là đầu búa / đầu lau
                int a = order[0];
                float sign = HeadSign(parts, a, b.center[a]);
                Vector3 yAxis = Axis(a) * sign;
                Vector3 zAxis = Axis(order[1]);
                rot = Quaternion.Inverse(Quaternion.LookRotation(zAxis, yAxis));
                pivot = b.center - yAxis * (size[a] * 0.5f - Mathf.Min(0.06f, size[a] * 0.12f)); // nắm gần cuối cán
                break;
            }
            case HoldStyle.Big:
            {
                // Mặt phẳng hướng ra trước, cạnh dài nằm ngang
                Vector3 zAxis = Axis(order[2]);
                Vector3 yAxis = Axis(order[1]);
                rot = Quaternion.Inverse(Quaternion.LookRotation(zAxis, yAxis));
                break;
            }
            case HoldStyle.Hang:
                pivot = b.center + Vector3.up * (size.y * 0.45f); // xách ở miệng túi
                break;
        }
        if (style == HoldStyle.Tool) ToolSwingFx.Ensure(item.gameObject);
        t.localRotation = rot;
        // Người cao 1 m: đồ quá khổ (tấm ván ép 2.3 m, cây lau 1.8 m) thu lại cho vừa tay (thả ra trả cỡ cũ)
        Vector3 world = Vector3.Scale(size, t.localScale);
        float maxDim = Mathf.Max(world.x, world.y, world.z);
        float cap = MaxSize(style);
        if (maxDim > cap)
        {
            var memo = item.gameObject.AddComponent<HeldScaleMemo>();
            memo.original = t.localScale;
            t.localScale *= cap / maxDim;
        }
        t.localPosition = -(rot * Vector3.Scale(pivot, t.localScale));
        if (style == HoldStyle.Big) t.localPosition += Vector3.forward * (size[order[2]] * t.localScale[order[2]] * 0.5f + 0.06f); // trước ngực
    }

    private static float MaxSize(HoldStyle s)
    {
        switch (s)
        {
            case HoldStyle.Big: return 0.8f;
            case HoldStyle.Mop: return 0.95f;
            case HoldStyle.Tool: return 0.55f;
            case HoldStyle.Hang: return 0.45f;
            default: return 0.4f;
        }
    }

    /// <summary>Trả lại cỡ thật cho món đồ vừa rời tay model.</summary>
    public static void RestoreScale(Transform item)
    {
        if (item != null && item.TryGetComponent(out HeldScaleMemo m)) { item.localScale = m.original; Destroy(m); }
    }

    /// <summary>Điểm đầu "nặng" của món đồ dài (đầu búa) trong hệ toạ độ của nó + chiều dài trục.</summary>
    public static Vector3 HeadPoint(Transform item, out float length)
    {
        Bounds b = LocalBounds(item, out List<(Bounds b, float area)> parts);
        Vector3 size = b.size;
        int a = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
        float sign = HeadSign(parts, a, b.center[a]);
        Vector3 axis = a == 0 ? Vector3.right : a == 1 ? Vector3.up : Vector3.forward;
        length = size[a];
        return b.center + axis * sign * size[a] * 0.42f;
    }

    /// <summary>Hộp bao của món đồ trong hệ toạ độ của chính nó (+ từng phần nhỏ để đoán đầu nặng).</summary>
    private static Bounds LocalBounds(Transform root, out List<(Bounds b, float area)> parts)
    {
        parts = new List<(Bounds, float)>();
        bool any = false;
        var total = new Bounds();
        Matrix4x4 toRoot = root.worldToLocalMatrix;
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            if (!(r is MeshRenderer) && !(r is SkinnedMeshRenderer)) continue;
            Bounds lb = r.localBounds;
            Matrix4x4 m = toRoot * r.transform.localToWorldMatrix;
            var pb = new Bounds(m.MultiplyPoint3x4(lb.center), Vector3.zero);
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = lb.center + Vector3.Scale(lb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                pb.Encapsulate(m.MultiplyPoint3x4(c));
            }
            parts.Add((pb, 0f));
            if (!any) { total = pb; any = true; } else total.Encapsulate(pb);
        }
        if (!any) total = new Bounds(Vector3.zero, Vector3.one * 0.1f);
        return total;
    }

    /// <summary>Đầu nào của trục dài "nặng" hơn (phần to ngang nằm ở đó) -> +1 / -1.</summary>
    private static float HeadSign(List<(Bounds b, float area)> parts, int axis, float center)
    {
        float wSum = 0f, w = 0f;
        foreach (var part in parts)
        {
            Vector3 sz = part.b.size;
            float area = 1f;
            for (int i = 0; i < 3; i++) if (i != axis) area *= Mathf.Max(sz[i], 0.005f);
            w += area * (part.b.center[axis] - center);
            wSum += area;
        }
        if (wSum <= 0f || Mathf.Abs(w / wSum) < 0.005f) return 1f;
        return Mathf.Sign(w);
    }

    // ================================================================ Màu

    /// <summary>Tô màu: áo hoodie, bộ lông ngựa (đầu / mõm / bờm + đuôi), quần yếm.</summary>
    public void ApplyLook(Color hoodie, int coat, int pants)
    {
        if (skins == null) skins = GetComponentsInChildren<SkinnedMeshRenderer>(true);
        PlayerProfile.Coat c = PlayerProfile.Coats[Mathf.Clamp(coat, 0, PlayerProfile.Coats.Length - 1)];
        if (!built) Build();
        TintFace(c.head);
        Color pantsCol = PlayerProfile.PantsColors[Mathf.Clamp(pants, 0, PlayerProfile.PantsColors.Length - 1)];
        foreach (SkinnedMeshRenderer s in skins)
        {
            Material[] mats = s.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (mats[i] == null) continue;
                Color? col = null;
                switch (mats[i].name.Replace(" (Instance)", ""))
                {
                    case "Body_Tint": col = hoodie; break;
                    case "HorseHead": col = c.head; break;
                    case "HorseMuzzle": col = c.muzzle; break;
                    case "HorseMane": col = c.mane; break;
                    case "Overalls": col = pantsCol; break;
                }
                if (col == null) continue;
                var mpb = new MaterialPropertyBlock();
                s.GetPropertyBlock(mpb, i);
                mpb.SetColor("_BaseColor", col.Value);
                mpb.SetColor("_Color", col.Value);
                s.SetPropertyBlock(mpb, i);
            }
        }
    }

    // ================================================================ Xác

    /// <summary>Đúc dáng hiện tại (đã nằm sau animation chết) thành một vật thể tĩnh có vật lý.</summary>
    public GameObject BakeCorpse(string objName)
    {
        var root = new GameObject(objName);
        root.transform.SetPositionAndRotation(transform.position, transform.rotation);
        foreach (SkinnedMeshRenderer s in skins)
        {
            if (s == null || s.sharedMesh == null) continue;
            var mesh = new Mesh { name = objName + "_mesh" };
            s.BakeMesh(mesh); // đã gồm tỉ lệ (useScale = true lại cho lưới cỡ gốc -> xác to gấp đôi)
            var go = new GameObject(s.name);
            go.transform.SetParent(root.transform, false);
            go.transform.SetPositionAndRotation(s.transform.position, s.transform.rotation);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = s.sharedMaterials;
            for (int i = 0; i < s.sharedMaterials.Length; i++)
            {
                var mpb = new MaterialPropertyBlock();
                s.GetPropertyBlock(mpb, i);
                mr.SetPropertyBlock(mpb, i);
            }
            go.AddComponent<CorpseMeshCleanup>().mesh = mesh;
        }
        CopyFaceTo(root.transform);
        // Va chạm: hộp ôm sát dáng nằm
        var bounds = new Bounds(root.transform.position, Vector3.zero);
        bool first = true;
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>())
        {
            if (first) { bounds = r.bounds; first = false; } else bounds.Encapsulate(r.bounds);
        }
        var box = root.AddComponent<BoxCollider>();
        box.center = root.transform.InverseTransformPoint(bounds.center);
        Vector3 sz = root.transform.InverseTransformVector(bounds.size);
        box.size = new Vector3(Mathf.Max(0.15f, Mathf.Abs(sz.x) * 0.85f), Mathf.Max(0.12f, Mathf.Abs(sz.y) * 0.85f), Mathf.Max(0.15f, Mathf.Abs(sz.z) * 0.85f));
        return root;
    }
}

/// <summary>Cỡ gốc của món đồ bị thu nhỏ khi nằm trên tay model.</summary>
public class HeldScaleMemo : MonoBehaviour { public Vector3 original; }

/// <summary>Huỷ mesh nướng ra khi xác bị xoá (không rò bộ nhớ qua nhiều màn).</summary>
public class CorpseMeshCleanup : MonoBehaviour
{
    public Mesh mesh;
    private void OnDestroy() { if (mesh != null) Destroy(mesh); }
}
