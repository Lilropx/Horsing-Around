using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Gián khổng lồ.
/// - Bình thường BÒ TRÊN MỌI BỀ MẶT (sàn, tường, trần, đồ đạc): tự bám mặt phẳng bằng raycast, gặp tường thì leo lên,
///   tới mép thì vòng qua cạnh. Đi theo đường NavMesh giữa các phòng để qua được cửa.
/// - Bị chọc (rọi đèn đủ lâu, bấm [E]) -> rít, nhảy khỏi bề mặt xuống sàn và rượt người đó trên NavMesh.
/// - Người chơi chạy xa -> khựng lại xoè cánh (báo trước) rồi BAY tới, đáp xuống thì mệt.
/// - Mất dấu / trốn tủ / hết giờ -> bò đi chỗ khác rồi leo lại lên tường / trần, bình tĩnh một lúc.
///
/// CÂN BẰNG (người chơi đi bộ 5 m/s, chạy 8 m/s)
///  - Bị rọi: dừng lại + rít nhỏ cảnh báo ở 'warnAt' giây, chỉ nổi điên sau 'lightToProvoke' giây -> kịp quay đèn đi.
///  - Chạy 6.2 m/s: nhanh hơn đi bộ, chậm hơn chạy -> phải dùng thể lực.
///  - Bay: chỉ 1 lần mỗi cuộc rượt, có 0.6 s xoè cánh báo trước, đáp xuống mệt 2.5 s.
///  - Cắn 15 máu, cắn xong khựng 1.1 s. Rượt tối đa 25 s, mất dấu 6 s là bỏ, canh tủ 4 s là bỏ.
///  - Bỏ cuộc xong thì 'calmTime' giây không bị chọc lại (đang rút lui).
/// </summary>
public class GiantRoach : MonsterBase
{
    private enum State { Crawl, Drop, Chase, FlyWindup, Fly, Rest, Wander, Flipped, Dying }

    [Header("Bò trên bề mặt")]
    [SerializeField] private float crawlSpeed = 1.4f;
    [Tooltip("Mặt bò được (tường, sàn, trần, đồ đạc)")]
    [SerializeField] private LayerMask surfaceMask = 1;

    [Header("Bị chọc")]
    [Tooltip("Bị rọi bấy nhiêu giây: dừng lại + rít nhỏ cảnh báo")]
    [SerializeField] private float warnAt = 0.35f;
    [Tooltip("Bị rọi liên tục bấy nhiêu giây thì nổi điên")]
    [SerializeField] private float lightToProvoke = 1.1f;
    [Tooltip("Sau khi bỏ cuộc, bấy nhiêu giây không bị chọc lại")]
    [SerializeField] private float calmTime = 10f;
    [SerializeField] private LayerMask beamOccluders = 1;

    [Header("Rượt")]
    [SerializeField] private float runSpeed = 6.2f;
    [SerializeField] private float biteRange = 1.3f;
    [SerializeField] private float biteDamage = 15f;
    [SerializeField] private float biteCooldown = 2f;
    [Tooltip("Cắn xong đứng khựng lại bấy nhiêu giây")]
    [SerializeField] private float biteRecover = 1.1f;
    [Tooltip("Không thấy người bị rượt bấy nhiêu giây thì bỏ")]
    [SerializeField] private float loseSightTime = 6f;
    [SerializeField] private float maxChaseTime = 25f;
    [SerializeField] private float hiddenGiveUp = 4f;

    [Header("Bay")]
    [SerializeField] private float flyTriggerDistance = 8f;
    [SerializeField] private float flyWindup = 0.6f;
    [SerializeField] private float flySpeed = 10f;
    [SerializeField] private float flyDuration = 2.6f;
    [SerializeField] private float restTime = 2.5f;

    [Header("Âm thanh")]
    [SerializeField] private AudioSource voice;

    private State state = State.Crawl;
    private bool placed;
    private float stateTime, lit, lastBite = -99f, biteRecoverUntil, lastSeen, pauseUntil, calmUntil;
    private bool warned, flewThisChase, landing;
    private PlayerTarget provoker;

    // Bò bề mặt
    private Vector3 normal = Vector3.up;
    private Vector3[] route;
    private int routeIdx;
    private Vector3 finalGoal;
    private bool hasFinal;
    private float progressTimer, bestGoalDist;
    private int stuckCount;

    private Vector3 vel, landPoint;
    private float floorY;

    [System.NonSerialized] public string flyEnd = "-"; // debug: vì sao lần bay gần nhất kết thúc

    private static AudioClip hissClip, biteClip, dropClip;

    /// <summary>0 = chạy trên sàn, 1 = cánh xoè (bay / sắp bay), 2 = rơi, 3 = đang bò bề mặt (RoachRig + client dùng).</summary>
    public override int NetPose =>
        state == State.Fly || state == State.FlyWindup ? 1 : state == State.Drop || state == State.Flipped || state == State.Dying ? 2 : state == State.Crawl ? 3 : 0;

