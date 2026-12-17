using UnityEngine;

/// <summary>
/// KẺ DƯỚI TẤM PHỦ (cấp KHÓ) - giả làm một món đồ phủ vải bụi giữa các món đồ phủ vải thật.
///  Disguised  Nằm im. Báo hiệu: tấm vải phập phồng như thở, hơi lạnh bốc lên, MÈO RÍT về phía nó (BakerCat).
///             Ai đứng trong 1,6 m quá 2,5 giây, hoặc chạm vào (0,9 m) -> TÓM.
///  Grab       Thanh giãy rất khó (26 lần bấm / 6 giây, mất máu dần). Thoát được -> nó lộ ra rồi bò đi.
///             Hết giờ mà chưa thoát -> chết ("Wrapped up under the dust sheet").
///             ĐỒNG ĐỘI: nhìn vào nó bấm [E] (kéo ra) hoặc dùng đồ chống quái -> người bị tóm được thả.
///  Revealed   Bị lộ (ném đồ trúng / bị kéo / bị xua): vải dựng đứng, rít, rồi BÒ sang chỗ trống khác cách xa người chơi để ẩn lại.
///             Đang bò mà ai chạm vào vẫn bị tóm.
/// Điếc (không nghe tiếng ồn), chỉ cảm nhận người ở sát.
/// </summary>
public class SheetLurker : MonsterBase
{
    private enum State { Disguised, Grab, Revealed }

    private const float TouchDistance = 0.9f, LingerDistance = 1.6f, LingerTime = 2.5f;
    private const float GrabTime = 6f, GrabDps = 8f;
    private const int GrabPresses = 26;

    [SerializeField] private float crawlSpeed = 1.6f;
    [SerializeField] private AudioSource voice;

    public override MonsterTier Tier => MonsterTier.Hard;
    public override float ThreatLevel => state == State.Grab ? 1f : state == State.Revealed ? 0.5f : 0f;
    /// <summary>0 nằm im, 1 lộ ra / đang bò, 2 đang tóm người.</summary>
    public override int NetPose => (int)state;
    public bool IsRevealed => state != State.Disguised;
    /// <summary>Nằm phục một chỗ: không nhận gợi ý đi tuần của đạo diễn / tiếng báo vị trí.</summary>
    public override bool AcceptsNudge => false;

    /// <summary>Dòng nhắc khi nhìn vào nó (đồng đội): chỉ hiện lúc đang tóm người.</summary>
    public string PullPrompt => state == State.Grab ? "Pull them out from under the sheet!" : string.Empty;

    private State state;
    private float linger, revealTimer, mistTimer, noGrabUntil;
    private PlayerTarget lingerTarget, grabbed;

    protected override void Awake()
    {
        base.Awake();
        hearingMultiplier = 0f; // điếc
        if (voice == null)
        {
            voice = gameObject.AddComponent<AudioSource>();
            voice.spatialBlend = 1f;
            voice.rolloffMode = AudioRolloffMode.Linear;
            voice.maxDistance = 18f;
            voice.playOnAwake = false;
        }
    }

    protected override void Start()
    {
        base.Start();
        EnterDisguise();
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (state != State.Grab && TickRepel()) return;
        switch (state)
        {
            case State.Disguised: UpdateDisguised(dt); break;
            case State.Grab: UpdateGrab(); break;
            case State.Revealed: UpdateRevealed(dt); break;
        }
    }

    private void EnterDisguise()
    {
        state = State.Disguised;
        SetStateName("Disguised");
        Stop();
        linger = 0f;
        lingerTarget = null;
    }

    private void UpdateDisguised(float dt)
    {
        mistTimer -= dt;
        if (mistTimer <= 0f)
        {
            mistTimer = Random.Range(6f, 11f);
            PlayAction(voice, "Breath", ProceduralAudio.Whisper(), 0.18f); // thở rất khẽ dưới tấm vải
        }

        PlayerTarget nearest = null;
        float best = float.PositiveInfinity;
        foreach (PlayerTarget t in PlayerTarget.All)
        {
            if (t == null || !t.IsAlive || t.IsHidden) continue;
            Vector3 d = t.Position - transform.position; d.y = 0f;
            if (d.magnitude < best) { best = d.magnitude; nearest = t; }
        }
        if (nearest == null) { linger = 0f; return; }
        if (best <= TouchDistance) { TryGrab(nearest); return; }
        if (best <= LingerDistance)
        {
            if (nearest != lingerTarget) { lingerTarget = nearest; linger = 0f; }
            linger += dt;
            if (linger >= LingerTime) TryGrab(nearest);
        }
        else linger = Mathf.Max(0f, linger - dt);
    }

