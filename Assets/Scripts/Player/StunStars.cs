using UnityEngine;

/// <summary>
/// Vòng ngôi sao vàng xoay xoay (bị choáng kiểu hoạt hình). Dùng 2 chỗ:
///  - Trên đầu capsule của người chơi khác (NetPlayerAvatar).
///  - Trước mắt chính mình, lượn ở mép trên tầm nhìn (PlayerStun) - ở góc nhìn thứ nhất không thấy đỉnh đầu mình.
/// Mỗi ngôi sao luôn quay mặt về camera và tự xoay, cả vòng quay quanh trục dọc + nhấp nhô.
/// </summary>
public class StunStars : MonoBehaviour
{
    public int count = 5;
    public float radius = 0.28f;
    public float starSize = 0.09f;
    public float orbitSpeed = 220f; // độ / giây
    public float bob = 0.03f;

    private Transform[] stars;
    private float angle;
    private float fade;
    public bool Showing { get; set; }

    private static Mesh starMesh;
    private static Material starMat;

    private void Awake()
    {
        if (starMesh == null) starMesh = BuildStar();
        if (starMat == null)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
            starMat = new Material(sh) { name = "StunStar" };
            starMat.SetColor("_BaseColor", new Color(1f, 0.88f, 0.2f));
        }
        stars = new Transform[count];
        for (int i = 0; i < count; i++)
        {
            var go = new GameObject("Star" + i);
            go.transform.SetParent(transform, false);
            go.AddComponent<MeshFilter>().sharedMesh = starMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = starMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            go.layer = gameObject.layer;
            stars[i] = go.transform;
        }
        SetScale(0f);
    }

    private void SetScale(float k)
    {
        foreach (Transform s in stars) if (s != null) s.localScale = Vector3.one * starSize * k;
    }

    private void LateUpdate()
    {
        fade = Mathf.MoveTowards(fade, Showing ? 1f : 0f, Time.deltaTime * 4f);
        bool visible = fade > 0.01f;
        foreach (Transform s in stars) if (s != null && s.gameObject.activeSelf != visible) s.gameObject.SetActive(visible);
        if (!visible) return;

        angle += orbitSpeed * Time.deltaTime;
        Camera cam = Camera.main;
        for (int i = 0; i < stars.Length; i++)
        {
            float a = (angle + i * 360f / stars.Length) * Mathf.Deg2Rad;
            stars[i].localPosition = new Vector3(Mathf.Cos(a) * radius, Mathf.Sin(a * 2f + i) * bob, Mathf.Sin(a) * radius);
            if (cam != null)
                stars[i].rotation = Quaternion.LookRotation(stars[i].position - cam.transform.position) *
                                    Quaternion.Euler(0f, 0f, Time.time * 260f + i * 40f);
            // Pop-in hơi nảy
            float k = fade * (1f + 0.15f * Mathf.Sin(Time.time * 9f + i));
            stars[i].localScale = Vector3.one * starSize * k;
        }
    }

    /// <summary>Ngôi sao 5 cánh phẳng, 2 mặt.</summary>
    private static Mesh BuildStar()
    {
        var v = new Vector3[11];
        v[0] = Vector3.zero;
        for (int i = 0; i < 10; i++)
        {
            float r = i % 2 == 0 ? 1f : 0.45f;
            float a = Mathf.PI * 0.5f + i * Mathf.PI / 5f;
            v[i + 1] = new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, 0f);
        }
        var tris = new int[10 * 6];
        for (int i = 0; i < 10; i++)
        {
            int a = i + 1, b = (i + 1) % 10 + 1;
            tris[i * 6 + 0] = 0; tris[i * 6 + 1] = a; tris[i * 6 + 2] = b; // mặt trước
            tris[i * 6 + 3] = 0; tris[i * 6 + 4] = b; tris[i * 6 + 5] = a; // mặt sau
        }
        var m = new Mesh { name = "StunStar", vertices = v, triangles = tris };
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }
}