    public override float ThreatLevel =>
        state == State.Chase || state == State.Fly || state == State.FlyWindup || state == State.Rest ? 1f :
        state == State.Drop ? 0.8f : warned ? 0.4f : 0f;

    /// <summary>Đang rượt thì bám đúng người đã chọc nó (không đổi sang người gần hơn).</summary>
    public override PlayerTarget PreferredTarget() =>
        state != State.Crawl && state != State.Wander && provoker != null && provoker.IsAlive ? provoker : null;

    public Vector3 SurfaceNormal => normal;

    /// <summary>Đang chạy trên sàn bằng NavMesh (không bám tường / trần, không bay, không rơi): cửa mới coi là bị nó chắn.</summary>
    public bool OnFloor => agent != null && agent.enabled;

    protected override void Awake()
    {
        base.Awake();
        if (voice == null)
        {
            voice = gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 1f;
            voice.rolloffMode = AudioRolloffMode.Linear;
            voice.minDistance = 1.5f;
            voice.maxDistance = 22f;
            voice.dopplerLevel = 0f;
        }
        if (hissClip == null) hissClip = ProceduralAudio.Hiss();
        if (biteClip == null) biteClip = ProceduralAudio.Crunch();
        if (dropClip == null) dropClip = ProceduralAudio.Slam();
    }

    public override void Init(LevelGenerator levelGenerator, Transform playerTransform)
    {
        base.Init(levelGenerator, playerTransform);
        PlaceOnCeiling(transform.position);
    }

    protected override void Start()
    {
        base.Start();
        if (!placed) PlaceOnCeiling(transform.position);
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        stateTime += dt;

        if (IsRepelled && (state == State.Fly || state == State.FlyWindup)) Land();
        if (agent.enabled && TickRepel()) return;

        switch (state)
        {
            case State.Crawl: TickCrawl(dt); break;
            case State.Drop: TickDrop(dt); break;
            case State.Chase: TickChase(dt); break;
            case State.FlyWindup: TickFlyWindup(dt); break;
            case State.Fly: TickFly(dt); break;
            case State.Rest: TickRest(dt); break;
            case State.Wander: TickWander(dt); break;
            case State.Flipped: TickFlipped(dt); break;
            case State.Dying: TickDying(dt); break;
        }
    }

    private void Go(State s)
    {
        state = s;
        stateTime = 0f;
        SetStateName(s.ToString());
    }

    private float FloorAt(Vector3 p)
    {
        if (NavMesh.SamplePosition(new Vector3(p.x, p.y - 2f, p.z), out NavMeshHit h, 4f, NavMesh.AllAreas)) return h.position.y;
        return floorY;
    }

    // ================================================================ Bò trên mọi bề mặt

    private void PlaceOnCeiling(Vector3 near)
    {
        placed = true;
        floorY = FloorAt(near + Vector3.up * 2f);
        Vector3 floor = new Vector3(near.x, floorY, near.z);
        if (Physics.Raycast(floor + Vector3.up * 0.4f, Vector3.up, out RaycastHit hit, 6f, surfaceMask, QueryTriggerInteraction.Ignore))
            EnterCrawl(hit.point, hit.normal);
        else
            EnterCrawl(floor, Vector3.up);
    }

