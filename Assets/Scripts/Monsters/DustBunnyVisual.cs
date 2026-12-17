using System.Collections.Generic;
using UnityEngine;

/// <summary>Hình Bụi Bông (chỉ hiển thị, chạy cả ở client): các cục bụi lăn quanh tâm bầy, nảy nhẹ, mắt chớp.</summary>
public class DustBunnyVisual : MonoBehaviour, IProxyVisual
{
    private static Material fluff;

    /// <summary>Vật liệu hạt bụi (mềm, mờ) dùng chung.</summary>
    public static Material FluffMaterial
    {
        get
        {
            if (fluff != null) return fluff;
            Shader s = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Sprites/Default");
            fluff = new Material(s) { name = "DustFluff" };
            fluff.mainTexture = ProceduralSprites.SoftCircle.texture;
            fluff.SetFloat("_Surface", 1f);
            fluff.SetOverrideTag("RenderType", "Transparent");
            fluff.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            fluff.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            fluff.SetInt("_ZWrite", 0);
            fluff.renderQueue = 3000;
            fluff.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            return fluff;
        }
    }

    private Transform[] balls;
    private Vector3[] home;
    private float[] phase;

    private void Start()
    {
        var list = new List<Transform>();
        foreach (Transform c in transform) if (c.name.StartsWith("Bunny")) list.Add(c);
        balls = list.ToArray();
        home = new Vector3[balls.Length];
        phase = new float[balls.Length];
        for (int i = 0; i < balls.Length; i++)
        {
            home[i] = balls[i].localPosition;
            phase[i] = i * 1.7f;
            var ps = balls[i].GetComponentInChildren<ParticleSystemRenderer>();
            if (ps != null && ps.sharedMaterial == null) ps.sharedMaterial = FluffMaterial;
        }
    }

    private void Update()
    {
        if (balls == null) return;
        bool scatter = ProxyVisualState.Pose(this) == 1;
        float t = Time.time * (scatter ? 3f : 1.2f);
        for (int i = 0; i < balls.Length; i++)
        {
            if (balls[i] == null) continue;
            float a = t + phase[i];
            Vector3 orbit = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * (scatter ? 0.35f : 0.18f);
            float hop = Mathf.Abs(Mathf.Sin(a * 3f)) * (scatter ? 0.18f : 0.07f);
            balls[i].localPosition = home[i] + orbit + Vector3.up * hop;
            balls[i].localRotation = Quaternion.Euler(0f, a * 60f, 0f);
            float squash = 1f + Mathf.Sin(a * 6f) * 0.08f;
            balls[i].localScale = new Vector3(squash, 1f / squash, squash);
        }
    }
}
