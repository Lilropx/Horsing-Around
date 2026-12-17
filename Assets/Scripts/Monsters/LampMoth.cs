using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// BƯỚM ĐÈN (cấp TRUNG BÌNH) - bầy bướm đêm (chỉ VFX). Không giết, nhưng làm MÙ:
///  Drift    Lượn chậm trong nhà.
///  Attract  Có người rọi đèn pin TRÚNG bầy (trong 14 m) hoặc bật đèn pin đứng gần (6 m) -> bay tới người đó.
///  Latched  Tới sát mặt -> BÁM MẶT: màn hình người đó bị bướm che 35% -> 75% (MothCover), đèn pin bị hút dần.
///           Phủi: tự bấm [E] 5 lần, hoặc đồng đội nhìn vào người đó bấm [E] (MothBrushTarget) -> BrushOff.
///  Flee     Bị phủi / bị đồ chống quái xua -> bay đi, 20 giây không bị đèn hút.
/// Xung đột với Shade: cần đèn để khỏi bị Shade bắt, nhưng đèn lại gọi bướm.
/// </summary>
public class LampMoth : MonsterBase
{
    private enum State { Drift, Attract, Latched, Flee }

    private const float BeamRange = 14f, NearLightRange = 6f, LatchDistance = 1.3f;
    private const float FleeCooldown = 20f, DrainPerSecond = 1.2f;

    [SerializeField] private float driftSpeed = 1.8f;
    [SerializeField] private float flySpeed = 5f;
    [SerializeField] private LayerMask beamOccluders = 1;
    [SerializeField] private AudioSource voice;

    private static readonly List<LampMoth> Swarms = new List<LampMoth>();

    public override MonsterTier Tier => MonsterTier.Medium;
    public override float ThreatLevel => state == State.Attract ? 0.6f : state == State.Latched ? 0.9f : 0f;
    public override int NetPose => (int)state;
    public PlayerTarget LatchedOn => state == State.Latched ? target : null;

    private State state;
    private float timer, checkTimer, drainTimer, calmUntil;

    protected override void Awake()
    {
        base.Awake();
        if (voice == null)
        {
            voice = gameObject.AddComponent<AudioSource>();
            voice.spatialBlend = 1f;
            voice.rolloffMode = AudioRolloffMode.Linear;
            voice.maxDistance = 16f;
            voice.loop = true;
            voice.playOnAwake = false;
        }
    }

    protected override void OnEnable() { base.OnEnable(); Swarms.Add(this); }

    protected override void OnDisable()
    {
        base.OnDisable();
        Swarms.Remove(this);
        if (state == State.Latched && target != null) target.SetMoths(false);
    }

    protected override void Start()
    {
        base.Start();
        AudioClip c = AudioLibrary.Pick(SfxFolder("Flutter"), () => ProceduralAudio.WingBuzz());
        if (c != null) { voice.clip = c; voice.volume = 0.35f; voice.Play(); }
        EnterDrift();
    }

    /// <summary>(Host) Bướm trên mặt người chơi có client id này vừa bị phủi.</summary>
    public static void BrushOff(ulong clientId)
    {
        foreach (LampMoth m in Swarms.ToArray())
            if (m != null && m.state == State.Latched && m.target != null && m.target.ClientId == clientId) m.Release(true);
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (state != State.Latched && TickRepel()) return;

        switch (state)
        {
            case State.Drift:
                if (HasArrived(0.5f)) MoveTo(RandomRoomPoint());
                LookForLight(dt);
                break;
            case State.Attract: UpdateAttract(); break;
            case State.Latched: UpdateLatched(dt); break;
            case State.Flee:
                timer -= dt;
                if (timer <= 0f || HasArrived(0.5f)) EnterDrift();
                break;
        }
    }

    private void EnterDrift()
    {
        state = State.Drift;
        SetStateName("Drift");
        if (!agent.enabled) { agent.enabled = true; if (NavMeshSnap(out Vector3 p)) agent.Warp(p); }
        agent.speed = driftSpeed;
        MoveTo(RandomRoomPoint());
    }

