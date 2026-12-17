using System;
using UnityEngine;

/// <summary>
/// Hiệu ứng báo trạng thái của task, nhìn thấy từ xa, tự tắt khi task xong:
///   Flies  - ruồi bay vòng quanh túi rác
///   Dust   - bụi bốc lên qua khe ván sàn kêu (phụt mạnh khi có người giẫm: Burst)
///   Flakes - vảy sơn thỉnh thoảng rơi khỏi mảng tường bong
///   Sparks - tia lửa lách tách ở đui đèn cháy / cầu dao đang ngắt
///   Crumbs - vụn vữa rơi lả tả ở tường nứt, lỗ tường
///   Draft  - gió lùa vào qua cửa sổ vỡ
/// Task gắn bằng TaskTell.Add(...) lúc Start; chỉ phát khi camera trong tầm (đỡ tốn hạt ở phòng xa).
/// </summary>
public class TaskTell : MonoBehaviour
{
    public enum Kind { Flies, Dust, Flakes, Sparks, Crumbs, Draft }

    [SerializeField] private Kind kind = Kind.Flies;
    [Tooltip("Vật ẩn đi khi task xong (dằm gỗ, đinh cong...)")]
    [SerializeField] private GameObject[] hideWhenDone;

    private const float Range = 22f;
    private static Material sharedMat, softMat;

    private ParticleSystem ps;
    private Func<bool> active;
    private float nextCheck, nextPuff;
    private bool shown = true;
    private Bounds localArea;
    private bool hasArea;
    private bool finishWhenInactive = true; // false: chỉ tạm tắt (vd. cầu dao có điện lại)

    /// <summary>Gắn hiệu ứng: 'active' trả false thì tắt hẳn (task xong). 'area' theo toạ độ local (để trống = lấy theo hình của task).</summary>
    public static TaskTell Add(GameObject host, Kind kind, Func<bool> active, Bounds? area = null, params GameObject[] hideWhenDone)
    {
        if (host == null) return null;
        var t = host.AddComponent<TaskTell>();
        t.kind = kind;
        t.active = active;
        t.hideWhenDone = hideWhenDone;
        if (area.HasValue) { t.localArea = area.Value; t.hasArea = true; }
        return t;
    }

    /// <summary>Hiệu ứng bật / tắt theo trạng thái, không bao giờ tự huỷ (cầu dao).</summary>
    public static TaskTell AddToggle(GameObject host, Kind kind, Func<bool> active, Bounds? area = null)
    {
        TaskTell t = Add(host, kind, active, area);
        if (t != null) t.finishWhenInactive = false;
        return t;
    }

    private void Start()
    {
        if (active == null) active = () => true;
        if (!hasArea) localArea = LocalRendererBounds();
        Build();
    }

    /// <summary>Phụt mạnh 1 lần (vd. ván sàn bị giẫm).</summary>
    public void Burst(int count)
    {
        if (ps != null && shown) ps.Emit(count);
    }

    private void Update()
    {
        if (ps == null) return;
        if (Time.time >= nextCheck)
        {
            nextCheck = Time.time + 0.5f;
            bool on = active();
            if (!on && finishWhenInactive)
            {
                Finish();
                return;
            }
            Camera cam = Camera.main;
            bool near = on && cam != null && (cam.transform.position - transform.TransformPoint(localArea.center)).sqrMagnitude < Range * Range;
            var em = ps.emission;
            em.enabled = near && Continuous;
            shown = near;
        }
        // Loại phát từng đợt ngẫu nhiên
        if (shown && !Continuous && Time.time >= nextPuff)
        {
            nextPuff = Time.time + PuffInterval();
            ps.Emit(PuffCount());
        }
    }

    private bool Continuous => kind == Kind.Flies || kind == Kind.Dust || kind == Kind.Draft;

    private float PuffInterval() => kind switch
    {
        Kind.Sparks => UnityEngine.Random.Range(2.5f, 7f),
        Kind.Flakes => UnityEngine.Random.Range(2f, 5f),
        _ => UnityEngine.Random.Range(1.5f, 4f), // Crumbs
    };

