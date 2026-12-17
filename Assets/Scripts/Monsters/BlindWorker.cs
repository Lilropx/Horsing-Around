using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// THỢ MÙ — người thợ cũ chết trong căn nhà. Không nhìn thấy, chỉ NGHE.
///
///  Patrol       Lang thang giữa các phòng, ậm ừ (người chơi nghe tiếng để biết hắn ở đâu).
///               Thỉnh thoảng đi phá tiến độ (Sabotage). Đi tới đâu có thể để lại vết bùn.
///  Investigate  Nghe tiếng ồn -> đi tới chỗ phát ra (tiếng càng to đi càng nhanh).
///  Lunge        Tiếng ồn của NGƯỜI CHƠI ở rất gần -> lao tới chỗ đó.
///  Listen       Tới nơi thì đứng nghiêng đầu nghe ngóng vài giây, rồi quay về Patrol.
///  Sabotage     Đập vỡ lại cửa sổ đã sửa, hoặc nhặt dụng cụ / vật liệu đang nằm đất mang đi giấu chỗ khác.
///
/// Giết: tay dài - người chơi trong killDistance (~1.8 m, không có tường chắn) thì hắn khựng lại vươn tay (grabWindup),
/// lùi kịp ra khỏi tầm hoặc chui tủ thì hụt; không thì bị tóm, dù có gây ồn hay không.
/// Cách chơi: ngồi xổm đi khẽ, ném đồ để dụ hắn đi chỗ khác, trốn vào tủ.
/// </summary>
public class BlindWorker : MonsterBase
{
    private enum State { Patrol, Investigate, Lunge, Listen, Sabotage, Search }
    private enum SabotageKind { None, BreakWindow, StealItem, CarryItem }

    [Header("Tốc độ")]
    [SerializeField] private float patrolSpeed = 1.6f;
    [SerializeField] private float investigateSpeed = 3f;
    [SerializeField] private float lungeSpeed = 6.5f;
    [SerializeField] private Vector2 patrolPauseRange = new Vector2(1.5f, 4f);

    [Header("Nghe & tấn công")]
    [Tooltip("Người chơi gây ồn trong khoảng này thì hắn lao tới")]
    [SerializeField] private float lungeTriggerDistance = 6.5f;
    [SerializeField] private float lungeMaxTime = 2.5f;
    [Tooltip("Người chơi ở gần hơn khoảng này là bị tóm")]
    [SerializeField] private float killDistance = 1.8f;
    [Tooltip("Thời gian vươn tay (giây) trước khi tóm - người chơi kịp lùi ra khỏi tầm thì thoát")]
    [SerializeField] private float grabWindup = 0.35f;
    [Tooltip("Tầm tóm thêm khi đang vươn tay (tay dài)")]
    [SerializeField] private float grabFollowThrough = 0.35f;
    [SerializeField] private Vector2 listenTimeRange = new Vector2(2.5f, 4.5f);
    [Tooltip("Bỏ qua tiếng ồn nhỏ hơn mức này (m) khi đang đi phá")]
    [SerializeField] private float sabotageIgnoreBelow = 4f;

    [Header("Phá tiến độ")]
    [SerializeField] private Vector2 sabotageIntervalRange = new Vector2(25f, 45f);
    [SerializeField] private float sabotageSearchRadius = 18f;
    [SerializeField] private float smashNoiseRadius = 14f;
    [Tooltip("Mang đồ đi xa ít nhất bao nhiêu mét rồi mới vứt")]
    [SerializeField] private float hideItemDistance = 10f;

    [Header("Vết bùn")]
    [Tooltip("Cứ đi được bấy nhiêu mét thì tung xúc xắc để lại vết bùn")]
    [SerializeField] private float mudCheckDistance = 6f;
    [SerializeField, Range(0f, 1f)] private float mudChance = 0.12f;
    [SerializeField] private int maxMudStains = 8;

