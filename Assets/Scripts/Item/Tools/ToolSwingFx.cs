using UnityEngine;

/// <summary>
/// Hiệu ứng cho dụng cụ vung (búa, búa tạ):
///  - Vệt vung: dải trắng mờ bám theo đầu búa trong lúc vung (máy mình lẫn model người khác).
///  - Lúc đập: tia lửa văng + bụi gỗ tung ra ở điểm chạm (một hệ hạt dùng chung cho cả game).
/// Đầu búa = đầu "nặng" của trục dài (tự tìm từ hình dạng món đồ).
/// </summary>
public class ToolSwingFx : MonoBehaviour
{
    private Transform tip;
    private TrailRenderer trail;
    private float trailUntil;

    private static Material trailMat;

    public Transform Tip => tip;

    /// <param name="tipParent">Phần quay khi vung ở góc nhìn thứ nhất (swingPivot) - vệt bám theo đầu búa đang vung. Null = gốc món đồ.</param>
    public static ToolSwingFx Ensure(GameObject item, Transform tipParent = null)
    {
        if (item == null) return null;
        ToolSwingFx fx = item.GetComponent<ToolSwingFx>();
        if (fx == null) { fx = item.AddComponent<ToolSwingFx>(); fx.Build(); }
        Transform want = tipParent != null ? tipParent : item.transform;
        if (fx.tip != null && fx.tip.parent != want) fx.tip.SetParent(want, true);
        return fx;
    }

    private void Build()
    {
        Vector3 head = HorseAvatarRig.HeadPoint(transform, out float length);
        tip = new GameObject("SwingTip").transform;
        tip.SetParent(transform, false);
        tip.localPosition = head;

        trail = tip.gameObject.AddComponent<TrailRenderer>();
        trail.emitting = false;
        trail.time = 0.13f;
        trail.minVertexDistance = 0.01f;
        trail.widthMultiplier = Mathf.Clamp(length * 0.18f, 0.04f, 0.12f);
        trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0f));
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(new Color(1f, 0.97f, 0.9f), 0f), new GradientColorKey(new Color(0.9f, 0.85f, 0.75f), 1f) },
                  new[] { new GradientAlphaKey(0.55f, 0f), new GradientAlphaKey(0f, 1f) });
        trail.colorGradient = g;
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trail.receiveShadows = false;
        trail.numCapVertices = 2;
        trail.sharedMaterial = TrailMaterial();
    }

    /// <summary>Bật vệt vung trong 'seconds' giây (đi theo layer hiện tại của món đồ - camera tay cầm vẫn thấy).</summary>
    public void Swing(float seconds)
    {
        if (trail == null) return;
        tip.gameObject.layer = gameObject.layer;
        trail.Clear();
        trail.emitting = true;
        trailUntil = Time.time + Mathf.Max(0.05f, seconds);
    }

    private void Update()
    {
        if (trail != null && trail.emitting && Time.time >= trailUntil) trail.emitting = false;
    }

    private void OnDisable()
    {
        if (trail != null) { trail.emitting = false; trail.Clear(); }
    }

    /// <summary>Tia lửa + bụi tại điểm đập. heavy = búa tạ (nhiều hơn, to hơn).</summary>
    public static void Burst(Vector3 point, Vector3 normal, bool heavy = false)
    {
        if (sparkPs == null) sparkPs = MakeSystem("ToolSparks", true);
        if (dustPs == null) dustPs = MakeSystem("ToolDust", false);
        if (normal.sqrMagnitude < 0.01f) normal = Vector3.up;
        normal.Normalize();
        int sparks = heavy ? 16 : 10, dust = heavy ? 10 : 6;
        for (int i = 0; i < sparks; i++)
        {
            Vector3 dir = (normal + Random.insideUnitSphere * 0.95f).normalized;
            sparkPs.Emit(new ParticleSystem.EmitParams
            {
                position = point + normal * 0.02f,
                velocity = dir * Random.Range(2.2f, heavy ? 5.5f : 4.2f),
                startColor = Color.Lerp(new Color(1f, 0.92f, 0.5f), new Color(1f, 0.5f, 0.1f), Random.value),
                startSize = Random.Range(0.025f, 0.04f),
                startLifetime = Random.Range(0.18f, 0.35f),
            }, 1);
        }
        for (int i = 0; i < dust; i++)
        {
            Vector3 dir = (normal + Random.insideUnitSphere * 1.1f).normalized;
            dustPs.Emit(new ParticleSystem.EmitParams
            {
                position = point + normal * 0.04f,
                velocity = dir * Random.Range(0.3f, 0.9f) + Vector3.up * 0.2f,
                startColor = new Color(0.62f, 0.5f, 0.36f, 0.75f),
                startSize = Random.Range(0.1f, heavy ? 0.26f : 0.17f),
                startLifetime = Random.Range(0.45f, 0.75f),
                rotation = Random.Range(0f, 360f),
            }, 1);
        }
    }

    private static ParticleSystem sparkPs, dustPs;

    private static ParticleSystem MakeSystem(string n, bool sparks)
    {
        var go = new GameObject(n);
        DontDestroyOnLoad(go);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 1f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = sparks ? 1.4f : -0.05f; // tia lửa rơi, bụi lơ lửng bay lên
        main.maxParticles = 300;
        main.startSpeed = 0f;
        var emission = ps.emission;
        emission.rateOverTime = 0f;
        var shape = ps.shape;
        shape.enabled = false;
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = sparks
            ? new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(1f, 0.1f)))
            : new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.4f), new Keyframe(0.35f, 1f), new Keyframe(1f, 1.3f)));
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  sparks ? new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) }
                         : new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0.5f, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var drag = ps.limitVelocityOverLifetime;
        drag.enabled = true;
        drag.drag = sparks ? 1.2f : 3.5f;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.renderMode = sparks ? ParticleSystemRenderMode.Stretch : ParticleSystemRenderMode.Billboard;
        if (sparks) { r.velocityScale = 0.035f; r.lengthScale = 1.5f; }
        r.sharedMaterial = sparks ? AdditiveMaterial() : TrailMaterial();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        ps.Play();
        return ps;
    }

    private static Material addMat;

    /// <summary>Cộng sáng (tia lửa phát sáng trên nền tối).</summary>
    private static Material AdditiveMaterial()
    {
        if (addMat != null) return addMat;
        addMat = new Material(TrailMaterial()) { name = "ToolFxAdd" };
        addMat.SetFloat("_Blend", 2f);
        addMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        addMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
        return addMat;
    }

    private static Material TrailMaterial()
    {
        if (trailMat != null) return trailMat;
        Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (s == null) s = Shader.Find("Sprites/Default");
        trailMat = new Material(s) { name = "ToolFx" };
        if (s != null && s.name.Contains("Particles"))
        {
            // Trong suốt, nhận màu từng hạt / vệt
            trailMat.SetFloat("_Surface", 1f);
            trailMat.SetFloat("_Blend", 0f);
            trailMat.SetOverrideTag("RenderType", "Transparent");
            trailMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            trailMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            trailMat.SetInt("_ZWrite", 0);
            trailMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            trailMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
        return trailMat;
    }
}