    private void EnterCrawl(Vector3 point, Vector3 n)
    {
        if (agent.enabled) agent.enabled = false;
        normal = n.normalized;
        transform.position = point;
        Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, normal);
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.ProjectOnPlane(Vector3.forward, normal);
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.ProjectOnPlane(Vector3.right, normal);
        transform.rotation = Quaternion.LookRotation(fwd.normalized, normal);
        lit = 0f;
        warned = false;
        route = null;
        stuckCount = 0;
        ambushing = ambushPlanned = false;
        leapT = -1f;
        pauseUntil = Time.time + Random.Range(0.3f, 1.5f);
        Go(State.Crawl);
    }

    /// <summary>Chọn chỗ bò tới: 1 phòng ngẫu nhiên (đi theo góc đường NavMesh để qua cửa), đích cuối là 1 điểm
    /// trên tường / trần / sàn của phòng đó (bắn tia ngẫu nhiên, ưu tiên hướng lên).</summary>
    private void PickRoute()
    {
        Vector3 under = new Vector3(transform.position.x, FloorAt(transform.position + normal * 0.3f), transform.position.z);
        route = null;
        hasFinal = false;
        if (!NavMesh.SamplePosition(under, out NavMeshHit start, 3f, NavMesh.AllAreas)) return;

        // Phục kích: bò tới trần ngay trong khung cửa gần người chơi (đạo diễn gợi ý, hoặc thỉnh thoảng tự làm)
        ambushPlanned = false;
        if (stuckCount < 2 && (pendingAmbush || Random.value < AmbushChance) && TryPlanAmbush(out Vector3 ambushFloor, out Vector3 ambushCeil))
        {
            pendingAmbush = false;
            var ap = new NavMeshPath();
            if (NavMesh.CalculatePath(start.position, ambushFloor, NavMesh.AllAreas, ap) && ap.corners.Length >= 2) route = ap.corners;
            else route = new[] { start.position, ambushFloor };
            routeIdx = 1;
            finalGoal = ambushCeil;
            hasFinal = true;
            ambushPlanned = true;
            bestGoalDist = float.PositiveInfinity;
            progressTimer = 0f;
            return;
        }

        Vector3 dest = stuckCount >= 2 || Random.value < 0.4f ? start.position : RandomRoomPoint();
        var p = new NavMeshPath();
        if (NavMesh.CalculatePath(start.position, dest, NavMesh.AllAreas, p) && p.corners.Length >= 2)
        {
            route = p.corners;
            routeIdx = 1;
        }
        else
        {
            route = new[] { start.position, dest };
            routeIdx = 1;
        }

        // Đích cuối: tia từ giữa phòng (cao 1.3 m) bắn ngẫu nhiên, nghiêng lên trên
        Vector3 origin = dest + Vector3.up * 1.3f;
        for (int i = 0; i < 6; i++)
        {
            Vector3 dir = Random.onUnitSphere;
            dir.y = Mathf.Abs(dir.y) * (Random.value < 0.75f ? 1f : -1f);
            if (Physics.Raycast(origin, dir.normalized, out RaycastHit h, 8f, surfaceMask, QueryTriggerInteraction.Ignore))
            {
                finalGoal = h.point;
                hasFinal = true;
                break;
            }
        }
        bestGoalDist = float.PositiveInfinity;
        progressTimer = 0f;
    }

    private Vector3 CurrentGoal(out bool horizontalOnly)
    {
        horizontalOnly = false;
        if (route != null && routeIdx < route.Length)
        {
            // Góc đường đi: chỉ cần tới đúng chỗ theo phương ngang (đang ở trần / tường thì vẫn tính là tới)
            horizontalOnly = true;
            return route[routeIdx];
        }
        return finalGoal;
    }

    private void TickCrawl(float dt)
    {
        // ---- Bị rọi đèn: dừng + cảnh báo, rồi mới nổi điên
        if (Time.time >= calmUntil)
        {
            Vector3 body = transform.position + normal * 0.15f;
            PlayerTarget shiner = null;
            foreach (PlayerTarget t in PlayerTarget.All)
                if (t != null && t.IsAlive && t.IsIlluminating(body, beamOccluders)) { shiner = t; break; }
            lit = shiner != null ? lit + dt : Mathf.Max(0f, lit - dt * 0.6f);
            if (shiner != null && lit >= lightToProvoke) { Provoke(shiner); return; }
            if (lit >= warnAt)
            {
                if (!warned) { warned = true; PlayAction(voice, "Hiss", hissClip, 0.3f); }
                return; // đứng im, râu ngoe nguẩy: người chơi còn kịp quay đèn đi
            }
            if (lit <= 0.01f) warned = false;
        }

        if (ambushing)
        {
            PlayerTarget prey = PreyBelow();
            if (prey != null) { AmbushDrop(prey); return; }
            if (Time.time < ambushUntil) return; // nằm chờ trên trần
            ambushing = false;
            pauseUntil = 0f;
        }

        if (Time.time < pauseUntil) return;
        if (route == null && !hasFinal) { PickRoute(); if (route == null && !hasFinal) { pauseUntil = Time.time + 1f; return; } }

        // Phục kích: tới dưới khung cửa thì bật nhảy thẳng lên trần (không cần tự leo tường tới đúng điểm)
        if (leapT >= 0f) { TickLeap(dt); return; }
        if (ambushPlanned && (route == null || routeIdx >= route.Length)) { StartLeap(); return; }

        Vector3 goal = CurrentGoal(out bool horizontal);
        Vector3 pos = transform.position;
        Vector3 to = goal - pos;
        float dist = horizontal ? new Vector2(to.x, to.z).magnitude : to.magnitude;

        if (dist < (horizontal ? 0.5f : 0.35f))
        {
            if (route != null && routeIdx < route.Length) routeIdx++;
            else
            {
                route = null; hasFinal = false; stuckCount = 0; pauseUntil = Time.time + Random.Range(1.5f, 5f);
                if (ambushPlanned) BeginAmbush();
            }
            bestGoalDist = float.PositiveInfinity;
            progressTimer = 0f;
            return;
        }

        // Phục kích: đã ở trên cao (trần / đầu tường) gần khung cửa là đủ, không cần đúng từng cm
        if (ambushPlanned && (route == null || routeIdx >= route.Length) && NearAmbushSpot(1.3f)) { BeginAmbush(); return; }

        // Kẹt: lâu không lại gần đích hơn -> bỏ góc này / chọn đường khác
        if (dist < bestGoalDist - 0.2f) { bestGoalDist = dist; progressTimer = 0f; }
        else if ((progressTimer += dt) > 4f)
        {
            if (ambushPlanned && NearAmbushSpot(2.5f)) { BeginAmbush(); return; } // kẹt sát chỗ phục kích: nằm chờ tại đây
            stuckCount++;
            if (stuckCount >= 4) { DropToFloor(); return; }
            if (route != null && routeIdx < route.Length - 1) routeIdx++;
            else { route = null; hasFinal = false; }
            bestGoalDist = float.PositiveInfinity;
            progressTimer = 0f;
            return;
        }

        Vector3 dir = Vector3.ProjectOnPlane(to, normal);
        if (horizontal && Mathf.Abs(normal.y) < 0.5f)
        {
            // Trên tường mà đích là góc đường ngang: đi ngang tường, hơi trôi xuống để chui qua cửa
            Vector3 flat = new Vector3(to.x, 0f, to.z);
            dir = Vector3.ProjectOnPlane(flat, normal) + Vector3.ProjectOnPlane(Vector3.down, normal) * 0.6f;
        }
        if (dir.sqrMagnitude < 0.0001f) dir = Vector3.ProjectOnPlane(transform.forward, normal);
        dir.Normalize();

        // Quay dần về hướng đi rồi mới bò (không trượt ngang)
        Quaternion want = Quaternion.LookRotation(dir, normal);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, want, 260f * dt);
        Vector3 move = Vector3.ProjectOnPlane(transform.forward, normal).normalized;
        float step = crawlSpeed * dt * Mathf.Clamp01(Vector3.Dot(move, dir) * 1.5f);
        if (step <= 0f) return;

        CrawlStep(move, step);
    }

    /// <summary>Bò 1 bước theo 'move' trên mặt có pháp tuyến 'normal'; tự leo lên mặt chắn phía trước, vòng qua mép.</summary>
    private void CrawlStep(Vector3 move, float step)
    {
        Vector3 pos = transform.position;
        Vector3 lift = normal * 0.12f;

        // 1) Mặt chắn phía trước (tường khi đang ở sàn, trần khi đang leo tường...) -> chuyển sang mặt đó
        if (Physics.Raycast(pos + lift, move, out RaycastHit ahead, 0.35f + step, surfaceMask, QueryTriggerInteraction.Ignore)
            && Vector3.Angle(ahead.normal, normal) > 30f)
        {
            SetSurface(ahead.point, ahead.normal);
            return;
        }

        pos += move * step;

        // 2) Bám mặt bên dưới
        if (Physics.Raycast(pos + normal * 0.25f, -normal, out RaycastHit below, 0.5f, surfaceMask, QueryTriggerInteraction.Ignore))
        {
            Vector3 n = Vector3.Slerp(normal, below.normal, 0.5f).normalized;
            normal = n;
            transform.position = below.point;
            transform.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(transform.forward, normal).normalized, normal);
            return;
        }

        // 3) Hết mặt (mép tường, mép bàn) -> vòng qua cạnh xuống mặt bên kia
        Vector3 under = pos - normal * 0.2f;
        if (Physics.Raycast(under, -move, out RaycastHit wrap, 0.6f, surfaceMask, QueryTriggerInteraction.Ignore))
        {
            SetSurface(wrap.point, wrap.normal);
            return;
        }

        // 4) Không bám được gì: rơi xuống sàn (không nổi điên)
        DropToFloor();
    }

    private void SetSurface(Vector3 point, Vector3 n)
    {
        Vector3 oldN = normal;
        normal = n.normalized;
        transform.position = point;
        // Hướng mới: hướng cũ "bẻ" qua cạnh (đang bò về phía tường -> giờ bò lên tường)
        Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, normal);
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.ProjectOnPlane(oldN, normal);
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.ProjectOnPlane(Vector3.up, normal);
        transform.rotation = Quaternion.LookRotation(fwd.normalized, normal);
    }

    private void DropToFloor()
    {
        vel = normal * 1.2f;
        floorY = FloorAt(transform.position);
        provoker = null;
        Go(State.Drop);
        stateTime = 1f; // không khựng rít
    }

    /// <summary>(Host / chơi đơn) Bị chọc: chiếu đèn, bấm [E].</summary>
    public void Provoke(PlayerTarget who)
    {
        if (who == null || !who.IsAlive || Time.time < calmUntil) return;
        if (state == State.Crawl)
        {
            provoker = who;
            SetTarget(who);
            PlayAction(voice, "Hiss", hissClip, 1f);
            floorY = FloorAt(transform.position);
            // Nhảy bật khỏi bề mặt về phía người chơi
            Vector3 toward = (who.EyePosition - transform.position).normalized;
            vel = normal * 2.5f + toward * 2f;
            Go(State.Drop);
        }
        else if (state == State.Wander)
        {
            provoker = who;
            SetTarget(who);
            StartChase();
        }
    }

    private void TickDrop(float dt)
    {
        if (stateTime < 0.4f) return; // rít lên một nhịp rồi mới buông
        vel += Physics.gravity * dt;
        Vector3 pos = transform.position + vel * dt;

        // Đâm tường khi đang rơi: trượt dọc tường
        if (Physics.Raycast(transform.position, vel.normalized, out RaycastHit h, vel.magnitude * dt + 0.2f, surfaceMask, QueryTriggerInteraction.Ignore)
            && h.normal.y < 0.5f)
        {
            pos = transform.position + Vector3.ProjectOnPlane(vel * dt, h.normal);
            vel = Vector3.ProjectOnPlane(vel, h.normal);
        }

        Vector3 fwd = player != null && provoker != null ? player.position - pos : transform.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(fwd.normalized, Vector3.up), dt * 10f);

        if (pos.y <= floorY)
        {
            pos.y = floorY;
            transform.SetPositionAndRotation(pos, Quaternion.LookRotation(fwd.normalized, Vector3.up));
            normal = Vector3.up;
            PlayAction(voice, "Drop", dropClip, 0.8f);
            NoiseSystem.Emit(pos, 8f, NoiseType.Landing, gameObject);
            if (provoker != null && provoker.IsAlive) StartChase();
            else StartWander();
            return;
        }
        transform.position = pos;
    }

    // ================================================================ Rượt

    private bool EnableAgentHere()
    {
        if (!NavMesh.SamplePosition(transform.position, out NavMeshHit h, 3f, NavMesh.AllAreas)) return false;
        agent.enabled = true;
        agent.Warp(h.position);
        normal = Vector3.up;
        Vector3 f = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (f.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(f.normalized, Vector3.up);
        return true;
    }

    private void StartChase()
    {
        if (!agent.enabled && !EnableAgentHere()) { PlaceOnCeiling(transform.position); return; }
        agent.speed = runSpeed;
        lastSeen = Time.time;
        lastSeenPos = player != null ? player.position : transform.position;
        searchLeft = -1;
        MarkSeen(target);
        ambushing = ambushPlanned = false;
        leapT = -1f;
        flewThisChase = false;
        chaseTime = 0f;
        ResetHiddenWatch();
        Go(State.Chase);
    }

    private float chaseTime;

    private bool CanSeeTarget()
    {
        if (target == null) return false;
        Vector3 eye = transform.position + Vector3.up * 0.4f;
        return !Physics.Linecast(eye, target.EyePosition, occlusionMask, QueryTriggerInteraction.Ignore);
    }

    private void TickChase(float dt)
    {
        chaseTime += dt;
        if (!PlayerAlive || PlayerSafe || chaseTime > maxChaseTime) { GiveUp(); return; }
        agent.speed = runSpeed;

        if (TargetHidden)
        {
            if (GaveUpOnHidden || WatchHiddenTarget(dt, hiddenGiveUp)) { GiveUpOnHidden(); GiveUp(); return; }
            MoveTo(TargetSpot.ExitPosition);
            return;
        }

        // Tầm nhìn theo tư thế: người ngồi khuất sau đồ đạc thì gián mất dấu nhanh hơn (cần nhìn 2,5 s mới thấy lại)
        bool sees = Sees(target, dt, 18f, 170f);
        if (sees) { lastSeen = Time.time; lastSeenPos = player.position; searchLeft = -1; }
        float unseen = Time.time - lastSeen;
        if (unseen > loseSightTime + SearchExtraTime) { GiveUp(); return; }

        if (Time.time < biteRecoverUntil) { Stop(); return; } // cắn xong lùi lại một nhịp: người chơi có cơ hội chạy
        if (unseen <= ChaseMomentum) MoveTo(player.position); // vừa khuất góc: lao theo đà
        else
        {
            // Mất dấu: tới chỗ thấy lần cuối rồi lục các góc khuất quanh đó (không còn "biết" vị trí thật)
            if (searchLeft < 0) { searchLeft = 2; MoveTo(lastSeenPos); }
            else if (HasArrived(0.6f))
            {
                if (searchLeft == 0) { GiveUp(); return; }
                searchLeft--;
                MoveTo(SearchPointNear(lastSeenPos, 6f));
            }
            return;
        }
        float d = DistanceToPlayer;
        if (d <= biteRange) { FaceTowards(player.position, 720f); TryBite(); }
        else if (sees && !flewThisChase && d >= flyTriggerDistance) StartFlyWindup();
    }

    protected override float EyeHeight => 0.4f;

    /// <summary>Xuất hiện lại chỗ khác: bám lên trần ở đó, bình tĩnh như mới.</summary>
    protected override void OnRelocated(Vector3 floorPoint)
    {
        provoker = null;
        if (agent.enabled) agent.enabled = false;
        PlaceOnCeiling(floorPoint);
    }

    // ================================================================ AI nâng cấp: phục kích + lục tìm

    private const float AmbushChance = 0.25f;
    private const float AmbushWait = 40f;
    private const float AmbushTriggerRadius = 1.5f;
    private const float ChaseMomentum = 1.5f;
    private const float SearchExtraTime = 8f;

    private bool pendingAmbush, ambushPlanned, ambushing;
    private float ambushUntil;
    private Vector3 lastSeenPos;
    private int searchLeft = -1;

    /// <summary>Đang nằm chờ trên trần khung cửa (debug / kiểm thử).</summary>
    public bool IsAmbushing => ambushing;
    public bool AmbushPlanned => ambushPlanned;

    /// <summary>Đạo diễn gợi ý: lần chọn đường kế tiếp là đi phục kích gần người chơi.</summary>
    protected override void OnNudged(Vector3 area)
    {
        TakeNudge(out _);
        pendingAmbush = true;
        if (state == State.Crawl && !ambushing && !warned) { route = null; hasFinal = false; pauseUntil = 0f; }
    }

    /// <summary>Khung cửa gần người chơi nhất (cách 4..14 m, ngoài phòng an toàn): điểm sàn để bò tới + điểm trần để nằm chờ.</summary>
    private bool TryPlanAmbush(out Vector3 floor, out Vector3 ceiling)
    {
        floor = ceiling = default;
        PlayerTarget prey = PlayerTarget.Nearest(transform.position, true, true);
        if (prey == null || level == null) return false;

        float best = float.PositiveInfinity;
        Doorway pick = null;
        foreach (RoomModule room in level.Rooms)
        {
            if (room == null || IsSealedRoom(room)) continue;
            foreach (Doorway d in room.Doorways)
            {
                if (d == null || !d.IsConnected || d.Blocked) continue;
                Vector3 dp = d.transform.position;
                if (SafeRoom.Contains(dp)) continue;
                float dist = Vector3.Distance(new Vector3(dp.x, 0f, dp.z), new Vector3(prey.Position.x, 0f, prey.Position.z));
                if (dist < 4f || dist > 14f) continue;
                float score = Mathf.Abs(dist - 7f) + Random.Range(0f, 2f);
                if (score < best) { best = score; pick = d; }
            }
        }
        if (pick == null) return false;

        Vector3 inside = pick.transform.position - pick.Outward * 0.7f;
        if (!NavMesh.SamplePosition(inside, out NavMeshHit h, 1.5f, NavMesh.AllAreas)) return false;
        if (!Physics.Raycast(h.position + Vector3.up * 0.4f, Vector3.up, out RaycastHit c, 5f, surfaceMask, QueryTriggerInteraction.Ignore)) return false;
        floor = h.position;
        ceiling = c.point;
        ambushNormal = c.normal;
        return true;
    }

    private Vector3 ambushNormal = Vector3.down, leapFrom;
    private float leapT = -1f;
    private const float LeapTime = 0.6f;

    private void StartLeap()
    {
        leapFrom = transform.position;
        leapT = 0f;
        PlayAction(voice, "Skitter", null, 0.25f);
    }

    private void TickLeap(float dt)
    {
        leapT += dt / LeapTime;
        float k = Mathf.Clamp01(leapT);
        Vector3 p = Vector3.Lerp(leapFrom, finalGoal, Mathf.SmoothStep(0f, 1f, k));
        transform.position = p;
        Vector3 fwd = Vector3.ProjectOnPlane(transform.forward, ambushNormal);
        if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.ProjectOnPlane(Vector3.forward, ambushNormal);
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(fwd.normalized, Vector3.Slerp(Vector3.up, ambushNormal, k)), k);
        if (leapT < 1f) return;
        leapT = -1f;
        SetSurface(finalGoal, ambushNormal);
        BeginAmbush();
    }

    private bool NearAmbushSpot(float flatRadius)
    {
        Vector3 pos = transform.position;
        Vector3 f = finalGoal - pos;
        f.y = 0f;
        return f.magnitude <= flatRadius && pos.y - FloorAt(pos) >= 1.5f;
    }

    private void BeginAmbush()
    {
        ambushPlanned = false;
        ambushing = true;
        ambushUntil = Time.time + AmbushWait;
        route = null;
        hasFinal = false;
        stuckCount = 0;
        if (logStateChanges) Debug.Log("[GiantRoach] nằm phục kích trên cao cạnh khung cửa", this);
    }

    /// <summary>Người chơi đang đi ngay bên dưới (không trốn tủ, không trong phòng an toàn).</summary>
    private PlayerTarget PreyBelow()
    {
        if (Time.time < calmUntil) return null;
        foreach (PlayerTarget t in PlayerTarget.All)
        {
            if (t == null || !t.IsAlive || t.IsHidden || t.InSafeRoom) continue;
            Vector3 d = t.Position - transform.position;
            if (d.y > 0.2f) continue;
            if (new Vector2(d.x, d.z).magnitude <= AmbushTriggerRadius) return t;
        }
        return null;
    }

    /// <summary>Rơi thẳng xuống người đi bên dưới (rít ngắn hơn bị chọc đèn: 0.15 giây).</summary>
    private void AmbushDrop(PlayerTarget who)
    {
        ambushing = false;
        provoker = who;
        SetTarget(who);
        PlayAction(voice, "Hiss", hissClip, 1f);
        floorY = FloorAt(transform.position);
        Vector3 toward = who.EyePosition - transform.position;
        toward.y = 0f;
        vel = normal * 0.4f + toward.normalized * 1.5f;
        Go(State.Drop);
        stateTime = 0.25f;
        Debug.Log($"[GiantRoach] phục kích: rơi xuống người đi qua cửa", this);
    }

    private void TryBite()
    {
        if (Time.time - lastBite < biteCooldown) return;
        if (!ClearPathToTarget(0.3f)) return; // không cắn xuyên tường
        lastBite = Time.time;
        biteRecoverUntil = Time.time + biteRecover;
        PlayAction(voice, "Bite", biteClip, 1f);
        HurtPlayer(biteDamage, "Chewed up by the Giant Roach");
    }

    // ================================================================ Bay

    private void StartFlyWindup()
    {
        flewThisChase = true;
        Stop();
        Go(State.FlyWindup); // đứng khựng, xoè cánh, vo ve: báo trước
    }

    private void TickFlyWindup(float dt)
    {
        if (player != null) FaceTowards(player.position, 540f);
        if (stateTime < flyWindup) return;
        if (agent.enabled) agent.enabled = false;
        transform.position += Vector3.up * 0.4f;
        vel = transform.forward * 3f + Vector3.up * 3f;
        flyEnd = "time";
        Go(State.Fly);
    }

    private void TickFly(float dt)
    {
        if (!PlayerAlive || target == null) { Land(); return; }
        Vector3 pos = transform.position;
        Vector3 aim = target.EyePosition - Vector3.up * 0.5f;
        Vector3 to = aim - pos;
        if (to.magnitude < 0.9f) { flyEnd = "reached"; TryBite(); Land(); return; }

        Vector3 want = to.normalized * flySpeed;
        vel = Vector3.MoveTowards(vel, want, 25f * dt);
        Vector3 step = vel * dt;

        // Đâm vào tường / đồ đạc (sàn, trần thì bỏ qua: độ cao đã kẹp bên dưới)
        if (stateTime > 0.25f &&
            Physics.SphereCast(pos, 0.2f, vel.normalized, out RaycastHit hit, step.magnitude + 0.15f, occlusionMask, QueryTriggerInteraction.Ignore) &&
            Mathf.Abs(hit.normal.y) < 0.6f && !hit.collider.transform.IsChildOf(transform))
        { flyEnd = "hit " + hit.collider.name; Land(); return; }

        pos += step;
        float fy = FloorAt(pos);
        float ceil = fy + 2.6f;
        if (Physics.Raycast(new Vector3(pos.x, fy + 0.4f, pos.z), Vector3.up, out RaycastHit c, 6f, occlusionMask, QueryTriggerInteraction.Ignore)) ceil = c.point.y;
        pos.y = Mathf.Clamp(pos.y, fy + 0.4f, ceil - 0.35f);
        transform.position = pos;
        if (vel.sqrMagnitude > 0.1f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(vel.normalized, Vector3.up), dt * 8f);

        if (stateTime >= flyDuration) Land();
    }

    private void Land()
    {
        if (!NavMesh.SamplePosition(transform.position, out NavMeshHit h, 4f, NavMesh.AllAreas))
        { PlaceOnCeiling(transform.position); return; }
        if (agent.enabled) { agent.ResetPath(); landing = false; }
        else { landPoint = h.position; landing = true; }
        Go(State.Rest);
    }

    private void TickRest(float dt)
    {
        if (landing)
        {
            Vector3 f = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
            if (f.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(f.normalized, Vector3.up), dt * 10f);
            transform.position = Vector3.MoveTowards(transform.position, landPoint, 7f * dt);
            if ((transform.position - landPoint).sqrMagnitude < 0.0004f)
            {
                landing = false;
                stateTime = 0f;
                if (!EnableAgentHere()) { PlaceOnCeiling(transform.position); return; }
                agent.ResetPath();
            }
            return;
        }
        if (stateTime >= restTime)
        {
            agent.speed = runSpeed;
            lastSeen = Time.time;
            Go(State.Chase); // nghỉ mệt xong rượt tiếp (không bay lại trong cuộc rượt này)
        }
    }

    // ================================================================ Bỏ cuộc -> bò lên tường / trần

    private void GiveUp()
    {
        provoker = null;
        calmUntil = Time.time + calmTime;
        StartWander();
    }

    private void StartWander()
    {
        chaseTime = 0f;
        if (!agent.enabled && !EnableAgentHere()) { PlaceOnCeiling(transform.position); return; }
        agent.speed = 3f;
        MoveTo(RandomPointAwayFrom(player != null ? player.position : transform.position, 6f));
        Go(State.Wander);
    }

    private void TickWander(float dt)
    {
        if (stateTime > 10f || HasArrived(0.4f))
        {
            // Tắt NavMesh, bắt đầu bò bề mặt từ sàn: tự tìm tường gần nhất mà leo lên
            Vector3 p = transform.position;
            agent.enabled = false;
            EnterCrawl(p, Vector3.up);
            pauseUntil = 0f;
        }
    }

    protected override void OnRepelled(RepelKind kind, Vector3 from, float duration)
    {
        if (state == State.Fly || state == State.FlyWindup) Land();
    }

    // ================================================================ Bình xịt côn trùng (khắc chế)
    // Xịt trúng tích "liều": đủ 'sprayKnockdown' giây -> rơi khỏi tường / trần, NGỬA BỤNG giãy 'flippedTime' giây,
    // rồi bỏ chạy + bình tĩnh lâu. Tổng liều đủ 'sprayLethal' giây -> co quắp rồi chết hẳn.

    [Header("Bình xịt côn trùng")]
    [SerializeField] private float sprayKnockdown = 0.5f;
    [SerializeField] private float flippedTime = 4f;
    [SerializeField] private float sprayLethal = 3.5f;
    [SerializeField] private float sprayCalmTime = 25f;

    private float sprayDose, sprayTotal, lastSprayed = -99f;

    public override Vector3 RepelCenter => transform.position + normal * 0.2f;

    /// <summary>Tổng liều đã trúng / liều gây chết (debug).</summary>
    public float SprayProgress => sprayTotal / sprayLethal;

    protected override bool OnSprayed(Vector3 from, float dose)
    {
        if (state == State.Dying) return false;
        if (Time.time - lastSprayed > 1.5f) sprayDose = 0f; // ngắt quãng lâu: liều hạ gục tính lại
        lastSprayed = Time.time;
        sprayDose += dose;
        sprayTotal += dose;

        if (sprayTotal >= sprayLethal) { StartDying(); return true; }
        if (state == State.Flipped) return true; // đang ngửa bụng: xịt tiếp chỉ cộng liều
        if (sprayDose >= sprayKnockdown) { Knockdown(); return true; }

        // Mới dính chút: khựng lại, rít (đang bò thì đứng im)
        if (state == State.Crawl) pauseUntil = Time.time + 0.6f;
        return true;
    }

    private bool grounded;

    /// <summary>Rơi từ tường / trần xuống sàn (không xuyên tường); chạm sàn thì hết đà, nằm yên tại chỗ.</summary>
    private Vector3 FallToFloor(float dt)
    {
        Vector3 pos = transform.position;
        if (grounded) return pos;
        vel += Physics.gravity * dt;
        Vector3 step = vel * dt;
        if (Physics.Raycast(pos, step.normalized, out RaycastHit h, step.magnitude + 0.2f, surfaceMask, QueryTriggerInteraction.Ignore)
            && h.normal.y < 0.5f)
        {
            step = Vector3.ProjectOnPlane(step, h.normal);
            vel = Vector3.ProjectOnPlane(vel, h.normal);
        }
        pos += step;
        if (pos.y <= floorY + 0.02f)
        {
            pos.y = floorY;
            vel = Vector3.zero;
            grounded = true;
        }
        transform.position = pos;
        return pos;
    }

    private void Knockdown()
    {
        grounded = false;
        sprayDose = 0f;
        provoker = null;
        calmUntil = Time.time + sprayCalmTime;
        if (agent.enabled) agent.enabled = false;
        floorY = FloorAt(transform.position + normal * 0.3f);
        vel = normal * 1f;
        PlayAction(voice, "Hiss", hissClip, 0.9f);
        Go(State.Flipped);
    }

    private void TickFlipped(float dt)
    {
        Vector3 pos = FallToFloor(dt);
        normal = Vector3.up;
        // Ngửa bụng, xoay vòng giãy giụa
        Vector3 f = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (f.sqrMagnitude < 0.01f) f = Vector3.forward;
        f = Quaternion.AngleAxis(Mathf.Sin(Time.time * 7f) * 140f * dt, Vector3.up) * f;
        Quaternion belly = Quaternion.LookRotation(f.normalized, Vector3.down);
        transform.rotation = Quaternion.Slerp(transform.rotation, belly, dt * 10f);
        if (grounded)
            transform.position = new Vector3(pos.x, floorY + 0.28f * Mathf.Clamp01(stateTime * 4f), pos.z);

        if (stateTime >= flippedTime)
        {
            transform.position = new Vector3(pos.x, floorY, pos.z);
            transform.rotation = Quaternion.LookRotation(f.normalized, Vector3.up);
            StartWander(); // lật lại được thì chạy trốn, rồi leo lên tường (vẫn đang bình tĩnh)
        }
    }

    private void StartDying()
    {
        grounded = state == State.Flipped && grounded; // đang nằm ngửa dưới sàn thì khỏi rơi lại
        if (agent.enabled) agent.enabled = false;
        provoker = null;
        floorY = FloorAt(transform.position + normal * 0.3f);
        vel = normal * 0.5f;
        PlayAction(voice, "Hiss", hissClip, 1f);
        Go(State.Dying);
    }

    private void TickDying(float dt)
    {
        Vector3 pos = FallToFloor(dt);
        Vector3 f = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
        if (f.sqrMagnitude < 0.01f) f = Vector3.forward;
        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(f.normalized, Vector3.down), dt * 8f);
        if (grounded) transform.position = new Vector3(pos.x, floorY + 0.28f, pos.z);
        // Giãy chậm dần rồi nằm im, co nhỏ lại và biến mất
        if (stateTime > 3f)
        {
            float k = Mathf.Clamp01((stateTime - 3f) / 1.5f);
            transform.localScale = Vector3.one * Mathf.Lerp(1f, 0.6f, k);
            if (k >= 1f) Destroy(gameObject);
        }
    }
}