    [Header("Animation (model thật)")]
    [Tooltip("Animator của model (BlindWorker.controller). Để trống = dùng hiệu ứng code cho model khối")]
    [SerializeField] private Animator animator;
    [Tooltip("Tốc độ (m/s) ứng với clip đi bộ ở tốc độ gốc")]
    [SerializeField] private float walkAnimSpeed = 1.6f;
    [Tooltip("Giây tính từ lúc vung búa tới lúc búa chạm (khớp clip Worker_Smash)")]
    [SerializeField] private float smashImpactTime = 0.65f;
    [SerializeField] private float smashRecoverTime = 0.75f;

    private bool smashing;
    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int MoveMulHash = Animator.StringToHash("MoveMul");
    private static readonly int ChasingHash = Animator.StringToHash("Chasing");
    private static readonly int SmashHash = Animator.StringToHash("Smash");
    private static readonly int SniffHash = Animator.StringToHash("Sniff");

    private void UpdateAnimator()
    {
        if (animator == null) return;
        float speed = agent.isOnNavMesh ? agent.velocity.magnitude : 0f;
        animator.SetFloat(SpeedHash, speed);
        animator.SetFloat(MoveMulHash, Mathf.Clamp(speed / Mathf.Max(0.1f, walkAnimSpeed), 0.5f, 2f));
        animator.SetBool(ChasingHash, state == State.Lunge || (state == State.Investigate && agent.speed > investigateSpeed * 0.9f));
    }

    [Header("Visual (gán sẵn trong prefab)")]
    [SerializeField] private Transform body;
    [SerializeField] private Transform head;
    public Transform Head => head;
    public Animator Anim => animator;
    [SerializeField] private Transform carryPoint;

    [Header("Âm thanh (để trống thì bỏ qua)")]
    [SerializeField] private AudioSource audioSource;      // one-shot
    [SerializeField] private AudioSource humSource;        // loop ậm ừ khi đi tuần
    [SerializeField] private AudioClip[] footstepClips = new AudioClip[0];
    [SerializeField] private AudioClip humClip;
    [SerializeField] private AudioClip alertClip;
    [SerializeField] private AudioClip sniffClip;
    [SerializeField] private AudioClip attackClip;
    [SerializeField] private AudioClip smashClip;
    [SerializeField] private AudioClip pickupClip;
    [SerializeField, Range(0f, 1f)] private float footstepVolume = 0.8f;

    [Header("Events")]
    public UnityEvent onAlert;
    public UnityEvent onAttack;
    public UnityEvent onSabotage;

    private State state;
    private SabotageKind sabotage;
    private float stateTimer;
    private float sabotageTimer;
    private float footstepTimer;
    private bool pausing;

    private Vector3 noiseTarget;
    private Repairable targetWindow;
    private Rigidbody targetItem;
    private Rigidbody carried;
    private Collider[] carriedColliders;
    private GameObject lastDropped;
    private float lastDropTime = -99f;

    private Vector3 lastPos;
    private float mudDistance;
    private int mudCount;

    private Vector3 bodyBase;
    private Quaternion headBase;

    public override float ThreatLevel => state switch
    {
        State.Lunge => 1f,
        State.Investigate => 0.55f,
        State.Listen => 0.5f,
        State.Search => 0.5f,
        _ => 0f,
    };

    // ================================================================ AI nâng cấp
    //  - Nín nghe: đi điều tra tới cách nguồn âm ~4 m thì đứng im (không tiếng bước, không ậm ừ) nghe ngóng; lúc này tai thính
    //    hơn (lao tới tiếng người chơi trong lungeTriggerDistance x1.4).
    //  - Quen trò dụ: điều tra tiếng KHÔNG phải của người chơi (đồ ném, mèo...) mà chẳng thấy ai -> nhớ chỗ đó; bị lừa 2 lần
    //    trong vòng 4 m / 90 giây thì lờ hẳn tiếng không phải người chơi ở khu đó.
    //  - Lục tìm: điều tra / lao theo tiếng người chơi mà hụt -> lục 2 điểm khuất quanh đó rồi mới đi tuần lại.
    //  - Đạo diễn (Nudge): đang đi tuần thì "nghe loáng thoáng" và đi chậm về khu đó.

