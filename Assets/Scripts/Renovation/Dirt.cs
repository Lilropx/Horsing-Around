using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Vết bẩn LAU ĐƯỢC (quad/decal/mesh có Collider). Cây lau (MopTool) / bàn chải (CleaningTool) gọi Clean().
/// Đặt Dirt vào layer nằm trong hitLayer của dụng cụ.
///
/// Để người chơi phân biệt với vết bẩn trang trí (HouseDecay, khô và xỉn màu, KHÔNG lau được):
///  - vết lau được thì ƯỚT, bóng loáng và có vài đốm lấp lánh (con tên "Glint") nhấp nháy, thấy cả trong tối;
///  - khi đang cầm cây lau, mọi vết lau được hiện viền sáng.
/// </summary>
public class Dirt : MonoBehaviour
{
    [SerializeField] private int reward = 10;
    [SerializeField, Min(0.1f)] private float secondsToClean = 2f;
    [SerializeField, Range(0f, 1f)] private float minScale = 0.2f;

    [Header("Nhận diện")]
    [SerializeField] private Color highlightColor = new Color(0.45f, 0.95f, 1f);
    [SerializeField] private float highlightWidth = 3f;
    [SerializeField] private float glintSpeed = 2.2f;

    public static readonly List<Dirt> All = new List<Dirt>();

    /// <summary>(Host) Có gì đang nằm chặn vết này không (Baker Cat nằm lì lên việc): đang bị chặn thì lau không ăn.</summary>
    public static System.Func<Dirt, bool> Blocker;

    /// <summary>Một vết vừa được lau sạch (vị trí) - Bụi Bông nhớ chỗ này để quay lại bôi bẩn.</summary>
    public static event System.Action<Vector3> Cleaned;
    private static bool mopHighlight;

    /// <summary>Màu chính của vết bẩn (để hạt nước bắn ra cùng màu).</summary>
    public Color TintColor { get; set; } = new Color(0.3f, 0.2f, 0.1f);

    private float dirtiness = 1f;
    private Vector3 baseScale;
    private bool cleaned;
    private readonly List<Transform> glints = new List<Transform>();
    private readonly List<Vector3> glintScales = new List<Vector3>();
    private float glintSeed;
    private Outline outline;

    private void Awake()
    {
        baseScale = transform.localScale;
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            if (!t.name.StartsWith("Glint")) continue;
            glints.Add(t);
            glintScales.Add(t.localScale);
        }
        glintSeed = Random.value * 10f;
    }

    private void OnEnable()
    {
        All.Add(this);
        ApplyHighlight();
    }

    private void OnDisable()
    {
        All.Remove(this);
        if (outline != null) outline.enabled = false;
    }

    private void Start()
    {
        RenovationManager.RegisterTask(reward);
    }

    private void Update()
    {
        // Đốm lấp lánh nhấp nháy lệch pha nhau
        for (int i = 0; i < glints.Count; i++)
        {
            float k = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(Time.time * glintSpeed + glintSeed + i * 2.1f)), 6f);
            glints[i].localScale = glintScales[i] * (0.2f + 1.2f * k);
        }
    }

    /// <param name="amount">Lượng lau trong frame này (power * deltaTime)</param>
    /// <summary>Độ bẩn còn lại 1 -> 0.</summary>
    public float Dirtiness => dirtiness;

    /// <summary>Online (client): làm mờ ngay cho đỡ trễ nhưng KHÔNG tự xoá - host quyết định khi nào sạch.</summary>
    public void PredictClean(float amount)
    {
        if (cleaned) return;
        ScrubSound();
        dirtiness = Mathf.Max(0.08f, dirtiness - amount / secondsToClean);
        transform.localScale = baseScale * Mathf.Lerp(minScale, 1f, dirtiness);
    }

    /// <summary>Online (client): độ bẩn do host gửi. 0 = sạch -> hoàn thành nhiệm vụ như khi tự lau.</summary>
    public void SetDirtiness(float value)
    {
        if (cleaned) return;
        if (value <= 0f)
        {
            Clean(secondsToClean * 2f); // đi qua đúng đường hoàn thành (tiền + nhiệm vụ + xoá)
            return;
        }
        if (value < dirtiness - 0.001f) ScrubSound();
        dirtiness = Mathf.Clamp01(value);
        transform.localScale = baseScale * Mathf.Lerp(minScale, 1f, dirtiness);
    }

    public void Clean(float amount)
    {
        if (cleaned) return;
        if (amount > 0f && Blocker != null && Blocker(this)) return; // mèo đang nằm trên vết này
        if (amount > 0f) ScrubSound();

        dirtiness = Mathf.Clamp01(dirtiness - amount / secondsToClean);
        transform.localScale = baseScale * Mathf.Lerp(minScale, 1f, dirtiness);

        if (dirtiness <= 0f)
        {
            cleaned = true;
            Cleaned?.Invoke(transform.position);
            PlayerSfx.Play(PlayerSfx.StainCleaned, transform.position, 0.6f, 10f, 0.03f);
            RenovationManager.CompleteTask(reward);
            Destroy(gameObject);
        }
    }

    /// <summary>Bật / tắt viền sáng cho mọi vết lau được (MopTool gọi khi cầm / cất cây lau).</summary>
    private float lastScrub;

    /// <summary>Tiếng chà sàn khi đang lau (giới hạn ~3 lần / giây).</summary>
    private void ScrubSound()
    {
        if (Time.time - lastScrub < 0.3f) return;
        lastScrub = Time.time;
        PlayerSfx.Play(PlayerSfx.Mop, transform.position, 0.55f, 10f, 0.12f);
    }

    public static void SetMopHighlight(bool on)
    {
        mopHighlight = on;
        for (int i = 0; i < All.Count; i++) All[i].ApplyHighlight();
    }

    private void ApplyHighlight()
    {
        if (outline == null)
        {
            if (!mopHighlight) return;
            outline = gameObject.AddComponent<Outline>();
            outline.OutlineMode = Outline.Mode.OutlineVisible;
            outline.OutlineColor = highlightColor;
            outline.OutlineWidth = highlightWidth;
        }
        outline.enabled = mopHighlight;
    }
}
