using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// THE SHADE — quái sợ ánh sáng.
///
///  Dormant     Ẩn. Đếm thời gian người chơi đứng trong TỐI (không đèn phòng, không bật đèn pin).
///              Đủ darkTimeToTrigger giây (sanity càng thấp càng nhanh) -> Flicker.
///  Flicker     Đèn quanh người chơi chập chờn, tiếng thì thầm (trừ sanity).
///              Người chơi ra chỗ sáng / bật đèn pin -> nó lui về Dormant.
///              Hết flickerPhaseTime mà vẫn trong tối -> Extinguish.
///  Extinguish  Lần lượt phá từng đèn còn sáng quanh người chơi (chập chờn rồi tắt hẳn).
///              Hết đèn trong extinguishRadius -> Hunt.
///  Hunt        Hiện hình trong bóng tối và truy đuổi. Người chơi không bật được công tắc.
///              Chạm người chơi = chết. Đứng vào vùng đèn phòng -> nó phá đèn đó.
///              Bị đèn pin chiếu trúng banishExposure giây -> Banished.
///  Banished    Biến mất reappearDelay giây rồi hiện lại gần người chơi, tiếp tục Hunt.
///  Reset cầu dao (PowerSystem.PowerRestored) -> tan biến, về Dormant với thời gian ân hạn.
///
/// Chơi đơn: chỉ tính bóng tối. (Co-op sau này: cộng thêm điều kiện ở xa đồng đội.)
/// </summary>
public class ShadeMonster : MonsterBase
{
    private enum Phase { Dormant, Flicker, Extinguish, Hunt, Banished }

    [Header("Kích hoạt")]
    [Tooltip("Số giây đứng trong tối để bắt đầu (X giây)")]
    [SerializeField] private float darkTimeToTrigger = 12f;
    [Tooltip("Sanity thấp thì thời gian trên rút ngắn tới mức này (x0.5 = nhanh gấp đôi)")]
    [SerializeField, Range(0.1f, 1f)] private float lowSanityTimerScale = 0.5f;
    [Tooltip("Không hoạt động trong khoảng này đầu màn")]
    [SerializeField] private float startGrace = 20f;
    [Tooltip("Không hoạt động trong khoảng này sau khi reset cầu dao")]
    [SerializeField] private float graceAfterReset = 30f;
    [SerializeField] private float playerChestHeight = 1.2f;

    [Header("Giai đoạn chập chờn")]
    [SerializeField] private float flickerPhaseTime = 6f;
    [SerializeField] private float flickerInterval = 1.5f;
    [SerializeField] private float flickerRadius = 14f;
    [SerializeField] private float whisperSanityDamage = 3f;

    [Header("Giai đoạn tắt đèn")]
    [SerializeField] private float extinguishInterval = 2.5f;
    [SerializeField] private float extinguishRadius = 14f;
    [Tooltip("Đèn chập chờn bao lâu trước khi tắt hẳn")]
    [SerializeField] private float lightDeathFlicker = 0.9f;
    [SerializeField] private float lightKillSanityDamage = 4f;

    [Header("Truy đuổi")]
    [SerializeField] private float huntSpeed = 5.5f;
    [SerializeField] private float killDistance = 1.1f;
    [SerializeField] private float appearMinDistance = 8f;
    [SerializeField] private float appearMaxDistance = 16f;
    [Tooltip("Bị đèn pin đuổi đi thì bao lâu sau xuất hiện lại (X giây)")]
    [SerializeField] private float reappearDelay = 8f;
    [Tooltip("Phải bị chiếu liên tục bao lâu mới biến mất")]
    [SerializeField] private float banishExposure = 0.35f;
    [Tooltip("% pin đèn pin mất thêm mỗi lần đuổi nó đi")]
    [SerializeField] private float banishBatteryCost = 4f;
    [SerializeField] private float litLightKillRadius = 7f;
    [Tooltip("Người chơi trốn trong tủ: nó lục quanh bao lâu rồi bỏ đi")]
    [SerializeField] private float searchTime = 6f;
    [Tooltip("Bỏ đi thì lâu hơn reappearDelay bao nhiêu lần mới quay lại")]
    [SerializeField] private float searchGiveUpDelayScale = 1.5f;
    [SerializeField] private LayerMask beamOccluders = 1;