    private const float FreezeDistance = 4f;
    private const float ListenHearingBoost = 1.4f;
    private const float FooledRadius = 4f;
    private const float FooledMemory = 90f;
    private const int FooledLimit = 2;
    private const int SearchPoints = 2;

    private bool investigatingPlayer;   // lần điều tra / lao tới hiện tại là do tiếng người chơi
    private readonly List<(Vector3 pos, float at)> fooled = new List<(Vector3, float)>();
    private int searchLeft;
    private bool searchPausing;

    /// <summary>Số lần bị lừa gần đây quanh điểm này (debug / kiểm thử).</summary>
    public int FooledNear(Vector3 p)
    {
        int n = 0;
        fooled.RemoveAll(x => Time.time - x.at > FooledMemory);
        foreach (var f in fooled) if ((f.pos - p).sqrMagnitude <= FooledRadius * FooledRadius) n++;
        return n;
    }

    /// <summary>Xuất hiện lại chỗ khác: vứt đồ đang vác, đi tuần lại từ đó.</summary>
    protected override void OnRelocated(Vector3 floorPoint)
    {
        DropCarried();
        base.OnRelocated(floorPoint);
        investigatingPlayer = false;
        EnterPatrol();
    }

    protected override void OnNudged(Vector3 area)
    {
        if (state != State.Patrol || grabbing) return; // đang bận: dùng ở lần chọn điểm đi tuần sau
        TakeNudge(out _);
        investigatingPlayer = false;
        EnterInvestigate(area, 3f); // tiếng nhỏ: đi chậm, chưa lao
    }

    private void EnterSearch()
    {
        state = State.Search;
        SetStateName("Search");
        searchLeft = SearchPoints;
        searchPausing = false;
        agent.speed = patrolSpeed * 1.4f;
        MoveTo(SearchPointNear(noiseTarget, 6f));
    }

    private void UpdateSearch(float dt)
    {
        if (searchPausing)
        {
            stateTimer -= dt;
            if (stateTimer > 0f) return;
            searchPausing = false;
            if (--searchLeft <= 0) { EnterPatrol(); return; }
            MoveTo(SearchPointNear(noiseTarget, 6f));
            return;
        }
        if (HasArrived(0.5f))
        {
            searchPausing = true;
            stateTimer = 1.2f;
            Stop();
            if (Random.value < 0.5f) Play("Sniff", sniffClip);
        }
    }

    protected override void Awake()
    {
        base.Awake();
        if (body != null) bodyBase = body.localPosition;
        if (head != null) headBase = head.localRotation;
    }

    protected override void Start()
    {
        base.Start();
        sabotageTimer = Random.Range(sabotageIntervalRange.x, sabotageIntervalRange.y);
        lastPos = transform.position;

        AudioClip hum = AudioLibrary.Pick(SfxFolder("Hum"));
        if (hum == null) hum = humClip;
        if (humSource != null && hum != null)
        {
            humSource.clip = hum;
            humSource.loop = true;
            humSource.Play();
        }
        EnterPatrol();
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (TickRepel()) { UpdateFootsteps(dt); UpdateVisuals(); UpdateAnimator(); return; } // trúng đồ chống quái

        if (!grabbing && PlayerAlive && !TargetHidden && DistanceToPlayer <= killDistance && CanReachPlayer())
        {
            StartCoroutine(Grab());
            return;
        }

        if (!grabbing)
        switch (state)
        {
            case State.Patrol: UpdatePatrol(dt); break;
            case State.Investigate: UpdateInvestigate(); break;
            case State.Lunge: UpdateLunge(dt); break;
            case State.Listen: UpdateListen(dt); break;
            case State.Sabotage: UpdateSabotage(); break;
            case State.Search: UpdateSearch(dt); break;
        }

        UpdateMud();
        UpdateFootsteps(dt);
        UpdateVisuals();
        UpdateAnimator();
    }

    // ================================================================ Trạng thái

    private void EnterPatrol()
    {
        DropCarried(); // bị gián đoạn giữa chừng thì vứt đồ đang vác ngay tại chỗ
        state = State.Patrol;
        SetStateName("Patrol");
        agent.speed = patrolSpeed;
        pausing = false;
        MoveTo(RandomRoomPoint());
        SetHum(true);
    }

