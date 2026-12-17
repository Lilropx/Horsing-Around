using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Lớp cha của mọi quái. Cung cấp:
/// - NavMeshAgent + hàm đi lại (đi tới điểm ngẫu nhiên trong các phòng đã sinh)
/// - Thính giác: nghe NoiseSystem, tường chắn làm giảm tầm nghe
/// - Tham chiếu người chơi, giết người chơi kèm nguyên nhân chết
/// MonsterDirector gọi Init() sau khi sinh quái.
/// </summary>
[RequireComponent(typeof(NavMeshAgent))]
public abstract class MonsterBase : MonoBehaviour
{
    public static readonly List<MonsterBase> All = new List<MonsterBase>();

    /// <summary>Quái vừa giết người chơi (GameFlow dùng để chạy cảnh chết riêng). Null = chết vì lý do khác.</summary>
    public static MonsterBase LastKiller;

    [Header("Thính giác")]
    [Tooltip("Nhân với bán kính tiếng ồn. 0 = điếc")]
    [SerializeField] protected float hearingMultiplier = 1f;
    [Tooltip("Có tường chắn thì chỉ nghe được trong (bán kính x hệ số này)")]
    [SerializeField, Range(0f, 1f)] protected float wallMuffle = 0.5f;
    [SerializeField] protected LayerMask occlusionMask = 1; // Default: tường, sàn

    [Header("Debug")]
    [SerializeField] protected bool logStateChanges;

    protected NavMeshAgent agent;
    protected LevelGenerator level;
    /// <summary>Transform của người chơi đang bị nhắm (người chơi thật, hoặc capsule của client khi online).</summary>
    protected Transform player;
    /// <summary>Người chơi đang bị nhắm. Online: MonsterTargeting (host) đổi sang người gần nhất.</summary>
    protected PlayerTarget target;

    public string StateName { get; private set; } = "-";
    public PlayerTarget Target => target;

    protected bool PlayerAlive => target != null && target.IsAlive;

    /// <summary>Người chơi đang ở phòng an toàn (sảnh vào): không được giết / bắt.</summary>
    protected bool PlayerSafe => RespectsSafeRoom && target != null && target.InSafeRoom;

    /// <summary>Phòng an toàn (sảnh vào, luôn sáng) có chặn quái này không. Mặc định KHÔNG: quái vào được và tấn công được
    /// (phòng có sẵn 1 tủ trốn). Shade (quái bóng tối) ghi đè = true vì phòng luôn sáng.</summary>
    protected virtual bool RespectsSafeRoom => false;

    /// <summary>Người chơi đang bị nhắm đang trốn trong tủ.</summary>
    protected bool TargetHidden => target != null && target.IsHidden;
    protected HidingSpot TargetSpot => target != null ? target.Spot : null;

    // ================================================================ Người chơi trốn trong tủ
    // Quái không được canh tủ mãi: canh đủ lâu thì bỏ đi và một lúc sau mới quay lại tủ đó.

    private HidingSpot givenUpSpot;
    private float givenUpUntil;
    private float hiddenWatch;

    /// <summary>Đã bỏ cuộc với cái tủ người bị nhắm đang trốn (đang trong thời gian nguội).</summary>
    protected bool GaveUpOnHidden => TargetHidden && TargetSpot != null && TargetSpot == givenUpSpot && Time.time < givenUpUntil;

    /// <summary>Gọi mỗi frame khi đang canh tủ. Trả về true khi đã canh quá 'limit' giây ở gần tủ -> nên bỏ đi.</summary>
    protected bool WatchHiddenTarget(float dt, float limit, float nearDistance = 3f)
    {
        HidingSpot spot = TargetSpot;
        if (spot == null) { hiddenWatch = 0f; return false; }
        float d = Vector3.Distance(transform.position, spot.ExitPosition);
        hiddenWatch += dt * (d <= nearDistance ? 1f : 0.3f); // ở xa (không tới được) vẫn đếm chậm
        return hiddenWatch >= limit;
    }