    [Header("Visual")]
    [SerializeField] private Transform model;
    [SerializeField] private float appearTime = 0.6f;

    [Header("Âm thanh (để trống thì bỏ qua)")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip whisperClip;
    [SerializeField] private AudioClip appearClip;
    [SerializeField] private AudioClip banishClip;
    [SerializeField] private AudioClip lightPopClip;

    [Header("Events")]
    public UnityEvent onWhisper;
    public UnityEvent onLightKilled;
    public UnityEvent onAppear;
    public UnityEvent onBanished;
    public UnityEvent onKill;
    public UnityEvent onDissolve; // reset cầu dao

    public bool IsManifested => phase == Phase.Hunt;
    public float DarkTimer => darkTimer;

    private Phase phase = Phase.Dormant;
    private float darkTimer;
    private float graceTimer;
    private float phaseTimer;
    private float actionTimer;
    private float repathTimer;
    private float exposure;
    private float searchTimer;
    private bool killingLight;
    private bool warnedHunt;

    private PlayerTarget illuminator; // người vừa chiếu đèn pin vào nó (co-op: ai chiếu cũng được)
    private PowerSystem power;
    private Vector3 modelScale = Vector3.one;
    private Coroutine appearRoutine;

    public override void Init(LevelGenerator levelGenerator, Transform playerTransform)
    {
        base.Init(levelGenerator, playerTransform);
    }

    /// <summary>Thời gian ân hạn đầu màn (LevelPlan: căn nhà dạy bóng tối cho lâu hơn). Gọi trước khi Shade thức.</summary>
    public void SetStartGrace(float seconds) => startGrace = Mathf.Max(0f, seconds);

    public override void OnDormant() => SetVisible(false); // Shade ngủ = vô hình

    /// <summary>Phòng an toàn luôn sáng: Shade không săn được trong đó.</summary>
    protected override bool RespectsSafeRoom => !relentless;

    // ================================================================ Hết giờ ca làm (HouseClock): cả nhà tối, Shade săn không ngừng

    private bool relentless;
    /// <summary>Đang săn không ngừng (nhà đã tắt hết đèn).</summary>
    public bool IsRelentless => relentless;

    /// <summary>
    /// Host: nhà tắt hết đèn. Shade thức (kể cả đang ngủ ở neo), hiện hình săn ngay; phòng an toàn không chặn,
    /// reset cầu dao không xua được, bị đèn pin đuổi thì quay lại nhanh hơn.
    /// </summary>
    public void Unleash()
    {
        relentless = true;
        if (TryGetComponent(out MonsterAnchor anchor) && anchor.IsDormant) anchor.Wake("hết giờ ca làm");
        enabled = true;
        graceTimer = 0f;
        darkTimer = 0f;
        unleashPending = true;
    }

    private bool unleashPending;
    private float windupTimer;
    private const float RelentlessWindup = 2.5f;
    /// <summary>Nhà tối hẳn: hiện hình xa hơn bình thường (m) để thành một cuộc rượt đuổi, không phải bắt ngay.</summary>
    private const float RelentlessAppearMin = 14f, RelentlessAppearMax = 24f;

    public override float ThreatLevel => phase == Phase.Hunt ? 1f : phase == Phase.Extinguish ? 0.55f : 0f;

    /// <summary>Bóng tối: búa / đồ ném xuyên qua, chỉ ánh sáng mới có tác dụng.</summary>
    public override bool CanBeHit => false;

    /// <summary>Model gốc (ShadeHallucinations nhân bản làm bóng ma giả).</summary>
    public Transform ModelTemplate => model;

    protected override void Awake()
    {
        base.Awake();
        if (!TryGetComponent(out ShadeHallucinations _)) gameObject.AddComponent<ShadeHallucinations>(); // ảo giác khi sanity thấp
        if (model != null)
        {
            modelScale = model.localScale;
            modelBasePos = model.localPosition;
            modelBaseRot = model.localRotation;
        }
    }

    protected override void Start()
    {
        base.Start();

        HookPower();

        graceTimer = startGrace;
        SetVisible(false);
        EnterPhase(Phase.Dormant);
    }

    // Đăng ký theo OnEnable/OnDisable (không chỉ ở Start): Shade bị tắt rồi bật lại (cảnh chết online, MonsterAnchor)
    // vẫn tan biến khi reset cầu dao.
    private bool powerHooked;

    private void HookPower()
    {
        if (powerHooked) return;
        if (power == null) power = PowerSystem.Instance;
        if (power == null) return;
        power.PowerRestored += OnPowerRestored;
        powerHooked = true;
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        HookPower();
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        if (power != null && powerHooked) power.PowerRestored -= OnPowerRestored;
        powerHooked = false;
        if (power != null && phase == Phase.Hunt) power.SwitchesLocked = false;
    }

    private void Update()
    {
        if (!PlayerAlive)
        {
            if (phase == Phase.Hunt || phase == Phase.Banished) Dissolve(false);
            return;
        }

        float dt = Time.deltaTime;
        if (unleashPending && player != null)
        {
            unleashPending = false;
            if (phase != Phase.Hunt) { StopAllCoroutines(); killingLight = false; Manifest(); }
        }
        switch (phase)
        {
            case Phase.Dormant: UpdateDormant(dt); break;
            case Phase.Flicker: UpdateFlicker(dt); break;
            case Phase.Extinguish: UpdateExtinguish(dt); break;
            case Phase.Hunt: UpdateHunt(dt); break;
            case Phase.Banished: UpdateBanished(dt); break;
        }

        UpdatePose(dt);
    }

    // ================================================================ Dáng đi (model không có animation)

    private Vector3 modelBasePos;
    private Quaternion modelBaseRot;
    private float lean;
    private float jitterTimer;
    private Vector3 jitter;

    /// <summary>Đổ người về phía trước khi lao tới, nhún nhẹ, thỉnh thoảng giật cục như lỗi hình.</summary>
    private void UpdatePose(float dt)
    {
        if (model == null || !model.gameObject.activeSelf || appearRoutine != null) return;

        float speed01 = agent.isOnNavMesh ? Mathf.Clamp01(agent.velocity.magnitude / Mathf.Max(0.1f, huntSpeed)) : 0f;
        lean = Mathf.Lerp(lean, speed01 * 16f, 1f - Mathf.Exp(-6f * dt));

        jitterTimer -= dt;
        if (jitterTimer <= 0f)
        {
            bool glitch = Random.value < 0.25f;
            jitter = glitch ? new Vector3(Random.Range(-6f, 6f), Random.Range(-10f, 10f), Random.Range(-6f, 6f)) : Vector3.zero;
            jitterTimer = glitch ? Random.Range(0.04f, 0.1f) : Random.Range(0.3f, 1.2f);
        }

        float t = Time.time;
        float bob = Mathf.Sin(t * 9f) * 0.04f * speed01 + Mathf.Sin(t * 1.3f) * 0.02f;
        model.localPosition = modelBasePos + Vector3.up * bob;
        model.localRotation = modelBaseRot * Quaternion.Euler(lean + jitter.x, jitter.y, Mathf.Sin(t * 4.5f) * 3f * speed01 + jitter.z);
    }

    // ================================================================ Hiệu ứng khói

    [Header("Hiệu ứng khói (tan biến / xuất hiện)")]
    [SerializeField] private Material smokeMaterial;
    [SerializeField] private int vanishParticles = 110;
    [SerializeField] private int appearParticles = 40;

    private void PlayVanishFx()
    {
        if (model == null || !model.gameObject.activeSelf) return;

        ParticleSystem ps = CreateSmoke("ShadeVanishFX", 1.5f, new Vector2(0.25f, 1.6f), -0.25f);
        Renderer body = model.GetComponentInChildren<Renderer>();
        ParticleSystem.ShapeModule shape = ps.shape;
        if (body is MeshRenderer mr)
        {
            shape.shapeType = ParticleSystemShapeType.MeshRenderer;
            shape.meshRenderer = mr;
        }
        else if (body is SkinnedMeshRenderer smr)
        {
            shape.shapeType = ParticleSystemShapeType.SkinnedMeshRenderer;
            shape.skinnedMeshRenderer = smr;
        }
        else
        {
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(0.6f, 2f, 0.3f);
            shape.position = Vector3.up;
        }
        ps.Emit(vanishParticles);
        Destroy(ps.gameObject, 3f);
    }

    private void PlayAppearFx()
    {
        ParticleSystem ps = CreateSmoke("ShadeAppearFX", 1.2f, new Vector2(0.4f, 1.2f), -0.6f);
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = 0.6f;
        shape.rotation = new Vector3(-90f, 0f, 0f); // nằm trên sàn, khói bốc lên
        ps.transform.position = transform.position + Vector3.up * 0.05f;
        ps.Emit(appearParticles);
        Destroy(ps.gameObject, 3f);
    }

    private ParticleSystem CreateSmoke(string name, float lifetime, Vector2 speed, float gravity)
    {
        var go = new GameObject(name);
        go.transform.SetPositionAndRotation(transform.position, transform.rotation);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(lifetime * 0.5f, lifetime);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed.x, speed.y);
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.32f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        // Xám xanh (không đen tuyền) để vẫn thấy khói trên nền phòng tối / dưới đèn pin
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.12f, 0.13f, 0.17f, 0.95f), new Color(0.32f, 0.34f, 0.42f, 0.8f));
        main.gravityModifier = gravity; // âm = bay lên
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 300;

        ParticleSystem.EmissionModule emission = ps.emission;
        emission.rateOverTime = 0f;

        var fade = new Gradient();
        fade.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) });
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        col.color = fade;

        ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.7f, 1f, 1.6f));

        ParticleSystem.NoiseModule noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.7f;
        noise.frequency = 1.1f;

        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        if (smokeMaterial != null) r.sharedMaterial = smokeMaterial;
        return ps;
    }

    // ================================================================ Giai đoạn

    private void EnterPhase(Phase p)
    {
        phase = p;
        SetStateName(p.ToString());
    }

    private void UpdateDormant(float dt)
    {
        if (graceTimer > 0f)
        {
            graceTimer -= dt;
            return;
        }
        if (relentless) { Manifest(); return; } // nhà tối hẳn: không cần đếm bóng tối

        if (TargetHidden) return; // trốn trong tủ: nó không lần ra được, đồng hồ đứng yên

        if (PlayerInDark()) darkTimer += dt;
        else darkTimer = Mathf.Max(0f, darkTimer - dt * 2f);

        if (darkTimer >= TriggerTime())
        {
            EnterPhase(Phase.Flicker);
            phaseTimer = flickerPhaseTime;
            actionTimer = 0f;
        }
    }

    private void UpdateFlicker(float dt)
    {
        if (!PlayerInDark())
        {
            // Người chơi ra chỗ sáng: nó lui lại (nhưng nhớ một nửa)
            darkTimer = TriggerTime() * 0.5f;
            EnterPhase(Phase.Dormant);
            return;
        }

        phaseTimer -= dt;
        actionTimer -= dt;
        if (actionTimer <= 0f)
        {
            actionTimer = flickerInterval;
            FlickerAround(player.position, flickerRadius);
            Play("Whisper", whisperClip);
            onWhisper.Invoke();
            if (target != null) target.DamageSanity(whisperSanityDamage);
        }

        if (phaseTimer <= 0f)
        {
            EnterPhase(Phase.Extinguish);
            actionTimer = 0f;
        }
    }

    private void UpdateExtinguish(float dt)
    {
        if (PlayerSafe) { Dissolve(false); return; }
        UpdateExtinguishInner(dt);
    }

    private void UpdateExtinguishInner(float dt)
    {
        if (killingLight) return;

        actionTimer -= dt;
        if (actionTimer > 0f) return;
        actionTimer = extinguishInterval;

        Light target = power != null ? power.NearestAliveLight(player.position, extinguishRadius) : null;
        if (target != null) StartCoroutine(KillLightRoutine(target));
        else Manifest();
    }

    private void UpdateHunt(float dt)
    {
        // Người chơi chạy vào phòng an toàn: bóng tối không theo vào được
        if (PlayerSafe)
        {
            Dissolve(false);
            return;
        }
        UpdateHuntInner(dt);
    }

    private void UpdateHuntInner(float dt)
    {
        // Đèn pin chiếu trúng -> biến mất
        Vector3 chest = transform.position + Vector3.up * 1.3f;
        illuminator = FindIlluminator(chest);
        if (illuminator != null) exposure += dt;
        else exposure = Mathf.Max(0f, exposure - dt);

        if (exposure >= banishExposure)
        {
            Banish();
            return;
        }

        // Vừa hiện hình (nhà tối hẳn): đứng yên nhìn người chơi, gào, chưa đuổi
        if (windupTimer > 0f)
        {
            windupTimer -= dt;
            Stop();
            if (player != null) FaceTowards(player.position, 540f);
            if (windupTimer <= 0f) repathTimer = 0f;
            return;
        }

        // Người chơi trốn trong tủ: nó tới lục quanh tủ một lúc rồi bỏ đi
        if (TargetHidden)
        {
            HidingSpot spot = TargetSpot;
            agent.speed = huntSpeed * 0.5f;
            repathTimer -= dt;
            if (repathTimer <= 0f)
            {
                repathTimer = 0.5f;
                MoveTo(spot.ExitPosition);
            }

            // Đếm thời gian lục tủ chủ yếu khi đã tới gần; ở xa chỉ đếm chậm (phòng khi không tới được)
            float distToSpot = Vector3.Distance(transform.position, spot.ExitPosition);
            searchTimer += dt * (distToSpot <= 2.5f ? 1f : 0.25f);
            if (searchTimer >= searchTime) GiveUpSearch();
            return;
        }
        searchTimer = 0f;

        // Đứng trong vùng đèn phòng -> phá đèn đó trước
        if (!killingLight && SafeLight.IsLit(chest, false) && power != null)
        {
            Light l = power.NearestAliveLight(transform.position, litLightKillRadius);
            if (l != null)
            {
                Stop();
                StartCoroutine(KillLightRoutine(l));
                return;
            }
        }
        if (killingLight) return;

        if (DistanceToPlayer <= killDistance && ClearPathToTarget(1.2f)) // không bắt xuyên tường
        {
            Play("Appear", appearClip);
            onKill.Invoke();
            KillPlayer("Taken by the darkness");
            // Không tan biến: cảnh chết (DeathCinematic) cần nó hiện hình lao tới
            return;
        }

        agent.speed = huntSpeed;
        repathTimer -= dt;
        if (repathTimer <= 0f)
        {
            repathTimer = 0.25f;
            MoveTo(player.position);
        }
    }

    private void UpdateBanished(float dt)
    {
        phaseTimer -= dt;
        if (phaseTimer <= 0f) Manifest();
    }

    // ================================================================ Hành động

    private void Manifest()
    {
        Vector3 pos = FindAppearPoint();
        agent.Warp(pos);
        FaceTowards(player.position, 9999f);
        SetVisible(true);
        exposure = 0f;
        repathTimer = 0f;
        EnterPhase(Phase.Hunt);
        // Nhà tối hẳn: hiện hình ở xa, đứng gào báo hiệu rồi mới đuổi (người chơi kịp chạy / rọi đèn)
        windupTimer = relentless ? RelentlessWindup : 0f;
        if (relentless) Stop();

        if (power != null) power.SwitchesLocked = true;
        Play("Appear", appearClip);
        onAppear.Invoke();

        if (!warnedHunt)
        {
            warnedHunt = true;
            TargetToast("Something moves in the dark... shine your flashlight at it!", 4f);
        }
    }

    /// <summary>Đồ chống quái (ánh chớp, thánh giá...): đang hiện hình / đang dập đèn thì tan biến như bị rọi đèn (không tốn pin ai).</summary>
    protected override void OnRepelled(RepelKind kind, Vector3 from, float duration)
    {
        // Mới chập chờn (chưa hiện hình): lui về như khi người chơi ra chỗ sáng. Trước đây vào Banished -> 8 giây sau
        // hiện hình săn luôn, tức là dùng đồ chống quái lúc này còn làm tình hình tệ hơn.
        if (phase == Phase.Flicker)
        {
            darkTimer = TriggerTime() * 0.5f;
            EnterPhase(Phase.Dormant);
            return;
        }
        if (phase == Phase.Hunt || phase == Phase.Extinguish)
        {
            illuminator = null;
            Banish();
        }
    }

    private void Banish()
    {
        PlayVanishFx(); // tan thành khói (chỉ khi đang hiện hình)
        SetVisible(false);
        Stop();
        exposure = 0f;
        if (illuminator != null) illuminator.DrainFlashlight(banishBatteryCost);

        EnterPhase(Phase.Banished);
        phaseTimer = relentless ? reappearDelay * 0.5f : reappearDelay;
        Play("Banish", banishClip);
        onBanished.Invoke();
        TargetToast("It recoiled from the light... reset the fuse box!", 3f);
    }

    /// <summary>Lục tủ không thấy ai: biến mất, lâu hơn bình thường mới quay lại.</summary>
    private void GiveUpSearch()
    {
        PlayVanishFx(); // tan thành khói (chỉ khi đang hiện hình)
        SetVisible(false);
        Stop();
        searchTimer = 0f;
        EnterPhase(Phase.Banished);
        phaseTimer = reappearDelay * searchGiveUpDelayScale;
        TargetToast("It lost your trail... for now", 3f);
    }

    /// <summary>Tan biến hẳn, về Dormant.</summary>
    private void Dissolve(bool fromReset)
    {
        StopAllCoroutines();
        killingLight = false;
        PlayVanishFx(); // tan thành khói (chỉ khi đang hiện hình)
        SetVisible(false);
        Stop();
        darkTimer = 0f;
        graceTimer = relentless ? 3f : fromReset ? graceAfterReset : startGrace;
        if (power != null) power.SwitchesLocked = false;
        EnterPhase(Phase.Dormant);
        onDissolve.Invoke();
    }

    private void OnPowerRestored()
    {
        if (relentless) return; // đèn đã chết hẳn: cầu dao không cứu được
        bool wasActive = phase != Phase.Dormant;
        Dissolve(true);
        if (wasActive) TargetToast("The darkness retreats...", 3f);
    }

    private IEnumerator KillLightRoutine(Light l)
    {
        killingLight = true;

        if (l != null && l.TryGetComponent(out FlickerLight flicker) && flicker.enabled)
            flicker.Flicker(lightDeathFlicker);
        yield return new WaitForSeconds(lightDeathFlicker);

        if (power != null && l != null)
        {
            power.KillLight(l);
            Play("LightPop", lightPopClip);
            onLightKilled.Invoke();
            if (target != null) target.DamageSanity(lightKillSanityDamage);
        }

        killingLight = false;
    }

    // ================================================================ Tiện ích

    private bool PlayerInDark() =>
        player != null && !PlayerSafe && !SafeLight.IsLit(player.position + Vector3.up * playerChestHeight, true);

    private float TriggerTime()
    {
        float k = target != null ? Mathf.Lerp(lowSanityTimerScale, 1f, target.Sanity01) : 1f;
        return darkTimeToTrigger * k;
    }

    /// <summary>Ai đang rọi đèn pin trúng điểm này (co-op: đèn của bất kỳ người chơi nào cũng làm nó chùn).</summary>
    private PlayerTarget FindIlluminator(Vector3 point)
    {
        foreach (PlayerTarget t in PlayerTarget.All)
            if (t != null && t.IsAlive && t.IsIlluminating(point, beamOccluders)) return t;
        return null;
    }

    private static void FlickerAround(Vector3 center, float radius)
    {
        float r2 = radius * radius;
        for (int i = 0; i < FlickerLight.All.Count; i++)
        {
            FlickerLight f = FlickerLight.All[i];
            if (f != null && (f.transform.position - center).sqrMagnitude <= r2)
                f.Flicker(Random.Range(0.4f, 1.2f));
        }
    }

    /// <summary>Điểm tối, cách người chơi appearMin..appearMax mét, ưu tiên ngoài tầm nhìn.</summary>
    private Vector3 FindAppearPoint()
    {
        // Tầm nhìn của người đang bị nhắm (online có thể là người chơi ở máy khác)
        Vector3 eye = target != null ? target.EyePosition : transform.position;
        Vector3 view = target != null ? target.ViewForward : transform.forward;
        Vector3 best = transform.position;
        float bestScore = float.NegativeInfinity;

        for (int i = 0; i < 24; i++)
        {
            Vector3 p = RandomRoomPoint();
            float d = Vector3.Distance(p, player.position);
            float minD = relentless ? RelentlessAppearMin : appearMinDistance;
            float maxD = relentless ? RelentlessAppearMax : appearMaxDistance;
            if (d < minD * 0.6f) continue;

            float score = -Mathf.Abs(d - (minD + maxD) * 0.5f);
            if (d >= minD && d <= maxD) score += 10f;
            if (!SafeLight.IsLit(p + Vector3.up, false)) score += 8f;
            if (target != null && Vector3.Dot(view, (p - eye).normalized) < 0.3f) score += 5f;

            if (score > bestScore)
            {
                bestScore = score;
                best = p;
            }
        }
        return best;
    }

    private void SetVisible(bool visible)
    {
        if (model == null) return;
        if (appearRoutine != null) StopCoroutine(appearRoutine);
        appearRoutine = null;

        if (!visible)
        {
            model.gameObject.SetActive(false);
            return;
        }

        model.gameObject.SetActive(true);
        model.localPosition = modelBasePos;
        model.localRotation = modelBaseRot;
        PlayAppearFx();
        appearRoutine = StartCoroutine(AppearRoutine());
    }

    private IEnumerator AppearRoutine()
    {
        float t = 0f;
        while (t < appearTime)
        {
            t += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, t / appearTime);
            model.localScale = new Vector3(modelScale.x * Mathf.Lerp(0.3f, 1f, k), modelScale.y * k, modelScale.z * Mathf.Lerp(0.3f, 1f, k));
            yield return null;
        }
        model.localScale = modelScale;
        appearRoutine = null;
    }

    protected override void OnNoiseHeard(NoiseEvent e, float distance)
    {
        // Mèo gào trong bóng tối làm nó tỉnh nhanh hơn
        if (e.type == NoiseType.CatYowl && (phase == Phase.Dormant || phase == Phase.Flicker) && graceTimer <= 0f)
            darkTimer += 4f;
    }

    /// <summary>Tiếng hành động: thư mục Audio/Monsters/&lt;quái&gt;/&lt;action&gt; (trống thì dùng clip gán sẵn).</summary>
    private void Play(string action, AudioClip clip) => PlayAction(audioSource, action, clip);

#if UNITY_EDITOR
    protected override void OnDrawGizmos()
    {
        base.OnDrawGizmos();
        UnityEditor.Handles.Label(transform.position + Vector3.up * 2.4f,
            $"dark {darkTimer:0.0}/{(Application.isPlaying ? TriggerTime() : darkTimeToTrigger):0.0}  grace {graceTimer:0}");
    }
#endif
}