    private void UpdatePatrol(float dt)
    {
        sabotageTimer -= dt;
        if (sabotageTimer <= 0f && TryStartSabotage()) return;

        if (pausing)
        {
            stateTimer -= dt;
            if (stateTimer <= 0f)
            {
                pausing = false;
                MoveTo(RandomRoomPoint());
            }
            return;
        }

        if (HasArrived())
        {
            pausing = true;
            stateTimer = Random.Range(patrolPauseRange.x, patrolPauseRange.y);
        }
    }

    private void EnterInvestigate(Vector3 target, float loudness)
    {
        bool wasCalm = state == State.Patrol || state == State.Sabotage;
        state = State.Investigate;
        SetStateName("Investigate");
        noiseTarget = target;
        // Tiếng càng to (bán kính càng lớn) đi càng nhanh
        agent.speed = Mathf.Lerp(patrolSpeed * 1.3f, investigateSpeed, Mathf.InverseLerp(3f, 15f, loudness));
        MoveTo(target);
        SetHum(false);
        if (wasCalm) Alert();
    }

    private void UpdateInvestigate()
    {
        // Tới gần nguồn âm thì khựng lại nín nghe (người chơi gần đó phải nín thở)
        bool close = agent.isOnNavMesh && !agent.pathPending && agent.remainingDistance <= FreezeDistance;
        if (HasArrived(0.6f) || (close && investigatingPlayer)) EnterListen();
    }

    private void EnterLunge(Vector3 target)
    {
        DropCarried();
        state = State.Lunge;
        SetStateName("Lunge");
        noiseTarget = target;
        stateTimer = lungeMaxTime;
        agent.speed = lungeSpeed;
        MoveTo(target);
        SetHum(false);
        Alert();
    }

    private void UpdateLunge(float dt)
    {
        stateTimer -= dt;
        if (HasArrived(0.4f) || stateTimer <= 0f) EnterListen();
    }

    private void EnterListen()
    {
        state = State.Listen;
        SetStateName("Listen");
        stateTimer = Random.Range(listenTimeRange.x, listenTimeRange.y);
        Stop();
        Play("Sniff", sniffClip);
        if (animator != null && Random.value < 0.6f) animator.SetTrigger(SniffHash);
    }

    private void UpdateListen(float dt)
    {
        stateTimer -= dt;
        if (stateTimer > 0f) return;
        // Đã nghe ngóng ngay tại cái tủ có người trốn mà không thấy gì: bỏ cuộc, lờ tiếng ồn quanh tủ đó một lúc
        if (TargetHidden && TargetSpot != null && Vector3.Distance(transform.position, TargetSpot.ExitPosition) < 4f)
        {
            GiveUpOnHidden(25f);
            EnterPatrol();
            return;
        }
        if (investigatingPlayer) { investigatingPlayer = false; EnterSearch(); return; } // hụt người chơi: lục quanh
        fooled.Add((noiseTarget, Time.time)); // tiếng dụ / tiếng lạ mà chẳng có ai: nhớ là bị lừa ở đây
        EnterPatrol();
    }

    // ================================================================ Nghe

