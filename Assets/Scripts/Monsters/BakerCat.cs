using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;

/// <summary>
/// BAKER CAT — con mèo làm bánh.
///
/// Vòng đời:
///  Roam          đi lang thang một lúc.
///  SeekAttention tìm tới người chơi, bám theo, meo meo. "Cơn thèm được chú ý" (Need) tăng dần.
///                Need đầy mà không ai vuốt ve -> GÀO to theo chu kỳ (tiếng ồn lớn, kéo quái khác tới).
///  Content       được vuốt đủ (Need về 0) -> gừ gừ, rồi bỏ đi lang thang một thời gian dài.
///  Kneading      vuốt QUÁ ĐÀ (vuốt tiếp khi nó đã hài lòng, overpetLimit lần trong overpetWindow giây)
///                -> nó nhảy lên người chơi và nhào bột. Bấm Space liên tục để giãy, hết giờ = thành biscuit.
///  Fleeing       người chơi giãy thoát -> mèo hoảng, chạy đi chỗ khác.
///
/// Gợi ý cho người chơi: mắt mèo đổi màu (vàng = đòi chú ý, xanh = hài lòng, đỏ dần = sắp nhào bột),
/// dòng nhắc khi nhìn vào mèo cũng đổi theo.
/// </summary>
public class BakerCat : MonsterBase
{
    private enum State { Roam, SeekAttention, Content, Kneading, Fleeing }

    [Header("Chu kỳ")]
    [Tooltip("Thời gian đi lang thang trước khi đòi chú ý (giây, ngẫu nhiên trong khoảng)")]
    [SerializeField] private Vector2 roamTimeRange = new Vector2(20f, 40f);
    [Tooltip("Sau khi được vuốt đủ, bao lâu mới đòi chú ý lại")]
    [SerializeField] private Vector2 contentTimeRange = new Vector2(45f, 75f);
    [SerializeField] private float contentLingerTime = 2.5f;
    [SerializeField] private Vector2 roamPauseRange = new Vector2(1f, 4f);

    [Header("Đòi chú ý")]
    [Tooltip("Số giây để Need từ 0 lên đầy")]
    [SerializeField] private float needFillTime = 20f;
    [SerializeField] private float followDistance = 1.5f;
    [Tooltip("Người chơi trốn trong tủ: mèo ngồi chờ trước tủ tối đa bao lâu (giây) rồi chán bỏ đi")]
    [SerializeField] private float hiddenWaitTime = 12f;
    [SerializeField] private float walkSpeed = 2.2f;
    [SerializeField] private float catchUpSpeed = 5f;
    [SerializeField] private float meowInterval = 4f;
    [SerializeField] private float meowNoiseRadius = 4f;

    [Header("Gào (khi bị bỏ mặc)")]
    [SerializeField] private float yowlInterval = 6f;
    [SerializeField] private float yowlNoiseRadius = 30f;

    [Header("Vuốt ve")]
    [Tooltip("Mỗi lần vuốt giảm Need bao nhiêu (0..1)")]
    [SerializeField] private float petAmount = 0.4f;
    [Tooltip("Vuốt thêm bao nhiêu lần khi mèo ĐÃ hài lòng thì bị nhào bột")]
    [SerializeField, Min(1)] private int overpetLimit = 3;
    [Tooltip("Các lần vuốt thừa phải nằm trong khoảng thời gian này mới cộng dồn")]
    [SerializeField] private float overpetWindow = 6f;

    [Header("Nhào bột")]
    [SerializeField] private float kneadTime = 4.5f;
    [SerializeField, Min(1)] private int kneadPressesToEscape = 14;
    [Tooltip("Máu bị rút mỗi giây khi đang bị nhào (gây theo nhịp, không giết ngay)")]
    [SerializeField] private float kneadDamagePerSecond = 7f;
    [SerializeField] private float kneadTickInterval = 0.5f;
    [Tooltip("Cú cào cuối khi hết giờ mà chưa thoát được")]
    [SerializeField] private float kneadFinalScratch = 15f;
    private float kneadTick;
    [SerializeField] private float fleeTime = 8f;

