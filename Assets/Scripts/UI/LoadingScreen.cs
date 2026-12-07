using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Màn hình chuyển scene: LoadingScreen.Load("ProcGenTest", levelIntro: true).
///
/// Cảnh: xe tải sửa nhà chạy trong đêm trăng (đồi, rừng cây, vạch đường cuộn nhiều lớp, bánh xe quay,
/// đèn pha, bụi đường). Bên dưới là thanh tiến độ to, có % trong thanh và dòng cho biết đang làm gì.
/// levelIntro = true: tải xong thì xe chậm dần và dừng trước một căn nhà ma (cửa sổ chập chờn sáng),
/// hiện "HOUSE {số màn}" + tên căn nhà + chỉ tiêu, rồi mới mở vào game.
/// Chờ cả việc sinh nhà (LevelGenerator) xong để người chơi không thấy nhà đang dựng.
/// </summary>
public class LoadingScreen : MonoBehaviour
{
    private static LoadingScreen active;

    private const float MinShowTime = 2.2f;
    private const float FadeTime = 0.4f;
    private const float CruiseSpeed = 420f;   // px/s của lớp gần nhất
    private const float GroundY = -150f;

    private static readonly Color Gold = new Color(0.98f, 0.72f, 0.25f);

    public static bool IsLoading => active != null;

    private CanvasGroup group;
    private RectTransform scene;
    private float speed = CruiseSpeed;

    // Lớp cuộn (parallax)
    private class Layer
    {
        public readonly List<RectTransform> items = new List<RectTransform>();
        public float factor;
        public float wrapWidth;
    }
    private readonly List<Layer> layers = new List<Layer>();

    private RectTransform van;
    private Vector2 vanBase;
    private readonly List<RectTransform> wheels = new List<RectTransform>();
    private Image beam;
    private readonly List<Image> stars = new List<Image>();
    private readonly List<(RectTransform rt, Image img, float age)> dust = new List<(RectTransform, Image, float)>();
    private float dustTimer;

    private RectTransform house;
    private readonly List<(Image img, float timer)> glows = new List<(Image, float)>();

    // Thanh tiến độ
    private CanvasGroup barGroup;
    private RectTransform barFill;
    private RectTransform barTip;
    private TextMeshProUGUI percentText;
    private TextMeshProUGUI loadingText;
    private TextMeshProUGUI stageText;
    private float shownProgress;
    private float targetProgress;

    // Chữ giới thiệu màn
    private TextMeshProUGUI levelText;
    private TextMeshProUGUI nameText;
    private TextMeshProUGUI quotaText;

    // ================================================================ API

    public static void Load(string sceneNameOrPath, bool levelIntro = false)
    {
        if (active != null) return;
        Create().StartCoroutine(active.LoadRoutine(sceneNameOrPath, -1, levelIntro));
    }

    public static void Load(int buildIndex, bool levelIntro = false)
    {
        if (active != null) return;
        Create().StartCoroutine(active.LoadRoutine(null, buildIndex, levelIntro));
    }

    private static LoadingScreen Create()
    {
        Canvas canvas = UIFactory.Canvas("LoadingScreen", 1000, true);
        active = canvas.gameObject.AddComponent<LoadingScreen>();
        active.Build(canvas.transform);
        return active;
    }

    // ================================================================ Luồng tải

    private IEnumerator LoadRoutine(string sceneName, int buildIndex, bool levelIntro)
    {
        Time.timeScale = 1f;
        group.alpha = 0f;
        SetStage("Driving to the house...");
        yield return UIAnim.Fade(group, 0f, 1f, FadeTime);

        float started = Time.unscaledTime;
        AsyncOperation op = sceneName != null ? SceneManager.LoadSceneAsync(sceneName) : SceneManager.LoadSceneAsync(buildIndex);
        if (op == null)
        {
            Debug.LogError($"[LoadingScreen] Không load được scene '{sceneName ?? buildIndex.ToString()}' (đã thêm vào Build Settings chưa?).");
            yield return UIAnim.Fade(group, 1f, 0f, FadeTime);
            Destroy(gameObject);
            yield break;
        }

        op.allowSceneActivation = false;
        while (op.progress < 0.9f)
        {
            targetProgress = op.progress / 0.9f * 0.6f;
            yield return null;
        }
        targetProgress = 0.6f;
        op.allowSceneActivation = true;
        while (!op.isDone) yield return null;

        // Chờ LevelGenerator sinh nhà (chạy ở Start)
        SetStage("Building the rooms...");
        yield return null;
        yield return null;
        LevelGenerator gen = FindFirstObjectByType<LevelGenerator>();
        float wait = 0f;
        while (gen != null && gen.Rooms.Count == 0 && wait < 5f)
        {
            wait += Time.unscaledDeltaTime;
            targetProgress = Mathf.Lerp(0.6f, 0.85f, wait / 1.5f);
            yield return null;
        }

        SetStage("Placing furniture...");
        targetProgress = 0.92f;
        yield return null;
        yield return null; // chỉ tiêu tiền được đặt 1 frame sau khi rải nhiệm vụ

        while (Time.unscaledTime - started < MinShowTime) yield return null;
        targetProgress = 1f;
        while (shownProgress < 0.995f) yield return null;
        SetStage("Arrived!");

        if (levelIntro && gen != null)
            yield return Arrival(gen);
        else
            yield return UIAnim.Wait(0.25f);

        yield return UIAnim.Fade(group, 1f, 0f, FadeTime);
        active = null;
        Destroy(gameObject);
    }

