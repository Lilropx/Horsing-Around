using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// CÁ MẬP DƯỚI SÀN (Land Shark): bơi xuyên dưới sàn nhà như dưới nước.
///  Roam   Lặn sâu, đi lang thang khắp nhà. Thỉnh thoảng vây lưng nhô lên rồi lặn mất. Nghe tiếng chân mạnh
///         (chạy, nhảy, đồ rơi) thì bơi tới chỗ đó dò (vây nhô lên) - nhưng KHÔNG trồi lên nếu không có máu.
///  Track  Người chơi bị thương và đang chảy máu (BloodTrail): đánh hơi vệt máu, bơi theo TỪNG GIỌT theo thứ tự,
///         vây lưng rẽ sàn, mảnh gỗ văng lên, tiếng ầm ì.
///  Chase  Tới gần người chơi đang chảy máu: trồi nửa người lên khỏi sàn, lao theo.
///  Bite   Cắn (sát thương lớn, KHÔNG chết ngay trừ khi máu đã thấp) -> càng chảy máu thêm.
///  Dive   Lặn xuống, bơi ra xa một lúc rồi quay lại lần theo vệt máu.
/// Không vào được phòng an toàn. Trốn trong tủ thì nó lượn quanh rồi lặn đi.
/// Animator (tuỳ chọn, cho model Blender): float "Speed", bool "Surfaced", trigger "Bite", trigger "Breach".
/// </summary>
public class FloorShark : MonsterBase
{
    private enum State { Roam, Track, Chase, Bite, Dive }

    [Header("Tốc độ")]
    [SerializeField] private float roamSpeed = 2.2f;
    [SerializeField] private float trackSpeed = 3.8f;
    [SerializeField] private float chaseSpeed = 6f;

    [Header("Săn")]
    [Tooltip("Ngửi thấy giọt máu trong bán kính này (m)")]
    [SerializeField] private float smellRange = 35f;
    [Tooltip("Vệt máu cũ hơn bấy nhiêu giây thì coi như nguội")]
    [SerializeField] private float trailColdTime = 25f;
    [Tooltip("Người chơi đang chảy máu trong bán kính này thì trồi lên đuổi")]
    [SerializeField] private float surfaceDistance = 6f;
    [SerializeField] private float biteDistance = 1.7f;
    [SerializeField] private float biteDamage = 34f;
    [SerializeField] private float biteWindup = 0.35f;
    [SerializeField] private float diveTime = 3f;
    [Tooltip("Sau mỗi cú cắn: bao lâu nó chỉ được thò vây bám theo, không được trồi lên cắn tiếp (cho người chơi chạy)")]
    [SerializeField] private float resurfaceCooldown = 8f;
    [Tooltip("Đuổi quá lâu mà không cắn được thì lặn")]
    [SerializeField] private float maxChaseTime = 12f;
    [Tooltip("Tiếng động mạnh hơn mức này (bán kính tiếng) thì bơi tới dò")]
    [SerializeField] private float noiseInterest = 6f;

    [Header("Độ sâu của model (local Y)")]
    [SerializeField] private Transform model;
    [SerializeField] private float hiddenDepth = -1.7f;
    [SerializeField] private float finDepth = -1.05f;
    [SerializeField] private float surfacedDepth = -0.3f;
    [SerializeField] private float biteDepth = 0f;
    [SerializeField] private float depthSpeed = 3f;
    [Tooltip("Bơi dưới sàn: chui qua tường / khu bị chặn (kể cả phòng an toàn) xa tối đa bao nhiêu mét")]
    [SerializeField] private float maxTunnelLength = 7f;

    [Header("Hiệu ứng / âm thanh")]
    [SerializeField] private Animator animator;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip biteClip;
    [SerializeField] private AudioClip breachClip;

    public Transform Model => model;
    public bool Surfaced => state == State.Chase || state == State.Bite;

    /// <summary>Chỉ đánh được khi trồi lên (đang lao / đớp); lặn dưới sàn thì búa chỉ gõ vào ván.</summary>
    public override bool CanBeHit => Surfaced;

    public override float ThreatLevel => state switch
    {
        State.Chase => 1f,
        State.Bite => 1f,
        State.Track => 0.55f,
        _ => 0f,
    };

