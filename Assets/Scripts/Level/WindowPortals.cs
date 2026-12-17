using UnityEngine;

/// <summary>
/// Cửa sổ trong nhà chỉ là khung dán lên tường (tường không khoét). Ô "NightSky" của mỗi cửa sổ dùng shader WindowPortal:
/// vẽ trời đêm + đánh dấu stencil + đẩy độ sâu ra xa, nên thứ đứng ngoài nhà dùng shader WindowPeeker (Hàng Xóm Tò Mò)
/// hiện ra đúng trong khung kính, bị tường che ở mọi chỗ khác.
/// </summary>
public static class WindowPortals
{
    private static Shader portal, peeker;

    private static Shader Portal => portal != null ? portal : portal = Resources.Load<Shader>("Shaders/WindowPortal");
    private static Shader Peeker => peeker != null ? peeker : peeker = Resources.Load<Shader>("Shaders/WindowPeeker");

    /// <summary>Đổi ô trời đêm của cửa sổ thành "ô nhìn ra ngoài".</summary>
    public static void Apply(GameObject window)
    {
        if (window == null || Portal == null) return;
        Transform sky = FindDeep(window.transform, "NightSky");
        if (sky == null || !sky.TryGetComponent(out Renderer r)) return;
        Color c = new Color(0.02f, 0.03f, 0.06f);
        Material src = r.sharedMaterial;
        if (src != null) c = src.HasProperty("_BaseColor") ? src.GetColor("_BaseColor") : src.HasProperty("_Color") ? src.color : c;
        var m = new Material(Portal) { name = "WindowPortal" };
        m.SetColor("_BaseColor", c);
        r.sharedMaterial = m;

        // Kính trong hơn: kính mặc định (xanh nhạt, đục 45%) bị đèn pin rọi thành mảng sáng che mất thứ đứng ngoài
        foreach (Renderer pane in window.GetComponentsInChildren<Renderer>(true))
        {
            if (pane.name != "Pane" || pane.sharedMaterial == null) continue;
            pane.sharedMaterial = ClearGlass(pane.sharedMaterial);
        }
    }

    private static Material clearGlass;

    private static Material ClearGlass(Material src)
    {
        if (clearGlass != null) return clearGlass;
        clearGlass = new Material(src) { name = "PortalGlass" };
        if (clearGlass.HasProperty("_BaseColor")) clearGlass.SetColor("_BaseColor", new Color(0.35f, 0.45f, 0.5f, 0.12f));
        if (clearGlass.HasProperty("_Smoothness")) clearGlass.SetFloat("_Smoothness", 0.95f);
        return clearGlass;
    }

    /// <summary>Cho mọi mesh của sinh vật ngoài cửa sổ dùng shader WindowPeeker (giữ màu + texture gốc).</summary>
    public static void MakePeeker(GameObject creature)
    {
        if (creature == null || Peeker == null) return;
        foreach (Renderer r in creature.GetComponentsInChildren<Renderer>(true))
        {
            if (r is ParticleSystemRenderer) continue;
            Material[] mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                Material src = mats[i];
                if (src != null && src.shader == Peeker) continue;
                var m = new Material(Peeker) { name = (src != null ? src.name : "Peeker") + "_Peek" };
                if (src != null)
                {
                    if (src.HasProperty("_BaseColor")) m.SetColor("_BaseColor", src.GetColor("_BaseColor"));
                    else if (src.HasProperty("_Color")) m.SetColor("_BaseColor", src.color);
                    if (src.HasProperty("_BaseMap") && src.GetTexture("_BaseMap") != null) m.SetTexture("_BaseMap", src.GetTexture("_BaseMap"));
                    else if (src.HasProperty("_MainTex") && src.mainTexture != null) m.SetTexture("_BaseMap", src.mainTexture);
                }
                mats[i] = m;
            }
            r.sharedMaterials = mats;
        }
    }

    private static Transform FindDeep(Transform t, string name)
    {
        if (t.name == name) return t;
        foreach (Transform c in t) { Transform f = FindDeep(c, name); if (f != null) return f; }
        return null;
    }
}