    private void TryGrab(PlayerTarget who)
    {
        if (who == null || PlayerSafe || Time.time < noGrabUntil) return;
        SetTarget(who);
        bool ok = who.Restrain("Something under the dust sheet has you!", GrabTime, GrabPresses, GrabDps, OnEscaped, OnFailed);
        if (!ok) return;
        grabbed = who;
        state = State.Grab;
        SetStateName("Grab");
        Stop();
        FaceTowards(who.Position, 9999f);
        PlayAction(voice, "Grab", ProceduralAudio.Hiss(), 1f);
        NoiseSystem.Emit(transform.position, 8f, NoiseType.Impact, gameObject);
    }

    private void UpdateGrab()
    {
        if (grabbed == null || !grabbed.IsAlive) { grabbed = null; Reveal(); return; }
        // Giữ người bị tóm sát mình (ở máy họ: PlayerRestraint đã khoá di chuyển)
        FaceTowards(grabbed.Position, 360f);
    }

    private void OnEscaped() { grabbed = null; Reveal(); }

    private void OnFailed()
    {
        PlayerTarget victim = grabbed;
        grabbed = null;
        if (victim != null && victim.IsAlive) victim.Kill("Wrapped up under the dust sheet", this);
        Reveal();
    }

    /// <summary>(Host) Đồng đội kéo người bị tóm ra (bấm E vào nó).</summary>
    public void PullFree(PlayerTarget helper)
    {
        if (state != State.Grab || grabbed == null || helper == grabbed) return;
        grabbed.FreeFromRestraint();
        PlayAction(voice, "Pulled", ProceduralAudio.Hiss(), 0.9f);
    }

    /// <summary>Lộ ra rồi bò sang chỗ khác ẩn lại.</summary>
    private void Reveal()
    {
        state = State.Revealed;
        SetStateName("Revealed");
        revealTimer = 1.2f; // đứng dựng lên rít một nhịp rồi mới bò
        noGrabUntil = Time.time + 4f; // vừa thả người / bị lộ: không tóm lại ngay, cho người chơi kịp chạy
        Stop();
        PlayAction(voice, "Reveal", ProceduralAudio.Hiss(), 0.9f);
    }

    private void UpdateRevealed(float dt)
    {
        if (revealTimer > 0f)
        {
            revealTimer -= dt;
            if (revealTimer <= 0f)
            {
                agent.speed = crawlSpeed;
                PlayerTarget near = PlayerTarget.Nearest(transform.position);
                MoveTo(RandomPointAwayFrom(near != null ? near.Position : transform.position, 10f));
            }
            return;
        }
        // Đang bò: ai chạm vào vẫn bị tóm
        foreach (PlayerTarget t in PlayerTarget.All)
        {
            if (t == null || !t.IsAlive || t.IsHidden) continue;
            Vector3 d = t.Position - transform.position; d.y = 0f;
            if (d.magnitude <= TouchDistance * 0.8f) { TryGrab(t); return; }
        }
        if (HasArrived(0.5f)) EnterDisguise();
    }

    /// <summary>Đồ ném rơi trúng / sát tấm vải: giật mình lộ ra (dù điếc, vẫn cảm được va chạm).</summary>
    protected override void OnNoiseHeard(NoiseEvent e, float distance) { }

    private void OnCollisionEnter(Collision c)
    {
        if (state == State.Disguised && c.rigidbody != null && c.relativeVelocity.magnitude > 2f) Reveal();
    }

    protected override void OnRepelled(RepelKind kind, Vector3 from, float duration)
    {
        if (state == State.Grab && grabbed != null) { grabbed.FreeFromRestraint(); grabbed = null; }
        if (state != State.Revealed) Reveal();
    }

    protected override void OnRelocated(Vector3 floorPoint)
    {
        if (state == State.Grab) return;
        base.OnRelocated(floorPoint);
        EnterDisguise();
    }
}
