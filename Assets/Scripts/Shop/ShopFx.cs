using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Hiệu ứng của đồ chống quái - chạy trên MỌI máy (NetWorld phát lại cho cả phòng):
///  Flash  = flashbang nổ: chớp trắng cực sáng + tiếng nổ đanh; ai đang nhìn về phía đó bị lóa trắng màn hình.
///  Splash = nước thánh vỡ: tóe nước xanh + hơi nước bốc lên + tiếng vỡ kính.
///  Horn   = còi hơi: tiếng còi chói tai + vòng sóng âm.
///  Holy   = thánh giá phát sáng đẩy quái: vầng sáng vàng ngắn.
///  Crumble = thánh giá hết đức tin vỡ vụn.
/// Âm thanh: thả file vào Resources/Audio/Items/&lt;Tên&gt; (Flashbang, HolyWater, AirHorn, Crucifix), trống thì dùng âm tổng hợp.
/// </summary>
public static class ShopFx
{
    public enum Kind : byte { Flash, Splash, Horn, Holy, Crumble, Spray }

    public static void Play(Kind kind, Vector3 pos)
    {
        switch (kind)
        {
            case Kind.Flash:
                Flare(pos, new Color(1f, 0.97f, 0.9f), 60f, 16f, 0.55f);
                Burst(pos, new Color(1f, 1f, 0.95f), 40, 6f, 0.05f, 0.35f, 0.4f, false);
                Burst(pos, new Color(0.6f, 0.6f, 0.62f, 0.6f), 12, 0.8f, 0.25f, 1.6f, -0.05f, true);
                AudioLibrary.PlayAt("Items/Flashbang", pos, 1f, 45f, BangClip, 0.04f);
                BlindLocal(pos, 16f);
                break;
            case Kind.Splash:
                Flare(pos, new Color(0.55f, 0.8f, 1f), 6f, 5f, 0.6f);
                Burst(pos, new Color(0.55f, 0.8f, 1f, 0.85f), 36, 3.2f, 0.04f, 0.7f, 1.2f, false);
                Burst(pos, new Color(0.85f, 0.95f, 1f, 0.5f), 14, 0.5f, 0.3f, 1.8f, -0.15f, true);
                AudioLibrary.PlayAt("Items/HolyWater", pos, 0.9f, 18f, GlassClip, 0.08f);
                break;
            case Kind.Horn:
                Ring(pos, new Color(1f, 0.85f, 0.4f, 0.55f), 9f);
                AudioLibrary.PlayAt("Items/AirHorn", pos, 1f, 40f, HornClip, 0.03f);
                break;
            case Kind.Holy:
                Flare(pos, new Color(1f, 0.85f, 0.45f), 8f, 6f, 0.35f);
                Burst(pos, new Color(1f, 0.85f, 0.4f, 0.9f), 10, 1.2f, 0.03f, 0.6f, -0.2f, false);
                break;
            case Kind.Spray:
                Burst(pos, new Color(0.85f, 0.95f, 0.8f, 0.45f), 6, 0.6f, 0.18f, 0.9f, -0.05f, true);
                break;
            case Kind.Crumble:
                Burst(pos, new Color(0.55f, 0.45f, 0.35f, 0.8f), 20, 1.2f, 0.06f, 1f, 1f, true);
                AudioLibrary.PlayAt("Items/Crucifix", pos, 0.7f, 10f, ProceduralAudio.Pop, 0.1f);
                break;
        }
    }

    // ================================================================ Thành phần

    private static void Flare(Vector3 pos, Color c, float intensity, float range, float time)
    {
        var go = new GameObject("FxFlare");
        go.transform.position = pos + Vector3.up * 0.2f;
        var l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = c;
        l.range = range;
        l.intensity = intensity;
        l.shadows = LightShadows.None;
        go.AddComponent<FxRunner>().Run(FadeLight(l, intensity, time));
    }