    /// <summary>Xe chậm dần dừng trước căn nhà ma, hiện số màn + tên nhà + chỉ tiêu.</summary>
    private IEnumerator Arrival(LevelGenerator gen)
    {
        StartCoroutine(UIAnim.Fade(barGroup, 1f, 0f, 0.4f));

        // Căn nhà trượt vào cùng tốc độ đường, xe phanh lại
        house.gameObject.SetActive(true);
        Vector2 houseFrom = new Vector2(1350f, GroundY - 10f);
        Vector2 houseTo = new Vector2(430f, GroundY - 10f);
        Vector2 vanFrom = vanBase;
        Vector2 vanTo = vanBase + new Vector2(90f, 0f);
        yield return UIAnim.Tween(1.8f, k => 1f - Mathf.Pow(1f - k, 2f), k =>
        {
            speed = Mathf.Lerp(CruiseSpeed, 0f, k);
            house.anchoredPosition = Vector2.Lerp(houseFrom, houseTo, k);
            vanBase = Vector2.Lerp(vanFrom, vanTo, k);
        });
        speed = 0f;

        // Đèn trong nhà bật lên từng ô
        for (int i = 0; i < glows.Count; i++)
        {
            glows[i] = (glows[i].img, 0f);
            glows[i].img.enabled = true;
            yield return UIAnim.Wait(0.12f);
        }

        int level = GameSession.LevelNumber;
        string houseName = GameSession.HouseName(gen.Seed).ToUpperInvariant();
        RenovationManager rm = RenovationManager.Instance;
        string quota = rm != null ? $"Quota  ${rm.MoneyGoal}" : "";

        levelText.text = $"HOUSE  {level}";
        StartCoroutine(UIAnim.Move(levelText.rectTransform, new Vector2(0f, 470f), new Vector2(0f, 410f), 0.45f, UIAnim.OutBack));
        yield return UIAnim.Tween(0.4f, UIAnim.OutCubic, k => levelText.alpha = k);

        nameText.alpha = 1f;
        yield return UIAnim.Typewriter(nameText, houseName, 26f);
        yield return UIAnim.Tween(0.4f, UIAnim.OutCubic, k => quotaText.alpha = k);
        quotaText.text = quota + $"      Difficulty  {Mathf.RoundToInt(gen.Difficulty * 100f)}%";

        yield return UIAnim.Wait(1.8f);
    }

    private void SetStage(string text)
    {
        if (stageText != null) stageText.text = text;
    }

    // ================================================================ Animation mỗi frame

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        float t = Time.unscaledTime;

        // Cuộn các lớp cảnh, lớp xa chạy chậm hơn
        foreach (Layer layer in layers)
        {
            float dx = speed * layer.factor * dt;
            foreach (RectTransform rt in layer.items)
            {
                Vector2 p = rt.anchoredPosition;
                p.x -= dx;
                if (p.x < -layer.wrapWidth * 0.5f) p.x += layer.wrapWidth;
                rt.anchoredPosition = p;
            }
        }

        // Xe nhún theo mặt đường, bánh quay theo tốc độ
        float moving = speed / CruiseSpeed;
        if (van != null)
            van.anchoredPosition = vanBase + new Vector2(0f, Mathf.Abs(Mathf.Sin(t * 9f)) * 4f * moving + Mathf.Sin(t * 23f) * 1.2f * moving);
        foreach (RectTransform w in wheels) w.Rotate(0f, 0f, -speed * dt * 1.3f);

        // Đèn pha nhấp nháy rất nhẹ
        if (beam != null) beam.color = new Color(1f, 0.92f, 0.7f, 0.22f + Mathf.PerlinNoise(t * 3f, 0f) * 0.06f);

