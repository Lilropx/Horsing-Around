using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Animations;
using UnityEngine.Playables;

/// <summary>
/// NPC hướng dẫn trong tutorial (người giám sát của công ty). TutorialDirector báo bước hiện tại + vật cần chỉ:
///  - Đứng chờ gần mục tiêu của bước (chỉ dời chỗ khi người chơi KHÔNG nhìn thấy -> không "biến" trước mặt).
///  - Quay mặt nhìn người chơi, bong bóng thoại hiện hướng dẫn khi lại gần.
///  - Người chơi tới gần / bước mới / bấm [E] nói chuyện -> giơ tay chỉ về mục tiêu.
/// Animation: thả clip vào model (.blend: action tên có "idle" / "point") hoặc Assets/Resources/Guide/ (tên chứa idle / point).
/// Chưa có clip thì tự tạo dáng bằng code (hạ tay khỏi tư thế chữ T, thở, nghiêng đầu, giơ tay chỉ).
/// </summary>
public class GuideNPC : Interactable
{
    [Header("Animation (để trống = tự tìm / tự tạo dáng)")]
    [SerializeField] private AnimationClip idleClip;
    [SerializeField] private AnimationClip pointClip;
    [SerializeField] private Animator animator;

    [Header("Hành vi")]
    [SerializeField] private string displayName = "SUPERVISOR";
    [SerializeField] private float talkRange = 7f;
    [SerializeField] private float pointRange = 4.5f;
    [SerializeField] private float pointTime = 2.6f;
    [SerializeField] private TextMeshPro bubble;
    [SerializeField] private Transform bubbleRoot;

    // Xương (tự tìm theo tên)
    private Transform head, spine, chest, upperL, upperR, foreR, hips;
    private readonly Dictionary<Transform, Quaternion> rest = new Dictionary<Transform, Quaternion>();

    private Transform player;
    private Camera cam;
    private Transform target;          // vật đang chỉ
    private string hint = "";
    private string title = "";
    private Vector3 wantPos;
    private bool needMove;
    private float moveWait;
    private float pointTimer, pointWeight, nextNag;
    private bool greetedThisStep;
    private float yaw;

    private PlayableGraph graph;
    private AnimationMixerPlayable mixer;
    private bool useClips;

    // ================================================================ Khởi tạo

    private void Awake()
    {
        if (animator == null) animator = GetComponentInChildren<Animator>();
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            switch (t.name)
            {
                case "Head": head = t; break;
                case "Bone.001": spine = t; break;
                case "Bone.002": chest = t; break;
                case "Upper_arm.L": upperL = t; break;
                case "Upper_arm.R": upperR = t; break;
                case "Fore_arm.R": foreR = t; break;
                case "hips": hips = t; break;
            }
        }
        foreach (Transform b in new[] { head, spine, chest, upperL, upperR, foreR, hips })
            if (b != null) rest[b] = b.localRotation;
        yaw = transform.eulerAngles.y;
        wantPos = transform.position;
        if (string.IsNullOrEmpty(promptMessage)) promptMessage = "[E] Talk";

        if (Resources.LoadAll<AnimationClip>("Guide") is AnimationClip[] extra)
            foreach (AnimationClip c in extra) Assign(c);
        useClips = animator != null && idleClip != null;
        if (useClips) BuildGraph();
    }

    private void Assign(AnimationClip c)
    {
        string n = c.name.ToLowerInvariant();
        if (idleClip == null && n.Contains("idle")) idleClip = c;
        else if (pointClip == null && (n.Contains("point") || n.Contains("guide") || n.Contains("show"))) pointClip = c;
    }

    private void BuildGraph()
    {
        graph = PlayableGraph.Create("GuideNPC");
        graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        var output = AnimationPlayableOutput.Create(graph, "Anim", animator);
        mixer = AnimationMixerPlayable.Create(graph, 2);
        output.SetSourcePlayable(mixer);
        var idle = AnimationClipPlayable.Create(graph, idleClip);
        graph.Connect(idle, 0, mixer, 0);
        if (pointClip != null) graph.Connect(AnimationClipPlayable.Create(graph, pointClip), 0, mixer, 1);
        mixer.SetInputWeight(0, 1f);
        graph.Play();
    }

    private void OnDestroy()
    {
        if (graph.IsValid()) graph.Destroy();
    }

#if UNITY_EDITOR
    /// <summary>Editor: tự gán clip trong file model (.blend có action "Idle" / "Point") khi chưa gán.</summary>
    private void OnValidate()
    {
        if (idleClip != null && pointClip != null) return;
        Animator a = animator != null ? animator : GetComponentInChildren<Animator>();
        if (a == null || a.avatar == null) return;
        string path = UnityEditor.AssetDatabase.GetAssetPath(a.avatar);
        if (string.IsNullOrEmpty(path)) return;
        foreach (Object o in UnityEditor.AssetDatabase.LoadAllAssetsAtPath(path))
            if (o is AnimationClip c && !c.name.StartsWith("__preview")) Assign(c);
    }