    private static IEnumerator FadeLight(Light l, float from, float time)
    {
        for (float t = 0f; t < time && l != null; t += Time.deltaTime)
        {
            l.intensity = from * (1f - t / time) * (1f - t / time);
            yield return null;
        }
        if (l != null) UnityEngine.Object.Destroy(l.gameObject);
    }

    private static Material particleMat;

    private static Material ParticleMat()
    {
        if (particleMat != null) return particleMat;
        Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (s == null) s = Shader.Find("Sprites/Default");
        particleMat = new Material(s) { name = "ShopFx" };
        if (s != null && s.name.Contains("Particles"))
        {
            particleMat.SetFloat("_Surface", 1f);
            particleMat.SetOverrideTag("RenderType", "Transparent");
            particleMat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            particleMat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            particleMat.SetInt("_ZWrite", 0);
            particleMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            particleMat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
        return particleMat;
    }

    /// <summary>Một chùm hạt tự huỷ. smoke = to dần, bay chậm.</summary>
    private static void Burst(Vector3 pos, Color c, int count, float speed, float size, float life, float gravity, bool smoke)
    {
        var go = new GameObject("FxBurst");
        go.transform.position = pos;
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.playOnAwake = false;
        main.loop = false;
        main.duration = 0.1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
        main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
        main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size * (smoke ? 3f : 1.4f));
        main.startColor = c;
        main.gravityModifier = gravity;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.stopAction = ParticleSystemStopAction.Destroy;
        var em = ps.emission;
        em.rateOverTime = 0f;
        em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.1f;
        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, smoke ? AnimationCurve.EaseInOut(0f, 0.5f, 1f, 1.6f) : AnimationCurve.Linear(0f, 1f, 1f, 0.1f));
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                  new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.5f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var lim = ps.limitVelocityOverLifetime;
        lim.enabled = true;
        lim.drag = smoke ? 2f : 0.8f;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = ParticleMat();
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        ps.Play();
    }

    /// <summary>Vòng sóng âm loang ra trên sàn (còi hơi).</summary>
    private static void Ring(Vector3 pos, Color c, float radius)
    {
        var go = new GameObject("FxRing");
        go.transform.position = pos;
        var lr = go.AddComponent<LineRenderer>();
        lr.loop = true;
        lr.positionCount = 40;
        lr.useWorldSpace = true;
        lr.widthMultiplier = 0.06f;
        lr.sharedMaterial = ParticleMat();
        lr.startColor = lr.endColor = c;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        go.AddComponent<FxRunner>().Run(GrowRing(lr, pos, c, radius));
    }

    private static IEnumerator GrowRing(LineRenderer lr, Vector3 pos, Color c, float radius)
    {
        for (float t = 0f; t < 0.6f && lr != null; t += Time.deltaTime)
        {
            float k = t / 0.6f, rr = Mathf.Lerp(0.3f, radius, 1f - (1f - k) * (1f - k));
            for (int i = 0; i < 40; i++)
            {
                float a = i / 40f * Mathf.PI * 2f;
                lr.SetPosition(i, pos + new Vector3(Mathf.Cos(a) * rr, 0.1f, Mathf.Sin(a) * rr));
            }
            Color cc = c;
            cc.a = c.a * (1f - k);
            lr.startColor = lr.endColor = cc;
            yield return null;
        }
        if (lr != null) UnityEngine.Object.Destroy(lr.gameObject);
    }

    // ================================================================ Lóa mắt (máy này)

    private static Image whiteout;

    /// <summary>Camera máy này nhìn thấy chỗ nổ (trong tầm, không bị tường che): trắng xoá màn hình, đậm nếu nhìn thẳng.</summary>
    private static void BlindLocal(Vector3 pos, float range)
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 d = pos - cam.transform.position;
        float dist = d.magnitude;
        if (dist > range) return;
        if (dist > 0.3f && Physics.Linecast(cam.transform.position, pos + Vector3.up * 0.15f, 1, QueryTriggerInteraction.Ignore)) return;
        float facing = Mathf.Clamp01((Vector3.Dot(cam.transform.forward, d.normalized) + 0.3f) / 1.3f);
        float strength = facing * (1f - dist / range * 0.6f);
        if (strength < 0.1f) return;
        if (whiteout == null)
        {
            Canvas c = UIFactory.Canvas("FlashbangWhiteout", 400, true);
            whiteout = UIFactory.Image(c.transform, "White", null, new Color(1f, 1f, 1f, 0f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            UIFactory.Stretch(whiteout.rectTransform);
        }
        whiteout.gameObject.AddComponent<FxRunner>().Run(FadeWhite(whiteout, strength, 0.6f + 2.4f * strength));
    }

    private static IEnumerator FadeWhite(Image img, float peak, float time)
    {
        for (float t = 0f; t < time && img != null; t += Time.unscaledDeltaTime)
        {
            float k = t / time;
            img.color = new Color(1f, 1f, 0.96f, peak * (k < 0.08f ? 1f : Mathf.Pow(1f - k, 1.5f)));
            yield return null;
        }
        if (img != null) img.color = new Color(1f, 1f, 1f, 0f);
    }

    // ================================================================ Âm tổng hợp (khi chưa có file)

    private const int Rate = 44100;
    private static AudioClip bang, glass, horn;

    private static AudioClip Make(string name, float seconds, Func<float, float> f)
    {
        int n = (int)(seconds * Rate);
        var data = new float[n];
        for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(f(i / (float)Rate), -1f, 1f);
        AudioClip c = AudioClip.Create(name, n, 1, Rate, false);
        c.SetData(data, 0);
        return c;
    }

    private static readonly System.Random rng = new System.Random(4242);
    private static float N() => (float)(rng.NextDouble() * 2.0 - 1.0);

    public static AudioClip BangClip()
    {
        if (bang != null) return bang;
        float lp = 0f;
        return bang = Make("Bang", 1.4f, t =>
        {
            lp += (N() - lp) * 0.35f;
            float crack = N() * Mathf.Exp(-t * 40f);
            float boom = Mathf.Sin(t * 2f * Mathf.PI * (55f + 40f * Mathf.Exp(-t * 8f))) * Mathf.Exp(-t * 4f);
            float ring = Mathf.Sin(t * 2f * Mathf.PI * 3900f) * 0.06f * Mathf.Exp(-t * 1.5f);
            return crack * 0.9f + lp * 0.8f * Mathf.Exp(-t * 6f) + boom * 0.9f + ring;
        });
    }

    public static AudioClip GlassClip()
    {
        if (glass != null) return glass;
        return glass = Make("Glass", 0.7f, t =>
        {
            float shards = 0f;
            for (int k = 0; k < 5; k++) shards += Mathf.Sin(t * 2f * Mathf.PI * (2400f + k * 870f)) * Mathf.Exp(-(t - k * 0.035f) * 30f) * (t > k * 0.035f ? 1f : 0f);
            return (N() * Mathf.Exp(-t * 25f) * 0.6f + shards * 0.25f) * 0.9f;
        });
    }

    public static AudioClip HornClip()
    {
        if (horn != null) return horn;
        return horn = Make("Horn", 1.1f, t =>
        {
            float env = Mathf.Clamp01(t / 0.03f) * Mathf.Clamp01((1.1f - t) / 0.15f);
            float s = Mathf.Sign(Mathf.Sin(t * 2f * Mathf.PI * 415f)) * 0.5f + Mathf.Sign(Mathf.Sin(t * 2f * Mathf.PI * 523f)) * 0.4f;
            return s * 0.45f * env;
        });
    }
}

/// <summary>Chạy coroutine hiệu ứng trên chính object (tự huỷ cùng object).</summary>
public class FxRunner : MonoBehaviour
{
    public void Run(IEnumerator routine) => StartCoroutine(routine);
}
