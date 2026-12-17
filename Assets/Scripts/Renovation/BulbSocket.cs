using UnityEngine;

/// <summary>
/// Bóng đèn trần cháy cần thay. RenovationDirector gắn lên một đèn của phòng (con của Light) lúc sinh nhà:
/// bóng bị đánh dấu vỡ trong PowerSystem (phòng tối hơn). Cầm "light_bulb", nhìn lên đèn, [E] -> lắp bóng mới.
/// Bóng mới lại vỡ (chập chờn quá nhiều / poltergeist) -> nhiệm vụ lùi lại, cần thay tiếp.
/// Collider tương tác kéo dài xuống thấp để người chơi (thấp ~1m) với tới được.
/// </summary>
public class BulbSocket : ChoreTask
{
    public const string BulbId = "light_bulb";

    [SerializeField] private Light lamp;

    public override int Steps => 1;
    public Light Lamp => lamp;

    public void Setup(Light l, int value)
    {
        lamp = l;
        reward = value;
    }

    protected override void Start()
    {
        base.Start();
        PowerSystem ps = PowerSystem.Instance;
        if (lamp == null) return;
        if (ps == null)
        {
            // Không có hệ thống điện (scene Tutorial): tự tắt đèn này, thay bóng xong tự bật lại
            lamp.enabled = false;
            BuildDeadBulbCue();
            return;
        }
        LevelGenerator gen = FindFirstObjectByType<LevelGenerator>();
        if (gen != null) ps.Prepare(gen);
        ps.BreakBulb(lamp);
        ps.PowerChanged += OnPowerChanged;
        BuildDeadBulbCue();
    }

    // ================================================================ Dấu hiệu đèn chết (không chữ): bóng vỡ lủng lẳng + tia lửa lách tách

    private Transform cue;
    private ParticleSystem sparks;
    private float nextSpark;

    private void BuildDeadBulbCue()
    {
        if (lamp == null) return;
        cue = new GameObject("DeadBulbCue").transform;
        cue.SetParent(transform, true);
        cue.position = lamp.transform.position + Vector3.down * 0.12f;
        var mat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        mat.SetColor("_BaseColor", new Color(0.18f, 0.17f, 0.15f));
        var socketMat = new Material(mat);
        socketMat.SetColor("_BaseColor", new Color(0.55f, 0.55f, 0.58f));
        socketMat.SetFloat("_Metallic", 0.8f);
        Part(PrimitiveType.Cylinder, new Vector3(0f, -0.03f, 0f), new Vector3(0.06f, 0.035f, 0.06f), Vector3.zero, socketMat);
        // Bóng vỡ: nửa cầu đen cháy + mảnh nhọn, treo nghiêng như sắp rơi
        Part(PrimitiveType.Sphere, new Vector3(0.01f, -0.1f, 0f), new Vector3(0.09f, 0.08f, 0.09f), new Vector3(0f, 0f, 18f), mat);
        Part(PrimitiveType.Cube, new Vector3(0.03f, -0.15f, 0.01f), new Vector3(0.012f, 0.05f, 0.03f), new Vector3(10f, 0f, 35f), mat);
        Part(PrimitiveType.Cube, new Vector3(-0.025f, -0.145f, -0.01f), new Vector3(0.01f, 0.04f, 0.025f), new Vector3(-15f, 20f, -25f), mat);

        var go = new GameObject("Sparks");
        go.transform.SetParent(cue, false);
        go.transform.localPosition = new Vector3(0f, -0.08f, 0f);
        sparks = go.AddComponent<ParticleSystem>();
        sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = sparks.main;
        main.playOnAwake = false;
        main.loop = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.2f, 0.45f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.6f, 1.8f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.025f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.9f, 0.5f), new Color(1f, 0.55f, 0.15f));
        main.gravityModifier = 1.2f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        var em = sparks.emission;
        em.rateOverTime = 0f;
        var shape = sparks.shape;
        shape.shapeType = ParticleSystemShapeType.Hemisphere;
        shape.radius = 0.02f;
        shape.rotation = new Vector3(90f, 0f, 0f);
        var r = go.GetComponent<ParticleSystemRenderer>();
        Shader ps = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (ps != null) r.sharedMaterial = new Material(ps);
        r.renderMode = ParticleSystemRenderMode.Stretch;
        r.velocityScale = 0.04f;
        nextSpark = Time.time + Random.Range(1f, 4f);
    }

    private void Part(PrimitiveType type, Vector3 pos, Vector3 scale, Vector3 euler, Material m)
    {
        GameObject g = GameObject.CreatePrimitive(type);
        Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(cue, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        g.transform.localEulerAngles = euler;
        g.GetComponent<Renderer>().sharedMaterial = m;
    }

    private void Update()
    {
        if (cue == null) return;
        bool dead = !IsDone;
        if (cue.gameObject.activeSelf != dead) cue.gameObject.SetActive(dead);
        if (!dead || Time.time < nextSpark) return;
        // Lách tách vài tia lửa + tiếng điện rè ngắn: nghe thấy từ phòng bên, nhìn thấy trong bóng tối
        nextSpark = Time.time + Random.Range(2.5f, 6f);
        sparks.Emit(Random.Range(6, 14));
        AudioLibrary.PlayAt("Lights/Spark", cue.position, 0.35f, 9f, ProceduralAudio.Buzz, 0.15f);
    }

    private void OnDestroy()
    {
        if (PowerSystem.Instance != null) PowerSystem.Instance.PowerChanged -= OnPowerChanged;
    }

    private void OnPowerChanged()
    {
        if (IsDone && PowerSystem.Instance != null && PowerSystem.Instance.IsBulbBroken(lamp)) ResetChore();
    }

    public override string OnLook()
    {
        if (IsDone) return string.Empty;
        return HeldItem(BulbId) != null ? "[E] Screw in the new light bulb" : "Dead bulb - bring a LIGHT BULB";
    }

    protected override void Interact()
    {
        if (IsDone) return;
        PickableItem bulb = HeldItem(BulbId);
        if (bulb == null)
        {
            ScreenOverlay.Instance?.Toast("You need to hold a light bulb (box in the entrance hall)", 2.5f);
            return;
        }
        Advance(bulb);
    }

    public override bool HostCanAdvance(PickableItem item) => !IsDone && item != null && item.itemId == BulbId;

    protected override void OnCompleted()
    {
        PowerSystem.Instance?.FixBulb(lamp);
        if (PowerSystem.Instance == null && lamp != null) lamp.enabled = true;
        PlayerSfx.Play(PlayerSfx.LightSwitch, transform.position, 0.8f, 8f);
        ScreenOverlay.Instance?.Toast("Let there be light!", 2f);
    }
}