    private State state;
    private float timer;
    private float nextSurfaceTime;
    private float depth;
    private float targetDepth;
    private float trailCursor;     // thời điểm của giọt máu cuối cùng đã tới
    private Vector3? noiseTarget;
    private float finPeekTimer;
    private bool biteDone;
    private ParticleSystem debris;
    private AudioSource rumble;
    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int SurfacedHash = Animator.StringToHash("Surfaced");
    private static readonly int BiteHash = Animator.StringToHash("Bite");
    private static readonly int BreachHash = Animator.StringToHash("Breach");

    protected override void Awake()
    {
        base.Awake();
        depth = targetDepth = hiddenDepth;
        ApplyDepth();
        BuildFx();
    }

    protected override void Start()
    {
        base.Start();
        // Bơi dưới sàn: không né (và không bị kẹt bởi) quái khác đứng trên mặt đất
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
        wantedGoal = transform.position; // chưa có đích: không để TryTunnel chui tường về gốc toạ độ (0,0,0)
        EnterRoam();
    }

    public override void OnDormant()
    {
        depth = targetDepth = hiddenDepth; // ngủ = lặn sâu, không thấy gì
        ApplyDepth();
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (!PlayerAlive) { targetDepth = hiddenDepth; Stop(); UpdateVisuals(dt); return; }
        if (TickRepel()) { targetDepth = hiddenDepth; UpdateVisuals(dt); return; } // trúng đồ chống quái: lặn xuống

        if (state != State.Bite) TryTunnel(dt);

        switch (state)
        {
            case State.Roam: UpdateRoam(dt); break;
            case State.Track: UpdateTrack(dt); break;
            case State.Chase: UpdateChase(dt); break;
            case State.Bite: UpdateBite(dt); break;
            case State.Dive: UpdateDive(dt); break;
        }
        UpdateVisuals(dt);
    }

    // ================================================================ Trạng thái

    private void EnterRoam()
    {
        state = State.Roam;
        SetStateName("Roam");
        agent.speed = roamSpeed;
        targetDepth = hiddenDepth;
        timer = 0f;
        noiseTarget = null;
    }

    private void UpdateRoam(float dt)
    {
        if (HasFreshTrailNearby() && !GaveUpOnHidden) { EnterTrack(); return; }

        // Dò theo tiếng động: vây nhô lên
        if (noiseTarget.HasValue)
        {
            targetDepth = finDepth;
            agent.speed = trackSpeed * 0.8f;
            if (HasArrived(0.8f)) noiseTarget = null;
            return;
        }

        agent.speed = roamSpeed;
        timer -= dt;
        if (timer <= 0f || HasArrived())
        {
            timer = Random.Range(6f, 12f);
            Follow(RandomRoomPoint(), force: true);
        }

        // Thỉnh thoảng vây lưng lướt qua cho người chơi thấy
        finPeekTimer -= dt;
        if (finPeekTimer <= 0f)
        {
            finPeekTimer = Random.Range(8f, 18f);
            targetDepth = Random.value < 0.4f ? finDepth : hiddenDepth;
        }
    }

    private void EnterTrack()
    {
        state = State.Track;
        SetStateName("Track");
        agent.speed = trackSpeed;
        targetDepth = finDepth;
        noiseTarget = null;
        // Bắt đầu từ giọt gần nhất (không bơi ngược về giọt đầu tiên ở tận đâu)
        trailCursor = NearestDropTime() - 0.01f;
    }

    private void UpdateTrack(float dt)
    {
        // Người bị lần theo trốn trong tủ: lượn dưới sàn quanh tủ một lúc rồi bỏ đi
        if (TargetHidden)
        {
            if (WatchHiddenTarget(dt, 10f)) { GiveUpOnHidden(25f); EnterRoam(); return; }
        }
        else ResetHiddenWatch();
        targetDepth = finDepth;
        agent.speed = trackSpeed;

        if (Time.time >= nextSurfaceTime && PlayerBleeding && !TargetHidden && !PlayerSafe && DistanceToPlayer <= surfaceDistance && CanReachPlayer())
        {
            EnterChase();
            return;
        }

        // Giọt máu kế tiếp theo thứ tự thời gian
        if (!NextDrop(out BloodTrail.Drop next))
        {
            if (!PlayerBleeding) { EnterRoam(); return; }
            // Hết giọt nhưng người chơi vẫn chảy máu: đánh hơi thẳng về phía người chơi
            if (player != null) Follow(player.position);
            return;
        }

        Follow(next.position, 1.5f);
        Vector3 d = next.position - transform.position;
        d.y = 0f;
        if (d.magnitude < 1.2f) trailCursor = next.time;
    }