    private int PuffCount() => kind switch
    {
        Kind.Sparks => UnityEngine.Random.Range(5, 12),
        Kind.Flakes => UnityEngine.Random.Range(1, 3),
        _ => UnityEngine.Random.Range(3, 8),
    };

    private void Finish()
    {
        if (ps != null)
        {
            ps.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Destroy(ps.gameObject, 4f);
            ps = null;
        }
        if (hideWhenDone != null) foreach (GameObject g in hideWhenDone) if (g != null) g.SetActive(false);
        enabled = false;
    }

    private Bounds LocalRendererBounds()
    {
        var b = new Bounds(Vector3.zero, Vector3.one * 0.3f);
        bool any = false;
        foreach (Renderer r in GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer || !r.enabled) continue;
            Bounds wb = r.bounds;
            // 8 góc AABB thế giới -> local
            for (int i = 0; i < 8; i++)
            {
                Vector3 c = wb.center + Vector3.Scale(wb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                Vector3 l = transform.InverseTransformPoint(c);
                if (!any) { b = new Bounds(l, Vector3.zero); any = true; } else b.Encapsulate(l);
            }
        }
        return b;
    }

    private static Material Mat()
    {
        if (sharedMat != null) return sharedMat;
        Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
        sharedMat = new Material(s) { name = "TaskTell_Particles" };
        sharedMat.SetColor("_BaseColor", Color.white);
        return sharedMat;
    }

    /// <summary>Hạt tròn mờ viền (bụi, gió, ruồi, tia lửa) - trong suốt như bụi của Dust Bunny.</summary>
    private static Material SoftMat()
    {
        if (softMat != null) return softMat;
        Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
        softMat = new Material(s) { name = "TaskTell_Soft" };
        softMat.mainTexture = ProceduralSprites.SoftCircle.texture;
        softMat.SetFloat("_Surface", 1f);
        softMat.SetOverrideTag("RenderType", "Transparent");
        softMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        softMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        softMat.SetInt("_ZWrite", 0);
        softMat.renderQueue = 3000;
        softMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        return softMat;
    }

    private void Build()
    {
        var go = new GameObject("TaskTell_" + kind);
        go.transform.SetParent(transform, false);
        go.transform.localPosition = localArea.center;
        ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 60;
        var em = ps.emission;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = Vector3.Max(localArea.size, Vector3.one * 0.02f);
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = kind == Kind.Flakes || kind == Kind.Crumbs ? Mat() : SoftMat();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        var col = ps.colorOverLifetime;
        var noise = ps.noise;

        switch (kind)
        {
            case Kind.Flies:
                // Chấm đen nhỏ bay lượn vòng vèo trên miệng túi
                go.transform.localPosition = localArea.center + Vector3.up * (localArea.extents.y + 0.12f);
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.18f;
                shape.scale = Vector3.one;
                main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4f);
                main.startSpeed = 0.05f;
                main.startSize = new ParticleSystem.MinMaxCurve(0.018f, 0.026f);
                main.startColor = new Color(0.03f, 0.03f, 0.03f, 1f);
                main.simulationSpace = ParticleSystemSimulationSpace.Local;
                em.rateOverTime = 2.2f;
                var orb = ps.velocityOverLifetime;
                orb.enabled = true;
                orb.space = ParticleSystemSimulationSpace.Local;
                orb.orbitalX = new ParticleSystem.MinMaxCurve(-2f, 2f);
                orb.orbitalY = new ParticleSystem.MinMaxCurve(2.5f, 5f);
                orb.orbitalZ = new ParticleSystem.MinMaxCurve(-2f, 2f);
                // Unity yêu cầu cùng chế độ cho mọi trục của velocityOverLifetime
                orb.x = new ParticleSystem.MinMaxCurve(0f, 0f);
                orb.y = new ParticleSystem.MinMaxCurve(0f, 0f);
                orb.z = new ParticleSystem.MinMaxCurve(0f, 0f);
                noise.enabled = true;
                noise.strength = 0.6f;
                noise.frequency = 2.5f;
                noise.scrollSpeed = 1.5f;
                break;

            case Kind.Dust:
                // Bụi xám mịn bốc lên chậm qua khe ván
                main.startLifetime = new ParticleSystem.MinMaxCurve(2f, 3.5f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.03f, 0.12f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.03f, 0.07f);
                main.startColor = new Color(0.72f, 0.66f, 0.55f, 0.35f);
                main.gravityModifier = -0.01f;
                shape.scale = new Vector3(localArea.size.x * 0.8f, 0.01f, localArea.size.z * 0.9f);
                go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f); // phát hướng lên
                shape.rotation = new Vector3(90f, 0f, 0f);
                em.rateOverTime = 1.5f;
                FadeInOut(col, 0.35f);
                noise.enabled = true;
                noise.strength = 0.08f;
                break;

