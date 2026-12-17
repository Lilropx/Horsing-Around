using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// BỤI BÔNG (cấp DỄ) - một bầy 3..5 cục bụi lăn có mắt (chỉ VFX, không có model). Không gây sát thương, chỉ phá việc:
///  Roam      Lăn lang thang, chít chít.
///  Smudge    Nhớ những chỗ người chơi vừa lau sạch (Dirt.Cleaned) -> lăn tới bôi bẩn lại (RenovationDirector.AddExtraDirt).
///            Tối đa MaxSmudges vết mỗi bầy. Thỉnh thoảng cũng để lại vệt bụi ở chỗ lăn qua.
///  Scatter   Bị đèn pin soi -> chạy tán loạn khỏi người soi.
///  Bị QUÉT   Người cầm cây lau ở sát bầy (1,4 m) -> cả bầy tan thành bụi (chết; MonsterDirector cho xuất hiện lại sau).
/// </summary>
public class DustBunny : MonsterBase
{
    private enum State { Roam, Smudge, Scatter }

    private const int MaxSmudges = 6;
    private const float SweepRadius = 1.4f;
    private const float MemorySeconds = 90f;

    [SerializeField] private float rollSpeed = 2.4f;
    [SerializeField] private float scatterSpeed = 4.5f;
    [SerializeField] private LayerMask beamOccluders = 1;
    [SerializeField] private AudioSource voice;

    public override MonsterTier Tier => MonsterTier.Easy;

    /// <summary>Một cú búa / một món ném trúng là cả bầy tan (giống bị quét).</summary>
    public override float MaxHealth => 1f;

    protected override void KnockOut()
    {
        SpawnPoof();
        base.KnockOut();
    }
    public override float ThreatLevel => 0f;
    public override int NetPose => state == State.Scatter ? 1 : 0;

    private State state;
    private float stateTimer, squeakTimer, litTimer;
    private int smudges;
    private Vector3 smudgeAt;
    private readonly List<(Vector3 pos, float at)> cleaned = new List<(Vector3, float)>();

    protected override void Awake()
    {
        base.Awake();
        if (voice == null)
        {
            voice = gameObject.AddComponent<AudioSource>();
            voice.spatialBlend = 1f;
            voice.rolloffMode = AudioRolloffMode.Linear;
            voice.maxDistance = 14f;
            voice.playOnAwake = false;
        }
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        Dirt.Cleaned += OnDirtCleaned;
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        Dirt.Cleaned -= OnDirtCleaned;
    }

    private void OnDirtCleaned(Vector3 p) => cleaned.Add((p, Time.time));

    protected override void Start()
    {
        base.Start();
        EnterRoam();
    }

    private void Update()
    {
        if (TickRepel()) return;
        float dt = Time.deltaTime;

        if (Swept()) return;

        squeakTimer -= dt;
        if (squeakTimer <= 0f)
        {
            squeakTimer = Random.Range(3f, 7f);
            PlayAction(voice, "Squeak", ProceduralAudio.Skitter(), 0.35f);
        }

        // Bị soi đèn: 0,3 s là chạy tán loạn
        PlayerTarget shiner = null;
        foreach (PlayerTarget t in PlayerTarget.All)
            if (t != null && t.IsAlive && t.IsIlluminating(transform.position + Vector3.up * 0.2f, beamOccluders)) { shiner = t; break; }
        litTimer = shiner != null ? litTimer + dt : 0f;
        if (shiner != null && litTimer > 0.3f && state != State.Scatter) EnterScatter(shiner.Position);

        switch (state)
        {
            case State.Roam: UpdateRoam(dt); break;
            case State.Smudge: UpdateSmudge(); break;
            case State.Scatter: UpdateScatter(dt); break;
        }
    }

    /// <summary>Người cầm cây lau ở sát -> cả bầy tan (chết).</summary>
    private bool Swept()
    {
        foreach (PlayerTarget t in PlayerTarget.All)
        {
            if (t == null || !t.IsAlive || !t.HoldsMop) continue;
            Vector3 d = t.Position - transform.position; d.y = 0f;
            if (d.magnitude > SweepRadius) continue;
            NetSfx.Shared("Monsters/DustBunny/Poof", "Pop", transform.position + Vector3.up * 0.2f, 0.8f, 14f, 0.1f);
            SpawnPoof();
            Debug.Log("[DustBunny] bị quét tan", this);
            Destroy(gameObject);
            return true;
        }
        return false;
    }

    private void EnterRoam()
    {
        state = State.Roam;
        SetStateName("Roam");
        agent.speed = rollSpeed;
        stateTimer = Random.Range(10f, 18f);
        MoveTo(RandomRoomPoint());
    }

    private void UpdateRoam(float dt)
    {
        stateTimer -= dt;
        if (HasArrived(0.5f))
        {
            if (smudges < MaxSmudges && Random.value < 0.2f) Smear(transform.position); // vệt bụi chỗ lăn qua
            MoveTo(RandomRoomPoint());
        }
        if (stateTimer > 0f) return;
        stateTimer = Random.Range(10f, 18f);
        cleaned.RemoveAll(c => Time.time - c.at > MemorySeconds);
        if (smudges >= MaxSmudges || cleaned.Count == 0) return;
        smudgeAt = cleaned[Random.Range(0, cleaned.Count)].pos;
        state = State.Smudge;
        SetStateName("Smudge");
        MoveTo(smudgeAt);
    }

    private void UpdateSmudge()
    {
        if (!HasArrived(0.6f)) return;
        Smear(smudgeAt);
        cleaned.RemoveAll(c => (c.pos - smudgeAt).sqrMagnitude < 1f);
        EnterRoam();
    }

    private void EnterScatter(Vector3 from)
    {
        state = State.Scatter;
        SetStateName("Scatter");
        agent.speed = scatterSpeed;
        stateTimer = 3f;
        MoveTo(RandomPointAwayFrom(from, 8f));
        PlayAction(voice, "Squeak", ProceduralAudio.Skitter(), 0.7f);
    }

    private void UpdateScatter(float dt)
    {
        stateTimer -= dt;
        if (stateTimer <= 0f || HasArrived(0.5f)) EnterRoam();
    }

    private void Smear(Vector3 p)
    {
        RenovationDirector rd = RenovationDirector.Instance;
        if (rd == null) return;
        Transform parent = level != null && level.StartRoom != null ? level.StartRoom.transform.parent : null;
        if (rd.AddExtraDirt(p, parent) != null) smudges++;
    }

    private void SpawnPoof()
    {
        var go = new GameObject("DustPoof");
        go.transform.position = transform.position + Vector3.up * 0.25f;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false; main.playOnAwake = false; main.duration = 0.5f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.25f);
        main.startColor = new Color(0.62f, 0.58f, 0.52f, 0.85f);
        main.gravityModifier = -0.05f;
        var em = ps.emission; em.rateOverTime = 0f;
        var shape = ps.shape; shape.shapeType = ParticleSystemShapeType.Sphere; shape.radius = 0.4f;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = DustBunnyVisual.FluffMaterial;
        ps.Emit(60);
        Destroy(go, 2f);
    }
}