    private void EnterChase()
    {
        state = State.Chase;
        SetStateName("Chase");
        timer = maxChaseTime;
        agent.speed = chaseSpeed;
        targetDepth = surfacedDepth;
        Play("Breach", breachClip);
        if (animator != null) animator.SetTrigger(BreachHash);
        if (debris != null) debris.Emit(40); // phá sàn trồi lên
    }

    private void UpdateChase(float dt)
    {
        timer -= dt;
        targetDepth = surfacedDepth;
        if (PlayerSafe || TargetHidden || timer <= 0f || (!PlayerBleeding && DistanceToPlayer > surfaceDistance * 1.5f))
        {
            EnterDive();
            return;
        }

        agent.speed = chaseSpeed;
        if (player != null) Follow(player.position);
        if (DistanceToPlayer <= biteDistance)
        {
            state = State.Bite;
            SetStateName("Bite");
            // Có Animator: cú cắn trúng do Animation Event "OnBiteHit" (frame 10 của clip Bite) quyết định,
            // timer chỉ là dự phòng nếu event không tới (clip bị ngắt, Animator bị cull...)
            timer = animator != null && animator.runtimeAnimatorController != null ? biteWindup + 0.5f : biteWindup;
            biteDone = false;
            Stop();
            if (animator != null) animator.SetTrigger(BiteHash);
        }
    }

    private void UpdateBite(float dt)
    {
        if (player != null) FaceTowards(player.position, 720f);
        targetDepth = biteDepth;
        timer -= dt;
        if (!biteDone && timer <= 0f) BiteHit();
        else if (biteDone && timer <= 0f) EnterDive();
    }

    /// <summary>Animation Event của clip Bite (qua FloorSharkAnimEvents): khoảnh khắc hàm sập xuống.</summary>
    public void OnBiteHit()
    {
        if (state == State.Bite && !biteDone) BiteHit();
    }

    private void BiteHit()
    {
        biteDone = true;
        Play("Bite", biteClip);
        if (debris != null) debris.Emit(25);
        if (DistanceToPlayer <= biteDistance + 0.8f && ClearPathToTarget(0.4f)) // không cắn xuyên tường
            HurtPlayer(biteDamage, "Dragged under the floorboards by the Land Shark");
        timer = 0.35f; // phần còn lại của clip (lắc đầu) rồi lặn
    }

    protected override void OnRepelled(RepelKind kind, Vector3 from, float duration)
    {
        if (state != State.Dive) EnterDive();
    }

    private void EnterDive()
    {
        state = State.Dive;
        SetStateName("Dive");
        timer = diveTime;
        nextSurfaceTime = Time.time + resurfaceCooldown; // lặn rồi thì phải chờ mới trồi lên lại được
        targetDepth = hiddenDepth;
        agent.speed = trackSpeed;
        if (player != null) Follow(RandomPointAwayFrom(player.position, 7f), force: true);
    }

    private void UpdateDive(float dt)
    {
        timer -= dt;
        targetDepth = hiddenDepth;
        if (timer > 0f) return;
        if (HasFreshTrailNearby() && !GaveUpOnHidden) EnterTrack();
        else EnterRoam();
    }

    // ================================================================ Vệt máu

    private bool PlayerBleeding => target != null && target.IsBleeding;
    /// <summary>Chỉ lần theo vệt máu của người đang bị nhắm (co-op: mỗi người một vệt).</summary>
    private ulong TrailOwner => target != null ? target.ClientId : 0UL;

    /// <summary>Co-op: ưu tiên người đang chảy máu gần nhất trong tầm đánh hơi.</summary>
    public override PlayerTarget PreferredTarget()
    {
        PlayerTarget best = null;
        float bestD = smellRange * smellRange;
        foreach (PlayerTarget t in PlayerTarget.All)
        {
            if (t == null || !t.IsAlive || !t.IsBleeding) continue;
            float d = (t.Position - transform.position).sqrMagnitude;
            if (d < bestD) { bestD = d; best = t; }
        }
        return best;
    }

    private bool HasFreshTrailNearby()
    {
        var drops = BloodTrail.Drops;
        if (drops.Count == 0) return false;
        float now = Time.time;
        for (int i = drops.Count - 1; i >= 0; i--)
        {
            if (now - drops[i].time > trailColdTime) break;
            if (drops[i].owner != TrailOwner) continue;
            if ((drops[i].position - transform.position).sqrMagnitude <= smellRange * smellRange) return true;
        }
        return false;
    }

