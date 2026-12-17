using UnityEngine;

/// <summary>
/// Hình Hàng Xóm (chỉ hiển thị, chạy cả ở client theo NetPose):
///  - Đứng im như tượng rồi bất chợt GẬP ĐẦU sang một bên rất nhanh và khựng lại (thỉnh thoảng giật 2 nhịp). Đang cảnh báo: gập dồn dập.
///  - Đang cảnh báo / gõ kính (pose 2): bật AngryForm (hàm trễ dài xuống), tay gõ kính.
///  - Ô kính phía sau lưng hắn sáng lên như có đèn đường hắt vào -> bóng người nổi rõ trong khung cửa sổ.
/// </summary>
public class NosyNeighborVisual : MonoBehaviour, IProxyVisual
{
    [SerializeField] private Color backlight = new Color(0.1f, 0.12f, 0.19f);
    [SerializeField] private float snapSpeed = 1100f;   // độ/giây khi gập đầu (càng lớn càng giật)

    private Transform head, handL, handR, fog, angry;
    private Vector3 handLBase, handRBase;
    private Quaternion headBase;
    private Quaternion headTarget = Quaternion.identity;
    private float snapTimer = 1.5f;
    private int pendingTwitch;

    private Renderer window;
    private Material windowMat;
    private Color windowColor;
    private float glow;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    private void Start()
    {
        WindowPortals.MakePeeker(gameObject); // chỉ hiện trong khung kính cửa sổ (đứng ngoài tường)
        head = transform.Find("Model/Head");
        handL = transform.Find("Model/HandL");
        handR = transform.Find("Model/HandR");
        fog = transform.Find("Model/Fog");
        angry = transform.Find("Model/Head/AngryForm");
        if (head != null) headBase = head.localRotation;
        if (handL != null) handLBase = handL.localPosition;
        if (handR != null) handRBase = handR.localPosition;
        if (angry != null) angry.gameObject.SetActive(false);
    }

    private void Update()
    {
        int pose = ProxyVisualState.Pose(this);
        float t = Time.time;
        float dt = Time.deltaTime;

        UpdateHead(pose, t, dt);

        if (angry != null && angry.gameObject.activeSelf != (pose == 2)) angry.gameObject.SetActive(pose == 2);

        float tap = pose == 2 ? Mathf.Abs(Mathf.Sin(t * 9f)) * 0.06f : 0f;
        if (handL != null) handL.localPosition = handLBase + Vector3.forward * tap;
        if (handR != null) handR.localPosition = handRBase + Vector3.forward * (pose == 2 ? Mathf.Abs(Mathf.Cos(t * 9f)) * 0.06f : 0f);
        if (fog != null) fog.localScale = Vector3.one * (0.8f + 0.25f * Mathf.Abs(Mathf.Sin(t * 1.3f)));

        UpdateBacklight(pose > 0, dt);
    }

    // ================================================================ Gập đầu giật cục

    private void UpdateHead(int pose, float t, float dt)
    {
        if (head == null) return;
        snapTimer -= dt;
        if (snapTimer <= 0f)
        {
            if (pendingTwitch > 0)
            {
                // nhịp giật thứ 2: bật ngược lại một chút rồi về đúng góc nghiêng
                pendingTwitch--;
                headTarget = headTarget * Quaternion.Euler(0f, 0f, Random.Range(-14f, 14f));
                snapTimer = 0.09f;
            }
            else
            {
                bool angryPose = pose == 2;
                float roll = Random.Range(18f, angryPose ? 55f : 42f) * (Random.value < 0.5f ? -1f : 1f);
                if (Random.value < 0.2f) roll = 0f; // đôi khi thẳng đầu lại, nhìn chằm chằm
                headTarget = Quaternion.Euler(Random.Range(-6f, 14f), Random.Range(-22f, 22f), roll);
                if (Random.value < 0.3f) pendingTwitch = 1;
                snapTimer = pendingTwitch > 0 ? 0.12f : angryPose ? Random.Range(0.35f, 1.1f) : Random.Range(1.4f, 3.6f);
            }
        }
        // khựng: run rẩy rất nhỏ khi giữ yên
        Quaternion tremor = Quaternion.Euler(Mathf.Sin(t * 23f) * 0.6f, 0f, Mathf.Sin(t * 31f) * 0.8f);
        Quaternion want = headBase * headTarget * tremor;
        head.localRotation = Quaternion.RotateTowards(head.localRotation, want, snapSpeed * dt);
    }

    // ================================================================ Ô kính sáng sau lưng

    private void UpdateBacklight(bool peeking, float dt)
    {
        if (peeking && window == null) FindWindow();
        if (window == null) return;
        glow = Mathf.MoveTowards(glow, peeking ? 1f : 0f, dt * (peeking ? 0.8f : 1.5f));
        float flicker = 1f + Mathf.Sin(Time.time * 17f) * 0.02f * glow;
        // Đổi thẳng màu material portal (mỗi cửa sổ có bản riêng, WindowPortals.Apply). KHÔNG dùng MaterialPropertyBlock:
        // nó làm shader portal mất bước đánh dấu stencil -> hình hắn không hiện trong khung kính.
        windowMat.SetColor(BaseColorId, Color.Lerp(windowColor, backlight * flicker, glow));
        if (!peeking && glow <= 0f) ReleaseWindow();
    }

    /// <summary>Ô "NightSky" của cửa sổ gần nhất (hắn đứng ngay ngoài khung kính).</summary>
    private void FindWindow()
    {
        Vector3 p = head != null ? head.position : transform.position + Vector3.up * 1.5f;
        float best = 2.5f * 2.5f;
        foreach (Renderer r in FindObjectsByType<Renderer>(FindObjectsSortMode.None))
        {
            if (r.name != "NightSky") continue;
            Vector3 d = r.bounds.center - p; d.y *= 0.5f;
            float sq = d.sqrMagnitude;
            if (sq >= best) continue;
            best = sq;
            window = r;
        }
        if (window == null) return;
        windowMat = window.sharedMaterial;
        if (windowMat == null || !windowMat.HasProperty(BaseColorId) || windowMat.shader.name != "HorsingAround/WindowPortal")
        {
            window = null; windowMat = null; // không phải ô portal (chưa Apply) -> thôi
            return;
        }
        windowColor = windowMat.GetColor(BaseColorId);
        glow = 0f;
    }

    private void ReleaseWindow()
    {
        if (windowMat != null) windowMat.SetColor(BaseColorId, windowColor);
        window = null;
        windowMat = null;
    }

    private void OnDisable() => ReleaseWindow();
}