    protected override void OnNoiseHeard(NoiseEvent e, float distance)
    {
        if (!PlayerAlive) return;
        if (NearGivenUpSpot(e.position)) return; // quanh cái tủ vừa lục xong: lờ đi (tránh canh tủ mãi)
        if (e.source != null && carried != null && e.source == carried.gameObject) return; // đồ mình đang vác
        // Đồ mình vừa vứt rơi xuống đất: không tự đi điều tra chính nó
        if (e.source != null && lastDropped != null && e.source == lastDropped && Time.time - lastDropTime < 3f) return;

        bool fromPlayer = IsPlayerNoise(e);

        // Đang đi phá thì lờ tiếng nhỏ
        if (state == State.Sabotage && e.radius < sabotageIgnoreBelow && !fromPlayer) return;

        // Quen trò dụ: khu này đã bị lừa đủ lần -> lờ tiếng không phải người chơi
        if (!fromPlayer && FooledNear(e.position) >= FooledLimit)
        {
            if (logStateChanges) Debug.Log($"[BlindWorker] lờ tiếng dụ ở {e.position} (đã bị lừa {FooledNear(e.position)} lần)", this);
            return;
        }

        float lungeRange = state == State.Listen ? lungeTriggerDistance * ListenHearingBoost : lungeTriggerDistance;
        if (fromPlayer && !TargetHidden && Vector3.Distance(transform.position, e.position) <= lungeRange)
        {
            investigatingPlayer = true;
            EnterLunge(e.position);
            return;
        }

        // Đang lao tới thì chỉ cập nhật đích
        if (state == State.Lunge)
        {
            noiseTarget = e.position;
            MoveTo(e.position);
            return;
        }

        investigatingPlayer = fromPlayer;
        EnterInvestigate(e.position, e.radius);
    }

    private bool IsPlayerNoise(NoiseEvent e)
    {
        // Co-op: tiếng của BẤT KỲ người chơi nào -> quay sang lần theo đúng người đó
        foreach (PlayerTarget t in PlayerTarget.All)
        {
            if (t == null || !t.IsAlive) continue;
            bool fromThem = e.source != null && (e.source.transform == t.transform || e.source.transform.IsChildOf(t.transform));
            // Đồ vật người chơi đang cầm / vừa ném vẫn tính là tiếng của người chơi nếu ở sát người chơi
            if (!fromThem && Vector3.Distance(e.position, t.Position) >= 1.5f) continue;
            SetTarget(t);
            return true;
        }
        return false;
    }

    // ================================================================ Phá tiến độ

    private bool TryStartSabotage()
    {
        sabotageTimer = Random.Range(sabotageIntervalRange.x, sabotageIntervalRange.y);

        var windows = new List<Repairable>();
        foreach (Repairable r in FindObjectsByType<Repairable>(FindObjectsSortMode.None))
            if (r.IsRepaired && Near(r.transform.position)) windows.Add(r);

        var items = new List<Rigidbody>();
        foreach (PickableItem p in FindObjectsByType<PickableItem>(FindObjectsSortMode.None))
        {
            if (!p.TryGetComponent(out Rigidbody rb) || rb.isKinematic) continue; // đang bị cầm
            if (Near(p.transform.position)) items.Add(rb);
        }

        // Ưu tiên phá cửa sổ đã sửa (thiệt hại rõ hơn)
        if (windows.Count > 0 && (items.Count == 0 || Random.value < 0.6f))
        {
            targetWindow = windows[Random.Range(0, windows.Count)];
            sabotage = SabotageKind.BreakWindow;
            MoveTo(targetWindow.transform.position - targetWindow.transform.forward * 0.9f);
        }
        else if (items.Count > 0)
        {
            targetItem = items[Random.Range(0, items.Count)];
            sabotage = SabotageKind.StealItem;
            MoveTo(targetItem.position);
        }
        else return false;

        state = State.Sabotage;
        SetStateName("Sabotage:" + sabotage);
        agent.speed = patrolSpeed * 1.2f;
        return true;
    }

    private bool Near(Vector3 p) => (p - transform.position).sqrMagnitude <= sabotageSearchRadius * sabotageSearchRadius;

    private void UpdateSabotage()
    {
        switch (sabotage)
        {
            case SabotageKind.BreakWindow:
                if (targetWindow == null || !targetWindow.IsRepaired) { EnterPatrol(); return; }
                if (smashing) return;
                if (HasArrived(0.5f)) StartCoroutine(SmashWindow(targetWindow));
                break;

            case SabotageKind.StealItem:
                if (targetItem == null || targetItem.isKinematic) { EnterPatrol(); return; } // người chơi nhặt mất
                if ((targetItem.position - transform.position).sqrMagnitude < 1.4f * 1.4f)
                {
                    PickUp(targetItem);
                    targetItem = null;
                    sabotage = SabotageKind.CarryItem;
                    SetStateName("Sabotage:CarryItem");
                    MoveTo(RandomPointAwayFrom(transform.position, hideItemDistance));
                }
                else if (HasArrived(0.5f)) MoveTo(targetItem.position);
                break;

            case SabotageKind.CarryItem:
                if (carried == null) { EnterPatrol(); return; }
                if (HasArrived(0.5f))
                {
                    DropCarried();
                    onSabotage.Invoke();
                    EnterPatrol();
                }
                break;
        }
    }