    /// <summary>Bỏ cuộc với cái tủ hiện tại trong 'cooldown' giây.</summary>
    protected void GiveUpOnHidden(float cooldown = 25f)
    {
        if (closetSearch != null) closetSearch.Remember(TargetSpot); // lần sau đi tuần sẽ quay lại lục cái tủ này
        givenUpSpot = TargetSpot;
        givenUpUntil = Time.time + cooldown;
        hiddenWatch = 0f;
    }

    protected void ResetHiddenWatch() => hiddenWatch = 0f;

    /// <summary>Điểm này nằm sát cái tủ mình đã bỏ cuộc (tiếng ồn ở đó thì lờ đi).</summary>
    protected bool NearGivenUpSpot(Vector3 p, float radius = 3f) =>
        givenUpSpot != null && Time.time < givenUpUntil && Vector3.Distance(p, givenUpSpot.transform.position) <= radius;

    /// <summary>Đổi người bị nhắm (MonsterTargeting gọi; chơi đơn chỉ có 1 người).</summary>
    public void SetTarget(PlayerTarget t)
    {
        if (t == target) return;
        PlayerTarget old = target;
        target = t;
        player = t != null ? t.transform : null;
        OnTargetChanged(old, t);
    }

    /// <summary>Vừa đổi người bị nhắm (quái tự dọn trạng thái riêng nếu cần).</summary>
    protected virtual void OnTargetChanged(PlayerTarget oldTarget, PlayerTarget newTarget) { }

    /// <summary>Người quái này muốn nhắm hơn người gần nhất (vd. cá mập: người đang chảy máu). Null = theo người gần nhất.</summary>
    public virtual PlayerTarget PreferredTarget() => null;

    /// <summary>Đã tắt: quái không hiện chữ gợi ý / báo hiệu - người chơi tự khám phá qua âm thanh, ánh sáng, hành vi.</summary>
    protected void TargetToast(string message, float duration = 3f) { }

    /// <summary>Gửi âm thanh này cho client (bóng quái ở client phát lại). Các Play(clip) của quái gọi hàm này.</summary>
    protected void ShareSound(AudioClip clip, float volume = 1f) => NetMonsterProxy.ShareSound(this, clip, volume);

    /// <summary>Tên thư mục âm thanh của quái: Resources/Audio/Monsters/&lt;SfxName&gt;/&lt;Hành động&gt;.</summary>
    public string SfxName => GetType().Name == "ShadeMonster" ? "Shade" : GetType().Name;

    public string SfxFolder(string action) => "Monsters/" + SfxName + "/" + action;

    /// <summary>
    /// Phát tiếng của 1 hành động: thư mục Monsters/&lt;quái&gt;/&lt;action&gt; có file thì bốc ngẫu nhiên, trống thì dùng clip gán sẵn.
    /// Online: gửi tên thư mục (hoặc tên clip) cho client phát lại ở bóng quái.
    /// </summary>
    protected void PlayAction(AudioSource source, string action, AudioClip fallback, float volume = 1f)
    {
        string folder = SfxFolder(action);
        AudioClip clip = AudioLibrary.Pick(folder);
        bool fromFolder = clip != null;
        if (!fromFolder) clip = fallback;
        if (clip == null) return;
        if (source != null) source.PlayOneShot(clip, volume);
        if (fromFolder) NetMonsterProxy.ShareFolderSound(this, folder, volume);
        else ShareSound(clip, volume);
    }

    protected float DistanceToPlayer
    {
        get
        {
            if (player == null) return float.PositiveInfinity;
            Vector3 d = player.position - transform.position;
            d.y = 0f;
            return d.magnitude;
        }
    }

    /// <summary>Quái nhớ tủ người chơi từng trốn (null với Shade / cá mập).</summary>
    protected ClosetSearch closetSearch;

    public bool LogsStates => logStateChanges;