            case Kind.Flakes:
                // Vảy sơn to, rơi lắc lư xuống chân tường
                main.startLifetime = new ParticleSystem.MinMaxCurve(2.2f, 3f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.08f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.05f);
                main.startColor = new Color(0.74f, 0.7f, 0.6f, 1f);
                main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
                main.gravityModifier = 0.06f;
                shape.scale = new Vector3(localArea.size.x * 0.8f, localArea.size.y * 0.7f, 0.01f);
                go.transform.localPosition = localArea.center + Vector3.back * 0.03f; // trước mặt tường
                var rot = ps.rotationOverLifetime;
                rot.enabled = true;
                rot.z = new ParticleSystem.MinMaxCurve(-4f, 4f);
                noise.enabled = true;
                noise.strength = 0.25f;
                noise.frequency = 1.2f;
                em.rateOverTime = 0f;
                break;

            case Kind.Sparks:
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2.2f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.03f);
                main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.95f, 0.6f), new Color(1f, 0.55f, 0.15f));
                main.gravityModifier = 1.2f;
                shape.shapeType = ParticleSystemShapeType.Sphere;
                shape.radius = 0.04f;
                shape.scale = Vector3.one;
                em.rateOverTime = 0f;
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.04f;
                r.lengthScale = 1.2f;
                break;

            case Kind.Crumbs:
                // Vụn vữa trắng xám rơi từ mép vết nứt
                main.startLifetime = new ParticleSystem.MinMaxCurve(0.8f, 1.4f);
                main.startSpeed = new ParticleSystem.MinMaxCurve(0f, 0.15f);
                main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.03f);
                main.startColor = new Color(0.8f, 0.77f, 0.7f, 1f);
                main.gravityModifier = 0.9f;
                shape.scale = new Vector3(localArea.size.x * 0.8f, 0.05f, localArea.size.z);
                go.transform.localPosition = localArea.center + Vector3.up * localArea.extents.y * 0.6f;
                em.rateOverTime = 0f;
                break;

            case Kind.Draft:
                // Vệt gió mờ lùa vào phòng
                main.startLifetime = new ParticleSystem.MinMaxCurve(1.2f, 2f);
                main.startSpeed = 0f;
                main.startSize = new ParticleSystem.MinMaxCurve(0.015f, 0.03f);
                main.startColor = new Color(0.85f, 0.9f, 1f, 0.14f);
                em.rateOverTime = 3f;
                var vel = ps.velocityOverLifetime;
                vel.enabled = true;
                vel.space = ParticleSystemSimulationSpace.Local;
                vel.x = new ParticleSystem.MinMaxCurve(-0.1f, 0.1f);
                vel.y = new ParticleSystem.MinMaxCurve(-0.05f, 0.05f);
                vel.z = new ParticleSystem.MinMaxCurve(0.5f, 0.9f); // +Z của cửa sổ hướng vào phòng
                r.renderMode = ParticleSystemRenderMode.Stretch;
                r.velocityScale = 0.22f;
                FadeInOut(col, 0.22f);
                break;
        }

        nextPuff = Time.time + UnityEngine.Random.Range(0.5f, 2f);
        ps.Play();
    }

    private static void FadeInOut(ParticleSystem.ColorOverLifetimeModule col, float alpha)
    {
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
        col.color = new ParticleSystem.MinMaxGradient(g);
    }
}