        // Sao lấp lánh
        for (int i = 0; i < stars.Count; i++)
            stars[i].color = new Color(1f, 1f, 0.95f, 0.25f + 0.5f * Mathf.PerlinNoise(i * 7.3f, t * 0.8f));

        UpdateDust(dt, moving);
        UpdateGlows(dt);
        UpdateBar(dt, t);
    }

    private void UpdateDust(float dt, float moving)
    {
        dustTimer -= dt;
        if (moving > 0.1f && dustTimer <= 0f && van != null)
        {
            dustTimer = 0.07f;
            Image d = UIFactory.Image(scene, "Dust", ProceduralSprites.SoftCircle, new Color(0.6f, 0.55f, 0.5f, 0.35f), new Vector2(0.5f, 0.5f),
                van.anchoredPosition + new Vector2(-140f, -135f + Random.Range(-6f, 6f)), new Vector2(28f, 28f));
            d.rectTransform.SetSiblingIndex(van.GetSiblingIndex());
            dust.Add((d.rectTransform, d, 0f));
        }

        for (int i = dust.Count - 1; i >= 0; i--)
        {
            var (rt, img, age) = dust[i];
            age += dt;
            if (age > 0.9f || rt == null)
            {
                if (rt != null) Destroy(rt.gameObject);
                dust.RemoveAt(i);
                continue;
            }
            rt.anchoredPosition += new Vector2(-(speed * 0.8f + 40f) * dt, 25f * dt);
            rt.sizeDelta = Vector2.one * Mathf.Lerp(28f, 90f, age / 0.9f);
            img.color = new Color(0.6f, 0.55f, 0.5f, 0.35f * (1f - age / 0.9f));
            dust[i] = (rt, img, age);
        }
    }

    private void UpdateGlows(float dt)
    {
        for (int i = 0; i < glows.Count; i++)
        {
            var (img, timer) = glows[i];
            if (!img.enabled) continue;
            timer -= dt;
            if (timer <= 0f)
            {
                bool on = Random.value > 0.2f;
                img.color = on ? new Color(1f, 0.78f, 0.35f, Random.Range(0.7f, 1f)) : new Color(1f, 0.78f, 0.35f, 0.1f);
                timer = on ? Random.Range(0.2f, 1.2f) : Random.Range(0.04f, 0.16f);
            }
            glows[i] = (img, timer);
        }
    }

    private void UpdateBar(float dt, float t)
    {
        shownProgress = Mathf.MoveTowards(shownProgress, targetProgress, dt * 0.9f);
        if (barFill != null) barFill.anchorMax = new Vector2(Mathf.Max(0.02f, shownProgress), 1f);
        if (barTip != null)
        {
            barTip.anchorMin = barTip.anchorMax = new Vector2(Mathf.Max(0.02f, shownProgress), 0.5f);
            float pulse = 1f + 0.15f * Mathf.Sin(t * 8f);
            barTip.localScale = new Vector3(pulse, pulse, 1f);
        }
        if (percentText != null) percentText.text = Mathf.RoundToInt(shownProgress * 100f) + "%";
        if (loadingText != null) loadingText.text = "LOADING" + new string('.', 1 + (int)(t * 3f) % 3);
    }

    // ================================================================ Dựng UI

    private void Build(Transform root)
    {
        group = root.GetComponent<CanvasGroup>();
        group.blocksRaycasts = true;

        // Bầu trời
        var sky = UIFactory.Image(root, "Sky", null, new Color(0.035f, 0.04f, 0.06f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(sky.rectTransform);
        scene = UIFactory.Stretch(UIFactory.Rect(root, "Scene", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero));

        for (int i = 0; i < 40; i++)
        {
            float s = Random.Range(2f, 5f);
            stars.Add(UIFactory.Image(scene, "Star", ProceduralSprites.Circle, Color.white, new Vector2(0.5f, 0.5f),
                new Vector2(Random.Range(-960f, 960f), Random.Range(-60f, 520f)), new Vector2(s, s)));
        }
        UIFactory.Image(scene, "MoonGlow", ProceduralSprites.SoftCircle, new Color(0.9f, 0.88f, 0.75f, 0.14f), new Vector2(0.5f, 0.5f), new Vector2(620f, 330f), new Vector2(460f, 460f));
        UIFactory.Image(scene, "Moon", ProceduralSprites.Circle, new Color(0.9f, 0.88f, 0.78f), new Vector2(0.5f, 0.5f), new Vector2(620f, 330f), new Vector2(120f, 120f));

        // Lớp cảnh cuộn: đồi xa -> đồi gần -> rừng cây -> mặt đất + vạch đường
        AddRepeat("HillsFar", ProceduralSprites.Hill, new Color(0.075f, 0.08f, 0.1f), 5, 620f, GroundY - 2f, new Vector2(900f, 330f), new Vector2(760f, 260f), 0.12f);
        AddRepeat("HillsNear", ProceduralSprites.Hill, new Color(0.055f, 0.06f, 0.075f), 6, 520f, GroundY - 2f, new Vector2(700f, 210f), new Vector2(560f, 160f), 0.3f);
        AddRepeat("Trees", ProceduralSprites.Tree, new Color(0.035f, 0.04f, 0.05f), 28, 110f, GroundY - 4f, new Vector2(110f, 170f), new Vector2(60f, 90f), 0.6f);

        var ground = UIFactory.Image(scene, "Ground", null, new Color(0.03f, 0.03f, 0.035f), new Vector2(0.5f, 0f), Vector2.zero, Vector2.zero);
        RectTransform grt = ground.rectTransform;
        grt.anchorMin = new Vector2(0f, 0f);
        grt.anchorMax = new Vector2(1f, 0f);
        grt.pivot = new Vector2(0.5f, 0f);
        grt.sizeDelta = new Vector2(0f, 540f + GroundY);
        grt.anchoredPosition = Vector2.zero;
        AddRepeat("RoadDashes", null, new Color(0.75f, 0.62f, 0.3f, 0.55f), 14, 170f, GroundY - 70f, new Vector2(80f, 7f), new Vector2(80f, 7f), 1f);

        // Căn nhà ma (ẩn tới lúc tới nơi): ánh đèn nằm SAU lỗ cửa sổ
        house = UIFactory.Rect(scene, "House", new Vector2(0.5f, 0.5f), new Vector2(1350f, GroundY - 10f), new Vector2(520f, 520f));
        house.pivot = new Vector2(0.5f, 0f);
        foreach (Rect w in ProceduralSprites.HauntedWindows)
        {
            Image g = UIFactory.Image(house, "Glow", null, new Color(1f, 0.78f, 0.35f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            RectTransform rt = g.rectTransform;
            rt.anchorMin = new Vector2(w.xMin, w.yMin);
            rt.anchorMax = new Vector2(w.xMax, w.yMax);
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            g.enabled = false;
            glows.Add((g, 0f));
        }
        Image houseImg = UIFactory.Image(house, "Silhouette", ProceduralSprites.HauntedHouse, new Color(0.15f, 0.15f, 0.18f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(houseImg.rectTransform);
        house.gameObject.SetActive(false);

        // Xe tải + đèn pha + bánh
        vanBase = new Vector2(-300f, GroundY - 50f);
        beam = UIFactory.Image(scene, "Beam", ProceduralSprites.Beam, new Color(1f, 0.92f, 0.7f, 0.25f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(460f, 220f));
        van = UIFactory.Image(scene, "Van", ProceduralSprites.Van, new Color(0.82f, 0.78f, 0.7f), new Vector2(0.5f, 0.5f), vanBase, new Vector2(320f, 320f)).rectTransform;
        beam.rectTransform.SetParent(van, false);
        beam.rectTransform.pivot = new Vector2(0f, 0.5f);
        beam.rectTransform.anchoredPosition = new Vector2(150f, -82f);
        beam.transform.SetAsFirstSibling();
        foreach (Vector2 w in ProceduralSprites.VanWheels)
        {
            Image wheel = UIFactory.Image(van, "Wheel", ProceduralSprites.Wheel, new Color(0.25f, 0.24f, 0.23f), new Vector2(0.5f, 0.5f),
                new Vector2((w.x - 0.5f) * 320f, (w.y - 0.5f) * 320f), new Vector2(66f, 66f));
            wheels.Add(wheel.rectTransform);
        }

        // Viền tối mép màn hình
        var vig = UIFactory.Image(root, "Vignette", ProceduralSprites.Vignette, new Color(0f, 0f, 0f, 0.85f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(vig.rectTransform);

        BuildProgressBar(root);

        // Chữ giới thiệu màn (hiện khi tới nơi)
        levelText = UIFactory.Text(root, "Level", "", 40f, Gold, new Vector2(0.5f, 0.5f), new Vector2(0f, 410f), new Vector2(900f, 60f));
        levelText.fontStyle = FontStyles.Bold;
        levelText.characterSpacing = 18f;
        levelText.alpha = 0f;
        nameText = UIFactory.Text(root, "Name", "", 86f, new Color(0.97f, 0.94f, 0.88f), new Vector2(0.5f, 0.5f), new Vector2(0f, 335f), new Vector2(1700f, 110f));
        nameText.fontStyle = FontStyles.Bold;
        nameText.characterSpacing = 6f;
        quotaText = UIFactory.Text(root, "Quota", "", 30f, new Color(0.8f, 0.76f, 0.68f), new Vector2(0.5f, 0.5f), new Vector2(0f, 265f), new Vector2(1200f, 50f));
        quotaText.alpha = 0f;
    }

    /// <summary>Thanh tiến độ to, viền rõ, % nằm trong thanh, đầu thanh phát sáng; dòng trạng thái bên dưới.</summary>
    private void BuildProgressBar(Transform root)
    {
        RectTransform holder = UIFactory.Rect(root, "Progress", new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(1000f, 200f));
        barGroup = holder.gameObject.AddComponent<CanvasGroup>();

        loadingText = UIFactory.Text(holder, "Loading", "LOADING.", 44f, new Color(0.97f, 0.94f, 0.88f), new Vector2(0.5f, 0.5f), new Vector2(0f, 62f), new Vector2(600f, 60f));
        loadingText.fontStyle = FontStyles.Bold;
        loadingText.characterSpacing = 14f;

        // Viền ngoài sáng + nền tối bên trong để thanh nổi trên nền đêm
        UIFactory.Image(holder, "Frame", ProceduralSprites.RoundRect, new Color(0.95f, 0.9f, 0.8f, 0.9f), new Vector2(0.5f, 0.5f), new Vector2(0f, 0f), new Vector2(908f, 50f));
        Image back = UIFactory.Image(holder, "Back", ProceduralSprites.RoundRect, new Color(0.08f, 0.07f, 0.06f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900f, 42f));
        back.gameObject.AddComponent<Mask>().showMaskGraphic = true;

        Image fill = UIFactory.Image(back.transform, "Fill", ProceduralSprites.RoundRect, Gold, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
        barFill = fill.rectTransform;
        barFill.anchorMin = Vector2.zero;
        barFill.anchorMax = new Vector2(0.02f, 1f);
        barFill.pivot = new Vector2(0f, 0.5f);
        barFill.offsetMin = barFill.offsetMax = Vector2.zero;

        // Vạch chia 10% cho dễ ước lượng
        for (int i = 1; i < 10; i++)
            UIFactory.Image(back.transform, "Tick", null, new Color(0f, 0f, 0f, 0.35f), new Vector2(i / 10f, 0.5f), Vector2.zero, new Vector2(3f, 42f));

        Image tip = UIFactory.Image(back.transform, "Tip", ProceduralSprites.SoftCircle, new Color(1f, 0.95f, 0.75f, 0.9f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(70f, 70f));
        barTip = tip.rectTransform;

        percentText = UIFactory.Text(back.transform, "Percent", "0%", 30f, Color.white, new Vector2(0.5f, 0.5f), new Vector2(0f, 1f), new Vector2(300f, 42f));
        percentText.fontStyle = FontStyles.Bold;
        percentText.outlineWidth = 0.25f;
        percentText.outlineColor = new Color32(0, 0, 0, 255);

        stageText = UIFactory.Text(holder, "Stage", "", 28f, new Color(0.85f, 0.8f, 0.72f), new Vector2(0.5f, 0.5f), new Vector2(0f, -50f), new Vector2(900f, 40f));
        stageText.fontStyle = FontStyles.Italic;
    }

    /// <summary>Một lớp cảnh lặp lại: count vật, khoảng cách ~spacing, kích thước ngẫu nhiên giữa sizeA..sizeB.</summary>
    private void AddRepeat(string name, Sprite sprite, Color color, int count, float spacing, float y, Vector2 sizeA, Vector2 sizeB, float factor)
    {
        var layer = new Layer { factor = factor, wrapWidth = count * spacing };
        float start = -layer.wrapWidth * 0.5f;
        for (int i = 0; i < count; i++)
        {
            Vector2 size = Vector2.Lerp(sizeA, sizeB, Random.value);
            float x = start + i * spacing + Random.Range(-spacing * 0.25f, spacing * 0.25f);
            Image img = UIFactory.Image(scene, name, sprite, color, new Vector2(0.5f, 0.5f), new Vector2(x, y), size);
            if (sprite != null) img.rectTransform.pivot = new Vector2(0.5f, 0f);
            layer.items.Add(img.rectTransform);
        }
        layers.Add(layer);
    }
}