#endif

    // ================================================================ TutorialDirector gọi

    /// <summary>Đặt ngay vào chỗ đứng của bước hiện tại (lúc mới vào tutorial).</summary>
    public void SnapToSpot()
    {
        if (!needMove) return;
        transform.position = wantPos;
        needMove = false;
    }

    /// <summary>Bước mới: hướng dẫn + vật cần chỉ (null = không chỉ gì, đứng yên).</summary>
    public void SetStep(string stepTitle, string stepHint, Transform pointAt, bool relocate = true)
    {
        title = stepTitle;
        hint = stepHint;
        target = pointAt;
        greetedThisStep = false;
        nextNag = Time.time + 10f;
        if (relocate && target != null && FindStandSpot(target.position, out Vector3 spot))
        {
            wantPos = spot;
            needMove = (spot - transform.position).sqrMagnitude > 0.25f;
            moveWait = 0f;
        }
        UpdateBubbleText();
        if (PlayerNear(talkRange) && !needMove) Point();
    }

    public override string OnLook() => "[E] Talk to the supervisor";

    protected override void Interact()
    {
        ScreenOverlay.Instance?.Toast(string.IsNullOrEmpty(hint) ? "Keep it up!" : hint, 4f);
        AudioLibrary.PlayAt("NPC/Talk", transform.position + Vector3.up, 0.6f, 8f, ProceduralAudio.Knock, 0.15f);
        Point();
    }

    private void Point()
    {
        if (target == null) return;
        pointTimer = pointTime;
        nextNag = Time.time + 14f;
    }

    // ================================================================ Mỗi khung

    private void Update()
    {
        if (player == null)
        {
            PlayerMotor m = FindFirstObjectByType<PlayerMotor>();
            if (m != null) player = m.transform;
        }
        if (cam == null) cam = Camera.main;
        if (player == null) return;

        // Dời chỗ tới gần mục tiêu khi người chơi không nhìn thấy (đợi tối đa 6 s rồi dời luôn)
        if (needMove)
        {
            moveWait += Time.deltaTime;
            if (!SeenByPlayer() || (moveWait > 10f && !PlayerNear(6f)))
            {
                transform.position = wantPos;
                needMove = false;
            }
        }

        // Lại gần lần đầu trong bước / đứng gần lâu chưa làm -> chỉ đường
        bool near = PlayerNear(pointRange);
        if (near && !greetedThisStep) { greetedThisStep = true; Point(); }
        if (near && Time.time > nextNag) Point();

        pointTimer -= Time.deltaTime;
        pointWeight = Mathf.MoveTowards(pointWeight, pointTimer > 0f ? 1f : 0f, Time.deltaTime * 3f);
        if (useClips && pointClip != null && mixer.IsValid())
        {
            mixer.SetInputWeight(0, 1f - pointWeight);
            mixer.SetInputWeight(1, pointWeight);
            if (pointTimer > pointTime - 0.05f) mixer.GetInput(1).SetTime(0); // phát lại từ đầu mỗi lần chỉ
        }

        // Quay người: nhìn người chơi; đang chỉ thì xoay một nửa về phía mục tiêu
        Vector3 toPlayer = player.position - transform.position;
        toPlayer.y = 0f;
        Vector3 face = toPlayer;
        if (pointWeight > 0.01f && target != null)
        {
            Vector3 toTarget = target.position - transform.position;
            toTarget.y = 0f;
            face = Vector3.Slerp(toPlayer.normalized, toTarget.normalized, 0.55f * pointWeight);
        }
        if (face.sqrMagnitude > 0.01f && toPlayer.magnitude < talkRange * 1.5f)
            yaw = Mathf.MoveTowardsAngle(yaw, Quaternion.LookRotation(face).eulerAngles.y, 160f * Time.deltaTime);
        transform.rotation = Quaternion.Euler(0f, yaw, 0f);

        // Bong bóng thoại
        if (bubbleRoot != null)
        {
            bool show = PlayerNear(talkRange) && !string.IsNullOrEmpty(hint);
            if (bubbleRoot.gameObject.activeSelf != show) bubbleRoot.gameObject.SetActive(show);
            if (show && cam != null) bubbleRoot.rotation = Quaternion.LookRotation(bubbleRoot.position - cam.transform.position);
        }
    }

    private void LateUpdate()
    {
        if (player == null) return;
        float t = Time.time;
        if (!useClips)
        {
            foreach (var kv in rest) kv.Key.localRotation = kv.Value; // về tư thế gốc rồi dựng dáng mới
            // Thở + đung đưa nhẹ
            if (chest != null) chest.localRotation *= Quaternion.Euler(Mathf.Sin(t * 1.7f) * 1.8f, 0f, 0f);
            if (spine != null) spine.localRotation *= Quaternion.Euler(0f, 0f, Mathf.Sin(t * 0.6f) * 1.5f);
            // Hạ 2 tay khỏi tư thế chữ T
            Vector3 down = -transform.up;
            AimBone(upperL, Vector3.Lerp(down, -transform.right, 0.18f) + transform.forward * 0.06f, 1f);
            AimBone(upperR, Vector3.Lerp(down, transform.right, 0.18f) + transform.forward * 0.06f, 1f);
            // Giơ tay phải chỉ mục tiêu
            if (pointWeight > 0.001f && target != null && upperR != null)
            {
                Vector3 dir = (target.position + Vector3.up * 0.4f - upperR.position).normalized;
                dir = Vector3.Lerp(dir, Vector3.up, 0.12f);
                AimBone(upperR, dir, pointWeight);
            }
        }
        // Đầu nhìn người chơi (cả khi có clip)
        if (head != null && cam != null)
        {
            Vector3 look = cam.transform.position - head.position;
            Vector3 local = transform.InverseTransformDirection(look);
            float yawH = Mathf.Clamp(Mathf.Atan2(local.x, local.z) * Mathf.Rad2Deg, -55f, 55f);
            float pitchH = Mathf.Clamp(-Mathf.Atan2(local.y, new Vector2(local.x, local.z).magnitude) * Mathf.Rad2Deg, -30f, 30f);
            if (PlayerNear(talkRange * 1.5f))
                head.rotation = Quaternion.AngleAxis(yawH, transform.up) * Quaternion.AngleAxis(pitchH, transform.right) * head.rotation;
        }
    }

    /// <summary>Xoay xương cánh tay để hướng (vai -> khuỷu) trùng 'dir' (thế giới), trộn theo w.</summary>
    private static void AimBone(Transform bone, Vector3 dir, float w)
    {
        if (bone == null || bone.childCount == 0 || w <= 0f) return;
        Transform child = null;
        foreach (Transform c in bone) { child = c; break; }
        Vector3 cur = child.position - bone.position;
        if (cur.sqrMagnitude < 1e-6f) return;
        Quaternion delta = Quaternion.FromToRotation(cur.normalized, dir.normalized);
        bone.rotation = Quaternion.Slerp(Quaternion.identity, delta, w) * bone.rotation;
    }

    // ================================================================ Tiện ích

    private bool PlayerNear(float r) => player != null && (player.position - transform.position).sqrMagnitude < r * r;

    private bool SeenByPlayer()
    {
        if (cam == null) return true;
        Vector3 to = transform.position + Vector3.up * 0.6f - cam.transform.position;
        if (to.magnitude > 18f) return false;
        if (Vector3.Dot(cam.transform.forward, to.normalized) < 0.35f) return false;
        return !Physics.Raycast(cam.transform.position, to.normalized, to.magnitude - 0.4f, 1, QueryTriggerInteraction.Ignore);
    }

    /// <summary>Chỗ đứng cách mục tiêu ~1.3-1.8 m, trên NavMesh, thấy được mục tiêu, gần đường người chơi đi tới.</summary>
    private bool FindStandSpot(Vector3 at, out Vector3 spot)
    {
        spot = default;
        float best = float.MaxValue;
        bool found = false;
        Vector3 from = player != null ? player.position : transform.position;
        for (int i = 0; i < 16; i++)
        {
            float a = i * Mathf.PI * 2f / 16f;
            float r = i % 2 == 0 ? 1.4f : 1.8f;
            Vector3 c = at + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r;
            Vector3 p;
            if (NavMesh.SamplePosition(c, out NavMeshHit hit, 0.6f, NavMesh.AllAreas)) p = hit.position;
            else if (Physics.Raycast(new Vector3(c.x, from.y + 1.2f, c.z), Vector3.down, out RaycastHit floor, 2.5f, 1, QueryTriggerInteraction.Ignore) && floor.normal.y > 0.8f)
                p = floor.point; // scene không có NavMesh (tutorial): tìm sàn bằng tia
            else continue;
            if (Mathf.Abs(p.y - at.y) > 1.6f && Mathf.Abs(p.y - from.y) > 0.5f) continue; // tầng khác
            Vector3 eye = p + Vector3.up * 0.8f;
            Vector3 tgt = at + Vector3.up * 0.4f;
            if (Physics.Linecast(eye, tgt, out RaycastHit block, 1, QueryTriggerInteraction.Ignore) && (block.point - tgt).sqrMagnitude > 0.5f) continue;
            if (Physics.CheckCapsule(p + Vector3.up * 0.3f, p + Vector3.up * 0.9f, 0.22f, 1, QueryTriggerInteraction.Ignore)) continue;
            float score = (p - from).sqrMagnitude;
            if (score < best) { best = score; spot = p; found = true; }
        }
        return found;
    }

    private void UpdateBubbleText()
    {
        if (bubble == null) return;
        bubble.text = $"<b><color=#FFC85A>{displayName}</color></b>\n<size=75%>{title}</size>\n<size=60%>{hint}</size>";
    }
}