    private bool NavMeshSnap(out Vector3 p)
    {
        bool ok = UnityEngine.AI.NavMesh.SamplePosition(transform.position, out UnityEngine.AI.NavMeshHit h, 3f, agent.areaMask);
        p = ok ? h.position : transform.position;
        return ok;
    }

    private void LookForLight(float dt)
    {
        if (Time.time < calmUntil) return;
        checkTimer -= dt;
        if (checkTimer > 0f) return;
        checkTimer = 0.3f;
        Vector3 body = transform.position + Vector3.up * 1.2f;
        foreach (PlayerTarget t in PlayerTarget.All)
        {
            if (t == null || !t.IsAlive || t.IsHidden) continue;
            float d = Vector3.Distance(t.Position, transform.position);
            bool beam = d <= BeamRange && t.IsIlluminating(body, beamOccluders);
            bool near = d <= NearLightRange && FlashlightOn(t) && !Physics.Linecast(body, t.EyePosition, occlusionMask, QueryTriggerInteraction.Ignore);
            if (!beam && !near) continue;
            SetTarget(t);
            state = State.Attract;
            SetStateName("Attract");
            agent.speed = flySpeed;
            timer = 12f;
            PlayAction(voice, "Swarm", ProceduralAudio.WingBuzz(), 0.8f);
            return;
        }
    }

    private static bool FlashlightOn(PlayerTarget t)
    {
        if (t.IsLocal) return t.TryGetComponent(out Flashlight f) && f.IsOn;
        return t.TryGetComponent(out NetPlayerAvatar a) && a.FlashOn;
    }

    private void UpdateAttract()
    {
        timer -= Time.deltaTime;
        if (target == null || !target.IsAlive || target.IsHidden || timer <= 0f || !FlashlightOn(target)) { EnterDrift(); return; }
        MoveTo(target.Position);
        Vector3 d = target.Position - transform.position; d.y = 0f;
        if (d.magnitude <= LatchDistance) Latch();
    }

    private void Latch()
    {
        state = State.Latched;
        SetStateName("Latched");
        agent.enabled = false;
        target.SetMoths(true);
        drainTimer = 0f;
        Debug.Log("[LampMoth] bám mặt người chơi", this);
    }

    private void UpdateLatched(float dt)
    {
        if (target == null || !target.IsAlive || target.IsHidden) { Release(false); return; }
        // Bầy bám quanh đầu người đó (người khác nhìn thấy)
        transform.position = target.EyePosition - Vector3.up * 1.4f;
        drainTimer += dt;
        if (drainTimer >= 1f) { drainTimer = 0f; target.DrainFlashlight(DrainPerSecond); }
    }

    /// <summary>Rời mặt người chơi (phủi / người đó chết / chui tủ) rồi bay đi.</summary>
    private void Release(bool brushed)
    {
        if (target != null) target.SetMoths(false);
        if (brushed) PlayAction(voice, "Scatter", ProceduralAudio.WingBuzz(), 0.9f);
        calmUntil = Time.time + FleeCooldown;
        Vector3 from = target != null ? target.Position : transform.position;
        agent.enabled = true;
        if (NavMeshSnap(out Vector3 p)) agent.Warp(p);
        state = State.Flee;
        SetStateName("Flee");
        agent.speed = flySpeed;
        timer = 5f;
        MoveTo(RandomPointAwayFrom(from, 10f));
    }

    protected override void OnRepelled(RepelKind kind, Vector3 from, float duration)
    {
        if (state == State.Latched) Release(true);
        calmUntil = Time.time + FleeCooldown;
    }

    /// <summary>Đang lơ lửng bám mặt: không dịch chỗ.</summary>
    protected override void OnRelocated(Vector3 floorPoint)
    {
        if (state == State.Latched) return;
        base.OnRelocated(floorPoint);
        EnterDrift();
    }
}