    [Header("Animation (model thật)")]
    [Tooltip("Animator của model (BakerCat.controller). Để trống = dùng hiệu ứng code cho model khối")]
    [SerializeField] private Animator animator;
    public Animator Anim => animator;
    [Tooltip("Tốc độ (m/s) ứng với clip chạy ở tốc độ gốc")]
    [SerializeField] private float runAnimSpeed = 3.5f;
    [Tooltip("Khoảng cách đứng trước mặt người chơi khi nhào bột")]
    [SerializeField] private float kneadDistance = 1f;
    [Tooltip("Tên material mắt trong model (tự tìm để đổi màu theo tâm trạng)")]
    [SerializeField] private string eyeMaterialName = "Eye";

    [Header("Visual (gán sẵn trong prefab)")]
    [SerializeField] private Renderer[] eyes = new Renderer[0];
    [SerializeField] private Transform body;
    [SerializeField] private Transform[] frontPaws = new Transform[0];
    [SerializeField] private Transform tail;

    [Header("Âm thanh (để trống thì bỏ qua)")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip meowClip;
    [SerializeField] private AudioClip yowlClip;
    [SerializeField] private AudioClip purrClip;
    [SerializeField] private AudioClip kneadClip;
    [SerializeField] private AudioClip hissClip;

    [Header("Events")]
    public UnityEvent onMeow;
    public UnityEvent onYowl;
    public UnityEvent onPurr;
    public UnityEvent onKneadStart;
    public UnityEvent onKneadEscaped;
    public UnityEvent onBiscuit;

    /// <summary>0..1: cơn thèm được chú ý.</summary>
    public float Need { get; private set; }
    public int OverpetCount => overpetCount;

    private State state;
    private float stateTimer;     // thời gian còn lại của trạng thái hiện tại
    private float actionTimer;    // nhịp meo / gào / dừng nghỉ
    private float lastOverpetTime = -999f;
    private int overpetCount;
    private bool roamPaused;
    private bool warnedYowl;
    private static bool introShown;

    private MaterialPropertyBlock mpb;
    private Vector3 bodyBasePos;
    private Quaternion tailBaseRot;
    private Vector3[] pawBasePos;

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

    private static readonly Color EyeCalm = new Color(0.55f, 0.9f, 0.4f);
    private static readonly Color EyeNeedy = new Color(1f, 0.85f, 0.2f);
    private static readonly Color EyeAngry = new Color(1f, 0.1f, 0.05f);

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() => introShown = false;

    public override float ThreatLevel => state switch
    {
        State.Kneading => 1f,
        State.SeekAttention => 0.6f,
        _ => 0f,
    };

    protected override void Awake()
    {
        base.Awake();
        mpb = new MaterialPropertyBlock();
        if (body != null) bodyBasePos = body.localPosition;
        if (tail != null) tailBaseRot = tail.localRotation;
        pawBasePos = new Vector3[frontPaws.Length];
        for (int i = 0; i < frontPaws.Length; i++)
            if (frontPaws[i] != null) pawBasePos[i] = frontPaws[i].localPosition;

        // Model thật: mắt là một material trong mesh -> đổi màu riêng ô material đó
        if (eyes.Length == 0 && !string.IsNullOrEmpty(eyeMaterialName))
        {
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            {
                Material[] mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    if (mats[i] != null && mats[i].name.Contains(eyeMaterialName)) eyeSlots.Add((r, i));
            }
        }
        groomTimer = Random.Range(6f, 12f);
    }

    private readonly System.Collections.Generic.List<(Renderer r, int index)> eyeSlots =
        new System.Collections.Generic.List<(Renderer, int)>();
    private float groomTimer;

    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int RunMulHash = Animator.StringToHash("RunMul");
    private static readonly int GroomHash = Animator.StringToHash("Groom");
    private static readonly int PettedHash = Animator.StringToHash("Petted");
    private static readonly int KneadingHash = Animator.StringToHash("Kneading");

    private void UpdateAnimator(float dt)
    {
        if (animator == null) return;

        float speed = agent.isOnNavMesh ? agent.velocity.magnitude : 0f;
        animator.SetFloat(SpeedHash, speed);
        animator.SetFloat(RunMulHash, Mathf.Clamp(speed / Mathf.Max(0.1f, runAnimSpeed), 0.6f, 1.8f));
        animator.SetBool(KneadingHash, state == State.Kneading);

        // Thỉnh thoảng liếm lông khi đứng yên
        if (speed < 0.1f && state != State.Kneading && state != State.SeekAttention)
        {
            groomTimer -= dt;
            if (groomTimer <= 0f)
            {
                animator.SetTrigger(GroomHash);
                groomTimer = Random.Range(8f, 16f);
            }
        }
    }

    protected override void Start()
    {
        base.Start();
        EnterRoam(Random.Range(roamTimeRange.x, roamTimeRange.y));
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (TickRepel()) { UpdateVisuals(); UpdateAnimator(dt); return; } // trúng đồ chống quái
        if (state != State.Kneading && TickShadeAlarm(dt)) { UpdateVisuals(); UpdateAnimator(dt); return; } // đang rít về phía Shade

        switch (state)
        {
            case State.Roam: UpdateRoam(dt); break;
            case State.SeekAttention: UpdateSeek(dt); break;
            case State.Content: UpdateContent(dt); break;
            case State.Kneading: UpdateKneading(dt); break;
            case State.Fleeing: UpdateFleeing(dt); break;
        }

        UpdateVisuals();
        UpdateAnimator(dt);
    }

    // ================================================================ Trạng thái

    private void EnterRoam(float duration)
    {
        EndSquat();
        state = State.Roam;
        SetStateName("Roam");
        stateTimer = duration;
        agent.speed = walkSpeed;
        roamPaused = false;
        MoveTo(RandomRoomPoint());
    }

    private void UpdateRoam(float dt)
    {
        stateTimer -= dt;
        if (stateTimer <= 0f && PlayerAlive && !GaveUpOnHidden)
        {
            EnterSeek();
            return;
        }
        Wander(dt);
    }

    private void EnterSeek()
    {
        state = State.SeekAttention;
        SetStateName("SeekAttention");
        Need = 0f;
        actionTimer = meowInterval * 0.5f;
        warnedYowl = false;

        if (!introShown)
        {
            introShown = true;
            TargetToast("The Baker Cat wants attention... pet it [E], but not too much");
        }
    }

    private void UpdateSeek(float dt)
    {
        if (!PlayerAlive)
        {
            EnterRoam(Random.Range(roamTimeRange.x, roamTimeRange.y));
            return;
        }

        Need = Mathf.Min(1f, Need + dt / Mathf.Max(1f, needFillTime));
        // Người chơi trốn trong tủ: chờ một lúc rồi chán bỏ đi (trước đây ngồi canh mãi, kéo cả quái khác tới kẹt theo)
        if (TargetHidden)
        {
            if (WatchHiddenTarget(dt, hiddenWaitTime))
            {
                GiveUpOnHidden(30f);
                Need = 0f;
                EnterRoam(Random.Range(roamTimeRange.x, roamTimeRange.y));
                return;
            }
        }
        else ResetHiddenWatch();
        if (!TickSquat(dt)) FollowPlayer();

        actionTimer -= dt;
        if (actionTimer > 0f) return;

        if (Need >= 1f)
        {
            Yowl();
            actionTimer = yowlInterval;
            if (squatDirt == null && !TargetHidden && Time.time >= squatCooldownUntil && Random.value < SquatChance) TryStartSquat();
        }
        else
        {
            Meow();
            actionTimer = meowInterval;
        }
    }

    private void EnterContent()
    {
        EndSquat();
        state = State.Content;
        SetStateName("Content");
        Need = 0f;
        stateTimer = Random.Range(contentTimeRange.x, contentTimeRange.y);
        actionTimer = contentLingerTime; // ngồi gừ gừ một lúc rồi mới đi
        Stop();
        Play("Purr", purrClip);
        onPurr.Invoke();
    }

    private void UpdateContent(float dt)
    {
        stateTimer -= dt;
        if (stateTimer <= 0f && PlayerAlive && !GaveUpOnHidden)
        {
            EnterSeek();
            return;
        }

        if (actionTimer > 0f)
        {
            actionTimer -= dt;
            if (player != null) FaceTowards(player.position, 180f);
            if (actionTimer <= 0f) MoveTo(RandomRoomPoint());
            return;
        }
        Wander(dt);
    }

    private void StartKneading()
    {
        if (PlayerSafe) return; // (mèo không bị phòng an toàn chặn nữa - xem MonsterBase.RespectsSafeRoom)
        if (player == null || target == null) return;

        // Đè người đang bị nhắm (online: người chơi từ xa giãy trên máy họ, kết quả gửi về)
        bool ok = target.Restrain("The Baker Cat is kneading you into a biscuit!",
            kneadTime, kneadPressesToEscape, 0f, OnKneadEscaped, OnKneadFailed);
        if (!ok) return;

        state = State.Kneading;
        SetStateName("Kneading");
        kneadTick = 0f;
        Stop();

        // Nhảy tới ngay trước mặt người chơi
        Vector3 front = player.position + Vector3.ProjectOnPlane(player.forward, Vector3.up).normalized * kneadDistance;
        agent.Warp(front);
        FaceTowards(player.position, 9999f);

        Play("Knead", kneadClip);
        onKneadStart.Invoke();
    }

    private void UpdateKneading(float dt)
    {
        // Người chơi chết giữa chừng (hết máu) -> trói tự nhả mà không gọi callback: mèo no nê bỏ đi
        if (!PlayerAlive)
        {
            EnterContent();
            return;
        }
        if (player != null) FaceTowards(player.position, 720f);
        // Rút máu dần theo nhịp (vuốt nhào bột)
        kneadTick += dt;
        if (kneadTick >= kneadTickInterval)
        {
            kneadTick -= kneadTickInterval;
            HurtPlayer(kneadDamagePerSecond * kneadTickInterval, "Kneaded into a biscuit by the Baker Cat");
        }
    }

    public bool IsKneading => state == State.Kneading;

    /// <summary>Đang nhào ai thì giữ đúng người đó (host không đổi sang người gần hơn giữa chừng).</summary>
    public override PlayerTarget PreferredTarget() =>
        state == State.Kneading && target != null && target.IsAlive && PlayerTarget.All.Contains(target) ? target : null;

    protected override void OnTargetChanged(PlayerTarget oldTarget, PlayerTarget newTarget)
    {
        // Người đang bị nhào biến mất (rời phòng / chết vì thứ khác): thôi nhào, không rút máu người mới từ xa
        if (state != State.Kneading) return;
        if (oldTarget != null && oldTarget.IsAlive) oldTarget.FreeFromRestraint();
        EnterContent();
    }

    protected override void OnRepelled(RepelKind kind, Vector3 from, float duration)
    {
        if (state == State.Kneading && target != null) target.FreeFromRestraint(); // thả người đang bị nhào (họ được tính là thoát)
        state = State.Fleeing;
        stateTimer = duration + fleeTime;
    }

    private void OnKneadEscaped()
    {
        overpetCount = 0;
        Need = 0f;
        Play("Hiss", hissClip);
        onKneadEscaped.Invoke();
        TargetToast("You shook the cat off!");

        state = State.Fleeing;
        SetStateName("Fleeing");
        stateTimer = fleeTime;
        agent.speed = catchUpSpeed;
        MoveTo(RandomPointAwayFrom(player != null ? player.position : transform.position, 12f));
    }

    private void OnKneadFailed()
    {
        // Không giết ngay: cú cào cuối rồi mèo no nê bỏ đi (bị nhào nhiều lần mới chết)
        HurtPlayer(kneadFinalScratch, "Kneaded into a biscuit by the Baker Cat");
        if (!PlayerAlive) onBiscuit.Invoke();
        else TargetToast("The cat clawed you and wandered off... (-HP)");
        EnterContent(); // mèo no nê ngồi liếm chân
    }

    private void UpdateFleeing(float dt)
    {
        stateTimer -= dt;
        if (stateTimer <= 0f)
        {
            EnterRoam(Random.Range(contentTimeRange.x, contentTimeRange.y));
            return;
        }
        if (HasArrived()) MoveTo(RandomPointAwayFrom(player != null ? player.position : transform.position, 12f));
    }

    // ================================================================ Vuốt ve (gọi từ CatPetInteractable)

    public string PetPrompt
    {
        get
        {
            switch (state)
            {
                case State.Kneading: return string.Empty;
                case State.Fleeing: return "The cat is upset";
                case State.SeekAttention:
                    return Need >= 1f ? "Pet the cat (it's yowling!)" : "Pet the cat";
                default:
                    if (overpetCount >= overpetLimit - 1) return "Pet the cat (its claws are out...)";
                    return overpetCount > 0 ? "Pet the cat (it looks restless)" : "Pet the cat (it seems content)";
            }
        }
    }

    public void Pet()
    {
        if (state == State.Kneading || state == State.Fleeing || !PlayerAlive) return;

        // Đang đòi chú ý: vuốt là đúng (kể cả khi nó vừa mới bắt đầu đòi)
        if (state == State.SeekAttention)
        {
            Need -= petAmount;
            Meow();
            if (animator != null) animator.SetTrigger(PettedHash);
            if (Need <= 0f) EnterContent();
            return;
        }

        // Mèo đã hài lòng mà vẫn vuốt -> vuốt quá đà
        if (Time.time - lastOverpetTime > overpetWindow) overpetCount = 0;
        lastOverpetTime = Time.time;
        overpetCount++;

        if (overpetCount >= overpetLimit) StartKneading();
        else
        {
            Play("Purr", purrClip);
            if (animator != null) animator.SetTrigger(PettedHash);
        }
    }

    // ================================================================ AI nâng cấp
    //  - Báo hiệu Shade: Shade đang hiện hình trong 16 m, hoặc bất kỳ Shade nào (kể cả đang ẩn / ngủ) trong 8 m -> mèo khựng lại,
    //    quay về phía nó, rít (mắt đỏ). Shade chưa hiện hình thì chỉ rít tối đa 4 giây rồi thôi để ý con đó 20 giây.
    //  - Nằm lì lên việc: gào (bị bỏ mặc) mà vẫn không ai vuốt -> có lúc tới nằm đè lên vết bẩn gần người chơi nhất;
    //    vết đó KHÔNG lau được (Dirt.Blocker) cho tới khi vuốt mèo cho hết thèm. Nằm tối đa 60 giây.

    private const float ShadeAlarmVisible = 16f;
    private const float ShadeAlarmHidden = 8f;
    private const float SquatChance = 0.5f;
    private const float SquatMaxTime = 60f;

    private float shadeCheckTimer, hissCooldown, alarmStarted = -1f;
    private MonsterBase alarmShade;
    private MonsterBase ignoredShade;
    private float ignoreShadeUntil;

    private Dirt squatDirt;
    private float squatUntil, squatCooldownUntil, squatMeowAt;

    /// <summary>Đang rít về phía Shade (debug / kiểm thử).</summary>
    public bool IsAlarmed => alarmShade != null;
    /// <summary>Vết bẩn đang nằm đè (null nếu không).</summary>
    public Dirt SquattingOn => squatDirt;

    private bool TickShadeAlarm(float dt)
    {
        hissCooldown -= dt;
        shadeCheckTimer -= dt;
        if (shadeCheckTimer <= 0f)
        {
            shadeCheckTimer = 0.4f;
            MonsterBase found = null;
            float bestD = float.PositiveInfinity;
            foreach (MonsterBase s in FindObjectsByType<MonsterBase>(FindObjectsSortMode.None))
            {
                if (!(s is ShadeMonster) && !(s is SheetLurker)) continue;
                bool visible = s is ShadeMonster sh && sh.IsManifested || s is SheetLurker lk && lk.IsRevealed;
                if (!visible && s == ignoredShade && Time.time < ignoreShadeUntil) continue;
                float d = Vector3.Distance(s.transform.position, transform.position);
                if (d > (visible ? ShadeAlarmVisible : ShadeAlarmHidden) || d >= bestD) continue;
                bestD = d;
                found = s;
            }
            if (found != alarmShade) alarmStarted = found != null ? Time.time : -1f;
            alarmShade = found;
        }
        if (alarmShade == null) return false;

        // Shade còn ẩn: rít một lúc rồi thôi (không đứng chôn chân cạnh chỗ nó ngủ)
        if (!(alarmShade is ShadeMonster shm && shm.IsManifested) && !(alarmShade is SheetLurker lkr && lkr.IsRevealed) && Time.time - alarmStarted > 4f)
        {
            ignoredShade = alarmShade;
            ignoreShadeUntil = Time.time + 20f;
            alarmShade = null;
            return false;
        }

        Stop();
        FaceTowards(alarmShade.transform.position, 540f);
        if (hissCooldown <= 0f)
        {
            hissCooldown = 3f;
            Play("Hiss", hissClip);
        }
        return true;
    }

    private void TryStartSquat()
    {
        if (player == null) return;
        Dirt best = null;
        float bestD = 16f;
        foreach (Dirt d in Dirt.All)
        {
            if (d == null || SafeRoom.Contains(d.transform.position)) continue;
            float dist = Vector3.Distance(d.transform.position, player.position);
            if (dist < bestD && NavMesh.SamplePosition(d.transform.position, out _, 1f, agent.areaMask)) { bestD = dist; best = d; }
        }
        if (best == null) return;
        squatDirt = best;
        squatUntil = Time.time + SquatMaxTime;
        agent.speed = catchUpSpeed;
        MoveTo(best.transform.position);
        Dirt.Blocker = IsBlocking;
        if (logStateChanges) Debug.Log($"[BakerCat] nằm lì lên {best.name}", this);
    }

    /// <summary>true = đang xử lý nằm lì (không bám theo người chơi).</summary>
    private bool TickSquat(float dt)
    {
        if (squatDirt == null) return false;
        if (Time.time > squatUntil) { EndSquat(); return false; }
        Vector3 to = squatDirt.transform.position - transform.position;
        to.y = 0f;
        if (to.magnitude > 0.45f) { agent.speed = to.magnitude > 6f ? catchUpSpeed : walkSpeed; MoveTo(squatDirt.transform.position); }
        else
        {
            Stop();
            if (player != null) FaceTowards(player.position, 200f);
        }
        return true;
    }

    private void EndSquat()
    {
        if (squatDirt != null) squatCooldownUntil = Time.time + 45f;
        squatDirt = null;
    }

    /// <summary>Dirt.Blocker: vết này đang bị một con mèo nằm đè (đã tới nơi).</summary>
    private static bool IsBlocking(Dirt d)
    {
        foreach (MonsterBase m in All)
        {
            if (!(m is BakerCat cat) || cat.squatDirt != d) continue;
            Vector3 to = d.transform.position - cat.transform.position;
            to.y = 0f;
            if (to.magnitude > 0.9f) continue;
            if (Time.time >= cat.squatMeowAt)
            {
                cat.squatMeowAt = Time.time + 2f;
                cat.Meow(); // "mrrp" - vuốt tao trước đã
            }
            return true;
        }
        return false;
    }

    // ================================================================ Hành vi phụ

    private void Wander(float dt)
    {
        agent.speed = walkSpeed;

        if (roamPaused)
        {
            actionTimer -= dt;
            if (actionTimer <= 0f)
            {
                roamPaused = false;
                MoveTo(RandomRoomPoint());
            }
            return;
        }

        if (HasArrived())
        {
            roamPaused = true;
            actionTimer = Random.Range(roamPauseRange.x, roamPauseRange.y);
        }
    }

    private void FollowPlayer()
    {
        if (player == null) return;

        // Người chơi trốn trong tủ: mèo ngồi chờ ngay trước cửa tủ (và vẫn kêu/gào như thường)
        bool hidden = TargetHidden;
        Vector3 target = hidden ? TargetSpot.ExitPosition : player.position;
        float stopAt = hidden ? 0.4f : followDistance;

        Vector3 delta = target - transform.position;
        delta.y = 0f;
        float d = delta.magnitude;
        if (d > stopAt)
        {
            agent.speed = d > 6f ? catchUpSpeed : walkSpeed;
            MoveTo(target);
        }
        else
        {
            Stop();
            FaceTowards(hidden ? TargetSpot.transform.position : player.position, 270f);
        }
    }

    private void Meow()
    {
        Play("Meow", meowClip);
        onMeow.Invoke();
        NoiseSystem.Emit(transform.position, meowNoiseRadius, NoiseType.CatYowl, gameObject);
    }

    private void Yowl()
    {
        Play("Yowl", yowlClip);
        onYowl.Invoke();
        NoiseSystem.Emit(transform.position, yowlNoiseRadius, NoiseType.CatYowl, gameObject);

        if (!warnedYowl)
        {
            warnedYowl = true;
            TargetToast("The cat is yowling! Something might hear it...");
        }
    }

    /// <summary>Tiếng hành động: thư mục Audio/Monsters/&lt;quái&gt;/&lt;action&gt; (trống thì dùng clip gán sẵn).</summary>
    private void Play(string action, AudioClip clip) => PlayAction(audioSource, action, clip);

    // ================================================================ Visual

    private void UpdateVisuals()
    {
        // Màu mắt
        Color eye;
        switch (state)
        {
            case State.SeekAttention:
                eye = Color.Lerp(EyeNeedy, new Color(1f, 0.45f, 0.1f), Need);
                break;
            case State.Kneading:
            case State.Fleeing:
                eye = EyeAngry;
                break;
            default:
                eye = Color.Lerp(EyeCalm, EyeAngry, overpetLimit > 1 ? (float)overpetCount / (overpetLimit - 1) : 0f);
                break;
        }
        if (alarmShade != null) eye = EyeAngry; // đang rít về phía Shade

        for (int i = 0; i < eyes.Length; i++)
        {
            if (eyes[i] == null) continue;
            eyes[i].GetPropertyBlock(mpb);
            mpb.SetColor(BaseColorId, eye);
            mpb.SetColor(EmissionId, eye * 3f);
            eyes[i].SetPropertyBlock(mpb);
        }
        foreach (var (r, index) in eyeSlots)
        {
            if (r == null) continue;
            r.GetPropertyBlock(mpb, index);
            mpb.SetColor(BaseColorId, eye);
            mpb.SetColor(EmissionId, eye * 3f);
            r.SetPropertyBlock(mpb, index);
        }

        float t = Time.time;
        float speed01 = agent.isOnNavMesh ? Mathf.Clamp01(agent.velocity.magnitude / Mathf.Max(0.1f, catchUpSpeed)) : 0f;

        // Thân nhún khi đi
        if (body != null)
            body.localPosition = bodyBasePos + Vector3.up * (Mathf.Abs(Mathf.Sin(t * 12f)) * 0.025f * speed01);

        // Đuôi vẫy: nhanh khi đòi chú ý / bực
        if (tail != null)
        {
            float wagSpeed = state == State.SeekAttention ? 6f : state == State.Kneading ? 14f : 2f;
            float wagAmp = state == State.Content ? 10f : 25f;
            tail.localRotation = tailBaseRot * Quaternion.Euler(0f, Mathf.Sin(t * wagSpeed) * wagAmp, 0f);
        }

        // Chân trước nhào bột
        for (int i = 0; i < frontPaws.Length; i++)
        {
            if (frontPaws[i] == null) continue;
            float k = state == State.Kneading ? Mathf.Max(0f, Mathf.Sin(t * 14f + i * Mathf.PI)) * 0.06f : 0f;
            frontPaws[i].localPosition = pawBasePos[i] + Vector3.up * k;
        }
    }

#if UNITY_EDITOR
    protected override void OnDrawGizmos()
    {
        base.OnDrawGizmos();
        UnityEditor.Handles.Label(transform.position + Vector3.up * 1f, $"Need {Need:0.00}  Overpet {overpetCount}/{overpetLimit}");
    }
#endif
}