    private float NearestDropTime()
    {
        float best = float.PositiveInfinity, t = 0f;
        foreach (BloodTrail.Drop d in BloodTrail.Drops)
        {
            if (Time.time - d.time > trailColdTime) continue;
            if (d.owner != TrailOwner) continue;
            float s = (d.position - transform.position).sqrMagnitude;
            if (s < best) { best = s; t = d.time; }
        }
        return t;
    }

    private bool NextDrop(out BloodTrail.Drop drop)
    {
        foreach (BloodTrail.Drop d in BloodTrail.Drops)
        {
            if (d.time <= trailCursor || Time.time - d.time > trailColdTime) continue;
            if (d.owner != TrailOwner) continue;
            drop = d;
            return true;
        }
        drop = default;
        return false;
    }

    private bool CanReachPlayer()
    {
        if (player == null || !agent.isOnNavMesh) return false;
        var path = new NavMeshPath();
        return agent.CalculatePath(player.position, path) && path.status == NavMeshPathStatus.PathComplete;
    }

    /// <summary>
    /// Đặt đích cho agent mà KHÔNG gọi SetDestination mỗi frame: NavMesh tính đường chia nhỏ qua nhiều frame,
    /// gọi lại liên tục sẽ khởi động lại phép tính và đường dài không bao giờ xong (quái đứng im).
    /// </summary>
    private Vector3 wantedGoal;

    private void Follow(Vector3 target, float sampleRadius = 2f, bool force = false)
    {
        if (!force)
        {
            if (agent.pathPending) return;
            if ((wantedGoal - target).sqrMagnitude < 0.5f * 0.5f && (agent.hasPath || Flat(target - transform.position) < 1f))
            {
                if (agent.isOnNavMesh) agent.isStopped = false;
                return;
            }
        }
        if (MoveTo(target, sampleRadius)) wantedGoal = target;
    }

    /// <summary>
    /// Nó bơi DƯỚI sàn: tường (kể cả Breakable Wall chưa phá) không cản được nó.
    /// Khi đường bị chặn (PathPartial) và nó đã tới sát tường, lặn xuống và trồi ra phía bên kia.
    /// </summary>
    private float tunnelCooldown;

    private void TryTunnel(float dt)
    {
        tunnelCooldown -= dt;
        if (tunnelCooldown > 0f || !agent.isOnNavMesh || agent.pathPending) return;

        Vector3 goal = wantedGoal;
        Vector3 from = transform.position;
        float goalDist = Flat(goal - from);
        if (goalDist < 1.5f) return;
        // Kẹt = đường cụt (PathPartial) và đã tới cuối đường, hoặc agent đã bỏ path giữa chừng
        bool stuck = agent.hasPath
            ? agent.pathStatus == NavMeshPathStatus.PathPartial && agent.remainingDistance <= 1.6f
            : agent.pathStatus != NavMeshPathStatus.PathComplete || agent.velocity.sqrMagnitude < 0.01f;
        if (!stuck) return;
        tunnelCooldown = 1f;

        // Dò một vòng quanh nó tìm sàn ở BÊN KIA tường (không bơi tới được từ chỗ hiện tại) và gần đích hơn.
        // Ưu tiên điểm từ đó bơi thẳng tới đích được.
        var probe = new NavMeshPath();
        bool found = false, foundReach = false;
        float bestScore = goalDist - 0.75f;
        Vector3 best = from;
        for (int i = 0; i < TunnelDirections; i++)
        {
            Vector3 d = Quaternion.Euler(0f, i * 360f / TunnelDirections, 0f) * Vector3.forward;
            for (float t = 0.6f; t <= maxTunnelLength; t += 0.5f)
            {
                if (!NavMesh.SamplePosition(from + d * t, out NavMeshHit hit, 0.4f, NavMesh.AllAreas)) continue;
                float score = Flat(goal - hit.position);
                if (score >= bestScore && foundReach) break;
                if (NavMesh.CalculatePath(from, hit.position, NavMesh.AllAreas, probe) && probe.status == NavMeshPathStatus.PathComplete)
                    continue; // cùng một khu - không cần chui
                bool reach = NavMesh.CalculatePath(hit.position, goal, NavMesh.AllAreas, probe) && probe.status == NavMeshPathStatus.PathComplete;
                if ((reach && !foundReach) || (reach == foundReach && score < bestScore))
                {
                    found = true;
                    foundReach |= reach;
                    bestScore = score;
                    best = hit.position;
                }
                break; // điểm đầu tiên bên kia tường theo hướng này là đủ
            }
        }
        if (!found) return;

        depth = hiddenDepth; // chui hẳn xuống rồi trồi lại phía bên kia
        ApplyDepth();
        if (debris != null) debris.Emit(20);
        agent.Warp(best);
        agent.SetDestination(goal);
    }