    private void PickUp(Rigidbody rb)
    {
        carried = rb;
        carriedColliders = rb.GetComponentsInChildren<Collider>();
        foreach (Collider c in carriedColliders) c.enabled = false;
        rb.isKinematic = true;
        rb.transform.SetParent(carryPoint != null ? carryPoint : transform, true);
        rb.transform.localPosition = Vector3.zero;
        Play("Pickup", pickupClip);
    }

    private void DropCarried()
    {
        if (carried == null) return;
        carried.transform.SetParent(null, true);
        // Trả về phòng đang đứng để khi sinh lại nhà thì bị xoá cùng
        if (level != null && level.StartRoom != null) carried.transform.SetParent(level.StartRoom.transform.parent, true);
        foreach (Collider c in carriedColliders) if (c != null) c.enabled = true;
        carried.isKinematic = false;
        carried.AddForce(transform.forward * 1.5f + Vector3.up, ForceMode.VelocityChange);
        lastDropped = carried.gameObject;
        lastDropTime = Time.time;
        carried = null;
        carriedColliders = null;
    }

    // ================================================================ Khác

    /// <summary>Vung búa (animation Smash), vỡ kính đúng lúc búa chạm.</summary>
    private System.Collections.IEnumerator SmashWindow(Repairable window)
    {
        smashing = true;
        Stop();
        FaceTowards(window.transform.position, 9999f);
        if (animator != null) animator.SetTrigger(SmashHash);

        float t = 0f;
        while (t < smashImpactTime)
        {
            t += Time.deltaTime;
            if (window != null) FaceTowards(window.transform.position, 540f);
            yield return null;
        }

        if (window != null && window.IsRepaired)
        {
            window.BreakAgain();
            Play("Smash", smashClip);
            NoiseSystem.Emit(window.transform.position, smashNoiseRadius, NoiseType.Break, gameObject);
            onSabotage.Invoke();
        }
        targetWindow = null;

        yield return new WaitForSeconds(Mathf.Max(0f, smashRecoverTime));
        smashing = false;
        if (state == State.Sabotage) EnterListen();
    }

    private bool grabbing;

    /// <summary>Không có tường / cửa đóng chắn giữa tay hắn và người chơi.</summary>
    private bool CanReachPlayer()
    {
        if (player == null || Mathf.Abs(player.position.y - transform.position.y) > 1.6f) return false;
        Vector3 from = transform.position + Vector3.up * 0.9f, to = player.position + Vector3.up * 0.5f;
        Vector3 d = to - from;
        int mask = ~LayerMask.GetMask("Player", "HeldItem", "Ignore Raycast", "Interactable", "Debris");
        foreach (RaycastHit h in Physics.RaycastAll(from, d.normalized, d.magnitude, mask, QueryTriggerInteraction.Ignore))
        {
            if (h.transform.IsChildOf(transform) || h.transform.IsChildOf(player)) continue;
            if (h.collider.attachedRigidbody != null && !h.collider.attachedRigidbody.isKinematic) continue; // đồ rời không chắn tay
            return false;
        }
        return true;
    }

    /// <summary>Vươn tay dài tóm: khựng lại một nhịp rồi chộp; lùi kịp ra khỏi tầm (hoặc chui tủ) là hụt.</summary>
    private System.Collections.IEnumerator Grab()
    {
        grabbing = true;
        Stop();
        if (animator != null) animator.SetTrigger(SmashHash);
        Play("Alert", alertClip);
        float t = 0f;
        while (t < grabWindup)
        {
            t += Time.deltaTime;
            if (player != null) FaceTowards(player.position, 900f);
            yield return null;
        }
        grabbing = false;
        if (PlayerAlive && !TargetHidden && DistanceToPlayer <= killDistance + grabFollowThrough && CanReachPlayer()) Attack();
        else EnterListen(); // hụt: đứng nghe ngóng chỗ đó
    }