    protected virtual void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        if (ClosetSearch.Eligible(this) && !TryGetComponent(out closetSearch)) closetSearch = gameObject.AddComponent<ClosetSearch>();
    }

    protected virtual void OnEnable()
    {
        All.Add(this);
        NoiseSystem.NoiseMade += HandleNoise;
    }

    protected virtual void OnDisable()
    {
        All.Remove(this);
        NoiseSystem.NoiseMade -= HandleNoise;
    }

    public virtual void Init(LevelGenerator levelGenerator, Transform playerTransform)
    {
        level = levelGenerator;
        SetTarget(LocalPlayerTarget.For(playerTransform));
    }

    protected virtual void Start()
    {
        // Đặt tay vào scene để test (không qua Director)
        if (level == null) level = FindFirstObjectByType<LevelGenerator>();
        if (player == null)
        {
            PlayerMotor motor = FindFirstObjectByType<PlayerMotor>();
            if (motor != null) Init(level, motor.transform);
        }
    }

    // ================================================================ Thính giác

    private void HandleNoise(NoiseEvent e)
    {
        if (hearingMultiplier <= 0f || e.source == gameObject) return;

        float radius = e.radius * hearingMultiplier;
        Vector3 ear = transform.position + Vector3.up * 0.6f;
        float dist = Vector3.Distance(ear, e.position);
        if (dist > radius) return;

        bool blocked = Physics.Linecast(ear, e.position + Vector3.up * 0.3f, occlusionMask, QueryTriggerInteraction.Ignore);
        if (blocked && dist > radius * wallMuffle) return;

        OnNoiseHeard(e, dist);
    }

    /// <summary>MonsterAnchor vừa cho quái ngủ (AI đã tắt). Quái tàng hình thì ẩn mình ở đây.</summary>
    public virtual void OnDormant() { }

    /// <summary>Mức đe doạ người chơi: 0 = không, 0.5 = đang lần theo / tiến tới, 1 = đang rượt đuổi / tấn công.
    /// ChaseIndicator dùng để bật hiệu ứng truy đuổi.</summary>
    public virtual float ThreatLevel => 0f;

    /// <summary>Tư thế đặc biệt gửi cho client khi quái không dùng Animator (vd. gián: bay / trên trần).</summary>
    public virtual int NetPose => 0;

    /// <summary>Nghe thấy tiếng ồn (đã lọc theo khoảng cách + tường).</summary>
    protected virtual void OnNoiseHeard(NoiseEvent e, float distance) { }

    // ================================================================ Di chuyển

    protected bool MoveTo(Vector3 target, float sampleRadius = 2f)
    {
        if (!agent.isOnNavMesh) return false;
        if (!NavMesh.SamplePosition(target, out NavMeshHit hit, sampleRadius, agent.areaMask)) return false;

        agent.isStopped = false;
        return agent.SetDestination(hit.position);
    }

    protected void Stop()
    {
        if (agent.isOnNavMesh) agent.isStopped = true;
    }

    protected bool HasArrived(float extra = 0.25f) =>
        agent.isOnNavMesh && !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + extra;

    /// <summary>Phòng còn bị tường phá được (BreakableWall chưa vỡ) chặn lối vào: quái không tới / không xuất hiện ở đó.</summary>
    public static bool IsSealedRoom(RoomModule room) => room != null && room.GetComponentInChildren<BreakableWall>() != null;

    /// <summary>Điểm ngẫu nhiên trên NavMesh, trong một phòng ngẫu nhiên của căn nhà.</summary>
    // ================================================================ Cấp quái (dễ / trung bình / khó) - bảng suất quái theo level

    public enum MonsterTier { Easy = 1, Medium = 2, Hard = 3 }

    /// <summary>Cấp của quái (MonsterDirector xếp suất theo cấp). Quái mới ghi đè; quái cũ lấy theo bảng TierOf.</summary>
    public virtual MonsterTier Tier => TierOf(GetType().Name);

    /// <summary>Cấp của các quái có sẵn (tên lớp). Không có trong bảng = Trung bình.</summary>
    public static MonsterTier TierOf(string typeName)
    {
        switch (typeName)
        {
            case "BakerCat": case "GiantRoach": return MonsterTier.Easy;
            case "BlindWorker": return MonsterTier.Hard;
            default: return MonsterTier.Medium; // ShadeMonster, FloorShark
        }
    }

    // ================================================================ Tầm nhìn theo tư thế (kiểu R.E.P.O.)
    // Quái có mắt phải NHÌN THẤY LIÊN TỤC một lúc mới phát hiện: đứng 1 giây, ngồi / đi khẽ 2,5 giây (nón nhìn thu còn 80%).
    // Ở rất gần (3,5 m đứng / 2 m ngồi) mà không có gì chắn thì thấy ngay. Khuất tầm nhìn thì "độ chắc" giảm gấp đôi.

    public const float StandSeeTime = 1f, CrouchSeeTime = 2.5f, CrouchVision = 0.8f;
    public const float StandProximity = 3.5f, CrouchProximity = 2f;

    private float seeTimer;
    private PlayerTarget seeTarget;

    /// <summary>Độ cao mắt so với gốc quái.</summary>
    protected virtual float EyeHeight => 1.2f;

    /// <summary>0..1: quái đã "chắc" thấy người này tới đâu (debug / báo hiệu).</summary>
    public float SightProgress { get; private set; }

    /// <summary>Gọi mỗi frame: true khi đã nhìn thấy người này đủ lâu theo tư thế của họ.</summary>
    protected bool Sees(PlayerTarget t, float dt, float range = 14f, float fovDeg = 110f)
    {
        if (t == null || !t.IsAlive || t.IsHidden) { seeTimer = 0f; SightProgress = 0f; return false; }
        if (t != seeTarget) { seeTarget = t; seeTimer = 0f; }

        bool crouch = t.IsCrouching;
        float need = crouch ? CrouchSeeTime : StandSeeTime;
        Vector3 eye = transform.position + Vector3.up * EyeHeight;
        Vector3 to = t.EyePosition - eye;
        float d = to.magnitude;
        bool clear = !Physics.Linecast(eye, t.EyePosition, occlusionMask, QueryTriggerInteraction.Ignore);

        if (clear && d <= (crouch ? CrouchProximity : StandProximity)) seeTimer = Mathf.Max(seeTimer, need); // sát bên: thấy ngay
        else
        {
            float k = crouch ? CrouchVision : 1f;
            bool inView = clear && d <= range * k && Vector3.Angle(transform.forward, to) <= fovDeg * 0.5f * k;
            seeTimer = inView ? Mathf.Min(seeTimer + dt, need * 2f) : Mathf.Max(0f, seeTimer - dt * 2f);
        }
        SightProgress = Mathf.Clamp01(seeTimer / need);
        return seeTimer >= need;
    }

    // ================================================================ Biến mất / xuất hiện lại (MonsterRelocator)

    /// <summary>Vừa bị chọc / phát hiện bằng cách khác (đèn, tiếng): coi như đã thấy rõ người này.</summary>
    protected void MarkSeen(PlayerTarget t)
    {
        seeTarget = t;
        seeTimer = (t != null && t.IsCrouching ? CrouchSeeTime : StandSeeTime) * 2f;
    }

    /// <summary>(Host) Dịch quái tới chỗ mới (ngoài tầm nhìn người chơi) như vừa "xuất hiện lại".</summary>
    public void Relocate(Vector3 floorPoint)
    {
        hasNudge = false;
        ResetHiddenWatch();
        OnRelocated(floorPoint);
    }

    /// <summary>Mặc định: dịch NavMeshAgent tới chỗ mới và bỏ đường cũ. Quái bò tường / có trạng thái riêng ghi đè.</summary>
    protected virtual void OnRelocated(Vector3 floorPoint)
    {
        if (agent != null && agent.enabled)
        {
            agent.Warp(floorPoint);
            if (agent.isOnNavMesh) agent.ResetPath();
        }
        else transform.position = floorPoint;
    }

    // ================================================================ Đạo diễn độ căng thẳng (TensionDirector)

    private Vector3 nudgePoint;
    private bool hasNudge;

    /// <summary>
    /// (Host) Đạo diễn: người chơi yên ổn quá lâu -> "nghe loáng thoáng" có gì đó ở khu này. Điểm đi tuần kế tiếp của quái
    /// là chỗ đó (không phải vị trí chính xác của người chơi). Quái tự quyết phản ứng ngay qua OnNudged.
    /// </summary>
    /// <summary>Quái này có đi tuần theo gợi ý (Nudge) không. Quái đứng một chỗ (cửa sổ, giả đồ đạc) = false.</summary>
    public virtual bool AcceptsNudge => true;

    public void Nudge(Vector3 area)
    {
        nudgePoint = area;
        hasNudge = true;
        OnNudged(area);
    }

    /// <summary>Quái muốn phản ứng ngay với Nudge (mặc định: đợi lần chọn điểm đi tuần kế tiếp).</summary>
    protected virtual void OnNudged(Vector3 area) { }

    /// <summary>Lấy (và xoá) điểm đạo diễn vừa gợi ý, nếu có.</summary>
    protected bool TakeNudge(out Vector3 area)
    {
        area = nudgePoint;
        if (!hasNudge) return false;
        hasNudge = false;
        return true;
    }

    /// <summary>Điểm NavMesh ngẫu nhiên quanh 'center' (bán kính radius) để lục tìm; không được thì trả về center.</summary>
    protected Vector3 SearchPointNear(Vector3 center, float radius)
    {
        for (int i = 0; i < 6; i++)
        {
            Vector2 r = Random.insideUnitCircle * radius;
            Vector3 p = center + new Vector3(r.x, 0f, r.y);
            if (!NavMesh.SamplePosition(p, out NavMeshHit hit, 2f, agent.areaMask)) continue;
            bool hidden = Physics.Linecast(center + Vector3.up, hit.position + Vector3.up, occlusionMask, QueryTriggerInteraction.Ignore);
            if (hidden || i >= 3) return hit.position; // 3 lần đầu chỉ nhận chỗ khuất tầm nhìn từ center (góc khuất, phòng bên)
        }
        return NavMesh.SamplePosition(center, out NavMeshHit h, 2f, agent.areaMask) ? h.position : center;
    }

    protected Vector3 RandomRoomPoint()
    {
        if (TakeNudge(out Vector3 nudge)) return nudge;
        // Thỉnh thoảng ghé lại một cái tủ từng thấy người chơi trốn (ClosetSearch tự lục khi tới nơi)
        if (closetSearch != null && closetSearch.TryPickVisit(out Vector3 visit)) return visit;
        return RandomRoomPointRaw();
    }

    /// <summary>Điểm ngẫu nhiên trong một phòng (không ghé tủ đã nhớ).</summary>
    protected Vector3 RandomRoomPointRaw()
    {
        if (level == null || level.Rooms.Count == 0) return transform.position + Random.insideUnitSphere * 5f;

        for (int attempt = 0; attempt < 8; attempt++)
        {
            RoomModule room = level.Rooms[Random.Range(0, level.Rooms.Count)];
            if (IsSealedRoom(room) && attempt < 6) continue; // không lang thang vào phòng còn bị tường chặn
            Vector3 size = room.Size;
            Vector3 local = new Vector3(Random.Range(-0.35f, 0.35f) * size.x, 0f, Random.Range(-0.35f, 0.35f) * size.z);
            Vector3 p = room.transform.TransformPoint(local);
            if (NavMesh.SamplePosition(p, out NavMeshHit hit, 2f, agent.areaMask)) return hit.position;
        }
        return transform.position;
    }

    /// <summary>Điểm ngẫu nhiên cách xa 'from' ít nhất minDistance (để chạy trốn).</summary>
    protected Vector3 RandomPointAwayFrom(Vector3 from, float minDistance)
    {
        Vector3 best = transform.position;
        float bestDist = 0f;
        for (int i = 0; i < 10; i++)
        {
            Vector3 p = RandomRoomPointRaw();
            float d = Vector3.Distance(p, from);
            if (d >= minDistance) return p;
            if (d > bestDist) { bestDist = d; best = p; }
        }
        return best;
    }

    protected void FaceTowards(Vector3 target, float degreesPerSecond = 360f)
    {
        Vector3 dir = target - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) return;
        Quaternion want = Quaternion.LookRotation(dir);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, want, degreesPerSecond * Time.deltaTime);
    }

    // ================================================================ Bị đánh (búa / đồ ném) - kiểu R.E.P.O.
    // Quái có máu theo cấp. Mỗi cú: trừ máu + choáng ngắn + giật lùi (sau mỗi lần choáng có ~2,5 s "lì" -> không khoá choáng mãi được).
    // Hết máu: tan thành bụi, MonsterDirector cho xuất hiện lại sau (3 lần thời gian bình thường). Chỉ chạy ở HOST.

    /// <summary>Đánh được không (Shade = bóng tối, búa xuyên qua; Hàng Xóm ở ngoài nhà; cá mập chỉ khi trồi lên...).</summary>
    public virtual bool CanBeHit => true;

    /// <summary>Máu tối đa: dễ 40 · trung bình 70 · khó 110 (búa thường 15 / búa tạ 35 mỗi cú).</summary>
    public virtual float MaxHealth => Tier == MonsterTier.Easy ? 40f : Tier == MonsterTier.Hard ? 110f : 70f;

    private float health = -1f;
    private bool knockedOut;

    /// <summary>0..1 (1 = còn nguyên).</summary>
    public float Health01 => health < 0f ? 1f : Mathf.Clamp01(health / MaxHealth);

    /// <summary>(Host / chơi đơn) Trúng đòn. 'from' = chỗ người đánh đứng. Trả về true nếu trúng.</summary>
    public bool TakeHit(float damage, Vector3 from, float stun)
    {
        // Đang ngủ ở phòng neo (AI tắt): bị đánh thì tỉnh dậy
        if (!enabled && gameObject.activeInHierarchy && TryGetComponent(out MonsterAnchor anchor) && anchor.IsDormant) anchor.Wake("bị đánh");
        if (!isActiveAndEnabled || knockedOut || !CanBeHit || damage <= 0f) return false;
        if (health < 0f) health = MaxHealth;
        health -= damage;
        NoiseSystem.Emit(RepelCenter, 10f, NoiseType.Impact, gameObject); // quái khác nghe thấy tiếng đánh nhau
        OnHit(damage, from);
        if (health <= 0f)
        {
            KnockOut();
            return true;
        }
        Repel(from, stun, RepelKind.Stun); // quái tự thả người đang bị bắt trong OnRepelled
        Vector3 away = transform.position - from;
        away.y = 0f;
        if (agent != null && agent.isOnNavMesh && away.sqrMagnitude > 0.001f) agent.Move(away.normalized * 0.35f);
        return true;
    }

    /// <summary>Quái phản ứng riêng khi trúng đòn (kêu, đổi trạng thái...). Gọi trước khi xét hết máu.</summary>
    protected virtual void OnHit(float damage, Vector3 from) { }

    /// <summary>Hết máu: tan thành bụi rồi biến mất (Director hẹn xuất hiện lại).</summary>
    protected virtual void KnockOut()
    {
        knockedOut = true;
        OnRepelled(RepelKind.Flee, transform.position, 0.1f); // thả người đang bị nhào / tóm / vồ
        DefenseNet.Fx(ShopFx.Kind.Crumble, RepelCenter);
        StartCoroutine(KnockOutRoutine());
        enabled = false; // dừng AI (OnDisable của từng quái tự dọn: thả người bị bắt, gỡ lớp phủ màn hình...)
        if (agent != null && agent.enabled) agent.enabled = false;
    }

    private System.Collections.IEnumerator KnockOutRoutine()
    {
        Vector3 s = transform.localScale;
        for (float t = 0f; t < 0.45f; t += Time.deltaTime)
        {
            transform.localScale = s * Mathf.Lerp(1f, 0.05f, t / 0.45f);
            yield return null;
        }
        Destroy(gameObject);
    }

    // ================================================================ Đồ chống quái (flashbang, nước thánh, thánh giá, còi hơi)

    public enum RepelKind : byte { Stun, Flee, Spray }

    /// <summary>Điểm để đồ chống quái nhắm / kiểm tra tầm nhìn (gián bám trần: thân nằm dưới trần).</summary>
    public virtual Vector3 RepelCenter => transform.position + Vector3.up * 0.8f;

    /// <summary>Bình xịt côn trùng trúng (mỗi lần xịt = 'dose' giây). Mặc định quái không phải côn trùng: không tác dụng.</summary>
    protected virtual bool OnSprayed(Vector3 from, float dose) => false;

    private float repelUntil = -1f, repelImmuneUntil = -1f, repelSpeed;
    private RepelKind repelKind;
    private Vector3 repelFrom;
    private bool repelActive;
    private StunStars repelStars;

    /// <summary>Đang bị choáng / xua đuổi (bỏ qua AI thường).</summary>
    public bool IsRepelled => Time.time < repelUntil;
    public bool IsStunnedByItem => IsRepelled && repelKind == RepelKind.Stun;

    /// <summary>
    /// (Host / chơi đơn) Choáng đứng im hoặc bỏ chạy khỏi 'from' trong 'duration' giây. Bị liên tục thì lì dần (giây miễn nhiễm ngắn sau mỗi lần).
    /// Trả về true nếu có tác dụng.
    /// </summary>
    public bool Repel(Vector3 from, float duration, RepelKind kind)
    {
        if (!isActiveAndEnabled || duration <= 0f) return false;
        if (kind == RepelKind.Spray) return OnSprayed(from, duration);
        if (Time.time < repelImmuneUntil && !IsRepelled) return false;
        if (IsRepelled && kind == RepelKind.Flee && repelKind == RepelKind.Stun) { repelFrom = from; return true; } // đang choáng: để choáng hết
        repelKind = kind;
        repelFrom = from;
        repelUntil = Mathf.Max(repelUntil, Time.time + duration);
        repelImmuneUntil = repelUntil + 2.5f;
        if (agent != null && agent.isOnNavMesh) agent.ResetPath();
        OnRepelled(kind, from, duration);
        return true;
    }

    private bool quietRepel;

    /// <summary>
    /// (Host) Khựng lại tại chỗ vài giây, không sao choáng (vd. vừa giật cửa tủ lôi người chơi ra: cho người đó kịp chạy).
    /// </summary>
    public void Startle(float seconds)
    {
        if (!isActiveAndEnabled || seconds <= 0f) return;
        repelKind = RepelKind.Stun;
        repelFrom = transform.position;
        repelUntil = Mathf.Max(repelUntil, Time.time + seconds);
        quietRepel = true;
        if (agent != null && agent.isOnNavMesh) agent.ResetPath();
    }

    /// <summary>Quái tự dọn trạng thái riêng khi bị xua (thả người đang bị bắt, lặn xuống, tan biến...).</summary>
    protected virtual void OnRepelled(RepelKind kind, Vector3 from, float duration) { }

    /// <summary>Gọi đầu Update của quái: true = đang bị xua, quái bỏ qua AI frame này.</summary>
    protected bool TickRepel()
    {
        bool on = IsRepelled;
        if (repelStars == null && on && repelKind == RepelKind.Stun && !quietRepel) repelStars = MakeStars();
        if (repelStars != null) repelStars.Showing = on && repelKind == RepelKind.Stun && !quietRepel;
        if (!on)
        {
            quietRepel = false;
            if (repelActive)
            {
                repelActive = false;
                if (agent != null) { agent.speed = repelSpeed; if (agent.isOnNavMesh) agent.isStopped = false; }
            }
            return false;
        }
        if (!repelActive)
        {
            repelActive = true;
            repelSpeed = agent != null ? agent.speed : 3f;
        }
        if (agent == null || !agent.isOnNavMesh) return true;
        if (repelKind == RepelKind.Stun)
        {
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
            SetStateName("Stunned");
        }
        else
        {
            agent.isStopped = false;
            agent.speed = repelSpeed * 1.35f;
            if (!agent.hasPath || HasArrived(0.5f)) MoveTo(RandomPointAwayFrom(repelFrom, 9f));
            SetStateName("Repelled");
        }
        return true;
    }

    private StunStars MakeStars()
    {
        var go = new GameObject("RepelStars");
        go.transform.SetParent(transform, false);
        float top = 0.6f;
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
            if (r.enabled && !(r is ParticleSystemRenderer)) top = Mathf.Max(top, r.bounds.max.y - transform.position.y);
        go.transform.position = transform.position + Vector3.up * Mathf.Clamp(top + 0.15f, 0.6f, 3f);
        StunStars s = go.AddComponent<StunStars>();
        s.radius = 0.4f;
        s.starSize = 0.13f;
        return s;
    }

    /// <summary>
    /// (Host / chơi đơn) Mọi quái trong bán kính (và trong nón 'coneDeg' quanh 'dir' nếu &gt; 0, cần thấy được nếu needSight) bị xua.
    /// Trả về số quái trúng.
    /// </summary>
    public static int RepelArea(Vector3 pos, float radius, float duration, RepelKind kind, bool needSight, Vector3 dir = default, float coneDeg = 0f)
    {
        int hits = 0;
        foreach (MonsterBase m in All.ToArray())
        {
            if (m == null || !m.isActiveAndEnabled) continue;
            Vector3 c = m.RepelCenter;
            Vector3 d = c - pos;
            if (d.magnitude > radius) continue;
            if (coneDeg > 0f && dir.sqrMagnitude > 0.01f && Vector3.Angle(dir, d) > coneDeg) continue;
            if (needSight && Physics.Linecast(pos, c, 1, QueryTriggerInteraction.Ignore)) continue;
            if (m.Repel(pos, duration, kind)) hits++;
        }
        return hits;
    }

    // ================================================================ Khác

    /// <summary>Gây sát thương (không giết ngay). Nếu đòn này làm chết thì tính là quái này giết (cảnh chết riêng).</summary>
    protected void HurtPlayer(float amount, string cause)
    {
        if (!PlayerAlive || PlayerSafe || IsRepelled) return;
        target.Damage(amount, cause, this);
    }

    /// <summary>
    /// Không có tường / cửa đóng / đồ rắn chắn giữa thân quái và người đang bị nhắm (đồ rời đang lăn thì không tính).
    /// Đòn cận chiến phải qua kiểm tra này: trước đây gián / Shade / cá mập cắn được xuyên qua bức tường mỏng.
    /// </summary>
    protected bool ClearPathToTarget(float fromHeight = 0.6f)
    {
        if (target == null) return false;
        Vector3 from = transform.position + Vector3.up * fromHeight;
        Vector3 to = target.EyePosition - Vector3.up * 0.7f;
        Vector3 d = to - from;
        float len = d.magnitude;
        if (len < 0.05f) return true;
        foreach (RaycastHit h in Physics.RaycastAll(from, d / len, len, occlusionMask, QueryTriggerInteraction.Ignore))
        {
            if (h.transform.IsChildOf(transform) || (player != null && h.transform.IsChildOf(player))) continue;
            if (h.collider.attachedRigidbody != null && !h.collider.attachedRigidbody.isKinematic) continue;
            return false;
        }
        return true;
    }

    protected void KillPlayer(string cause)
    {
        if (!PlayerAlive || PlayerSafe || IsRepelled) return;
        target.Kill(cause, this);
    }

    protected void SetStateName(string state)
    {
        if (state == StateName) return;
        if (logStateChanges) Debug.Log($"[{name}] {StateName} -> {state}", this);
        StateName = state;
    }

#if UNITY_EDITOR
    protected virtual void OnDrawGizmos()
    {
        UnityEditor.Handles.Label(transform.position + Vector3.up * 1.2f, $"{GetType().Name}: {StateName}");
    }
#endif
}