    private const int TunnelDirections = 16;

    private static float Flat(Vector3 v) { v.y = 0f; return v.magnitude; }

    protected override void OnNoiseHeard(NoiseEvent e, float distance)
    {
        // Rung động trên sàn (chạy, nhảy, đồ rơi) thu hút nó tới dò - không có máu thì không trồi lên
        if (state != State.Roam || e.radius < noiseInterest) return;
        noiseTarget = e.position;
        Follow(e.position, force: true);
    }

    // ================================================================ Hình + hiệu ứng

    private void UpdateVisuals(float dt)
    {
        depth = Mathf.MoveTowards(depth, targetDepth, depthSpeed * dt);
        ApplyDepth();

        float speed = agent != null && agent.isOnNavMesh ? agent.velocity.magnitude : 0f;
        bool finUp = depth > hiddenDepth + 0.4f;
        if (debris != null)
        {
            var em = debris.emission;
            em.rateOverTime = finUp ? Mathf.Clamp(speed * 6f, 0f, 30f) : 0f;
        }
        if (rumble != null)
        {
            float want = Mathf.Clamp01(speed / chaseSpeed) * (finUp ? 0.9f : 0.35f);
            rumble.volume = Mathf.MoveTowards(rumble.volume, want, dt);
        }
        if (animator != null)
        {
            animator.SetFloat(SpeedHash, speed);
            animator.SetBool(SurfacedHash, Surfaced);
        }
    }

    private void ApplyDepth()
    {
        if (model == null) return;
        Vector3 p = model.localPosition;
        p.y = depth;
        model.localPosition = p;
        // Lao lên cắn thì ngóc đầu
        float pitch = state == State.Bite ? -25f : state == State.Chase ? -6f : 0f;
        model.localRotation = Quaternion.Slerp(model.localRotation, Quaternion.Euler(pitch, 0f, 0f), 0.15f);
    }

    private void BuildFx()
    {
        // Vụn gỗ / bụi bắn lên khi vây rẽ sàn
        var go = new GameObject("FloorDebris");
        go.transform.SetParent(transform, false);
        go.transform.localPosition = new Vector3(0f, 0.02f, 0.3f);
        debris = go.AddComponent<ParticleSystem>();
        var main = debris.main;
        main.startLifetime = 0.8f;
        main.startSpeed = new ParticleSystem.MinMaxCurve(1f, 2.5f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.08f);
        main.startColor = new Color(0.35f, 0.24f, 0.15f);
        main.gravityModifier = 1.5f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 300;
        var shape = debris.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 35f;
        shape.radius = 0.25f;
        shape.rotation = new Vector3(-90f, 0f, 0f);
        var em = debris.emission;
        em.rateOverTime = 0f;
        var pr = go.GetComponent<ParticleSystemRenderer>();
        Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (s != null) pr.sharedMaterial = new Material(s);
        pr.renderMode = ParticleSystemRenderMode.Mesh;
        GameObject tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        pr.mesh = tmp.GetComponent<MeshFilter>().sharedMesh;
        Destroy(tmp);

        // Tiếng ầm ì dưới sàn (lặp), to dần khi bơi nhanh / gần mặt sàn
        rumble = gameObject.AddComponent<AudioSource>();
        rumble.clip = AudioLibrary.Pick("Monsters/FloorShark/Rumble", () => ProceduralAudio.Growl(0.4f));
        rumble.loop = true;
        rumble.spatialBlend = 1f;
        rumble.rolloffMode = AudioRolloffMode.Linear;
        rumble.maxDistance = 16f;
        rumble.volume = 0f;
        rumble.Play();
    }

    /// <summary>Tiếng hành động: thư mục Audio/Monsters/FloorShark/&lt;action&gt; (trống thì clip gán sẵn, không có nữa thì âm tổng hợp).</summary>
    private void Play(string action, AudioClip clip)
    {
        if (audioSource == null) audioSource = rumble;
        if (clip == null && !AudioLibrary.Has(SfxFolder(action))) clip = AudioLibrary.Pick("Monsters/FloorShark/" + action, ProceduralAudio.Slam);
        PlayAction(audioSource, action, clip);
    }
}