    protected override void OnRepelled(RepelKind kind, Vector3 from, float duration)
    {
        if (grabbing) { StopAllCoroutines(); grabbing = false; smashing = false; } // đang vươn tay chộp: hụt (dừng cả cú đập kính dở)
        if (state != State.Sabotage) EnterPatrol();
    }

    private void Attack()
    {
        Stop();
        FaceTowards(player.position, 9999f);
        Play("Grab", attackClip);
        onAttack.Invoke();
        KillPlayer("Grabbed by the Blind Worker");
        EnterListen();
    }

    private void Alert()
    {
        Play("Alert", alertClip);
        onAlert.Invoke();
    }

    private void UpdateMud()
    {
        Vector3 p = transform.position;
        mudDistance += Vector3.Distance(p, lastPos);
        lastPos = p;
        if (mudDistance < mudCheckDistance) return;
        mudDistance = 0f;

        if (mudCount >= maxMudStains || Random.value > mudChance) return;
        RenovationDirector rd = RenovationDirector.Instance;
        if (rd == null) return;

        Transform parent = level != null && level.StartRoom != null ? level.StartRoom.transform.parent : null;
        if (rd.AddExtraDirt(p, parent) != null) mudCount++;
    }

    private void UpdateFootsteps(float dt)
    {
        float speed = agent.isOnNavMesh ? agent.velocity.magnitude : 0f;
        bool folderSteps = AudioLibrary.Has(SfxFolder("Footsteps"));
        if (speed < 0.3f || (footstepClips.Length == 0 && !folderSteps) || audioSource == null) return;

        footstepTimer -= dt;
        if (footstepTimer > 0f) return;
        footstepTimer = Mathf.Lerp(0.7f, 0.28f, Mathf.InverseLerp(patrolSpeed, lungeSpeed, speed));

        AudioClip clip = folderSteps ? null : footstepClips[Random.Range(0, footstepClips.Length)];
        audioSource.pitch = Random.Range(0.9f, 1.1f);
        PlayAction(audioSource, "Footsteps", clip, footstepVolume); // thư mục Monsters/BlindWorker/Footsteps (trống: clip gán sẵn)
        audioSource.pitch = 1f;
    }

    private void SetHum(bool on)
    {
        if (humSource == null || humSource.clip == null) return;
        if (on && !humSource.isPlaying) humSource.Play();
        else if (!on && humSource.isPlaying) humSource.Stop();
    }

    /// <summary>Tiếng hành động: thư mục Audio/Monsters/&lt;quái&gt;/&lt;action&gt; (trống thì dùng clip gán sẵn).</summary>
    private void Play(string action, AudioClip clip) => PlayAction(audioSource, action, clip);

    private void UpdateVisuals()
    {
        float t = Time.time;
        float speed01 = agent.isOnNavMesh ? Mathf.Clamp01(agent.velocity.magnitude / lungeSpeed) : 0f;

        if (body != null)
            body.localPosition = bodyBase + Vector3.up * (Mathf.Abs(Mathf.Sin(t * 7f)) * 0.04f * (0.3f + speed01));

        // Nghiêng đầu nghe ngóng khi đứng nghe
        if (head != null)
        {
            Quaternion want = state == State.Listen
                ? headBase * Quaternion.Euler(10f, Mathf.Sin(t * 1.3f) * 35f, Mathf.Sin(t * 0.9f) * 18f)
                : headBase * Quaternion.Euler(Mathf.Sin(t * 2f) * 3f, 0f, 0f);
            head.localRotation = Quaternion.Slerp(head.localRotation, want, 1f - Mathf.Exp(-6f * Time.deltaTime));
        }
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        if (gameObject.scene.isLoaded) DropCarried(); // không đụng tới object khi đang đóng scene
    }
}
