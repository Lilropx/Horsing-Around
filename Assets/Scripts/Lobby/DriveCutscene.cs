using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Cảnh chuyển từ xe tải (phòng chờ) tới căn nhà: phim ngắn 3D dựng bằng code ở chỗ khuất (y = -2000), sống qua đổi scene.
///  1. Xe tải công ty lao tới trên đường đêm, đèn pha rọi thẳng máy quay.
///  2. Máy quay chạy song song thân xe, cột đèn đường vụt qua.
///  3. Toàn cảnh: căn nhà ma trên đồi, cửa sổ chập chờn; xe chậm dần dừng trước cổng. Hiện "HOUSE n" + tên nhà + độ nguy hiểm.
/// Giữ ở cảnh 3 tới khi căn nhà sinh xong (chơi đơn: tự nạp scene; online: NGO nạp, mọi máy cùng chiếu) rồi mờ vào game.
/// Đang chiếu thì khoá điều khiển nhân vật trong nhà mới.
/// </summary>
public class DriveCutscene : MonoBehaviour
{
    public static bool Playing => active != null;
    private static DriveCutscene active;

    private const float ShotA = 2.6f, ShotB = 5.2f, MinLength = 9.5f, MaxWait = 30f;
    private static readonly Vector3 Origin = new Vector3(0f, -2000f, 0f);

    private Transform root, truck, camT;
    private readonly List<Transform> wheels = new List<Transform>();
    private readonly List<(Renderer r, float phase)> windows = new List<(Renderer, float)>();
    private Camera cam;
    private Canvas canvas;
    private Image fader;
    private TextMeshProUGUI houseNo, houseName, info;
    private AudioSource engine;
    private Material windowOn, windowOff;

    private string levelScene;
    private int seed;
    private float difficulty;
    private float t, truckZ = -120f, truckSpeed = 16f;
    private bool titleShown, ending;
    private readonly List<(Behaviour b, bool was)> frozen = new List<(Behaviour, bool)>();

    // ================================================================ API

    /// <summary>Chơi đơn: chiếu cảnh rồi tự nạp scene căn nhà.</summary>
    public static void PlayAndLoad(string scene, int seed, float difficulty)
    {
        DriveCutscene c = Begin(seed, difficulty, scene);
        c.StartCoroutine(c.LoadAfter(scene, 1.1f));
    }

    /// <summary>Bắt đầu chiếu (online: mọi máy gọi khi nhận hợp đồng; scene do NGO nạp).</summary>
    public static DriveCutscene Begin(int seed, float difficulty, string levelScene)
    {
        if (active != null) return active;
        var go = new GameObject("DriveCutscene");
        DontDestroyOnLoad(go);
        active = go.AddComponent<DriveCutscene>();
        active.seed = seed;
        active.difficulty = difficulty;
        active.levelScene = levelScene;
        active.Build();
        return active;
    }

    private IEnumerator LoadAfter(string scene, float delay)
    {
        yield return new WaitForSecondsRealtime(delay);
        AsyncOperation op = SceneManager.LoadSceneAsync(scene);
        if (op == null) { End(); yield break; }
    }

    private void OnDestroy()
    {
        Unfreeze();
        ShowGameUi();
        if (canvas != null) Destroy(canvas.gameObject);
        if (active == this) active = null;
    }

    // ================================================================ Dựng phim trường

    private void Build()
    {
        Time.timeScale = 1f;
        root = new GameObject("Set").transform;
        root.SetParent(transform, false);
        root.position = Origin;

        var night = new Color(0.06f, 0.08f, 0.15f);
        var camGo = new GameObject("CutsceneCam");
        camGo.transform.SetParent(transform, false);
        cam = camGo.AddComponent<Camera>();
        cam.depth = 80;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = night;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 320f;
        cam.fieldOfView = 50f;
        camT = cam.transform;

        // Trăng (chỉ tồn tại trong lúc chiếu)
        var moon = new GameObject("Moonlight").AddComponent<Light>();
        moon.transform.SetParent(root, false);
        moon.type = LightType.Directional;
        moon.color = new Color(0.55f, 0.65f, 1f);
        moon.intensity = 0.9f;
        moon.shadows = LightShadows.Soft;
        moon.transform.rotation = Quaternion.Euler(35f, -30f, 0f);
        Box(root, "MoonDisc", new Vector3(-70f, 75f, 230f), Vector3.one * 14f, Emissive(new Color(0.95f, 0.95f, 0.85f), 2.2f), PrimitiveType.Sphere);

        Material ground = Lit(new Color(0.09f, 0.11f, 0.08f), 0.05f);
        Material asphalt = Lit(new Color(0.07f, 0.07f, 0.08f), 0.3f);
        Material paint = Emissive(new Color(0.85f, 0.75f, 0.35f), 0.25f);
        Box(root, "Ground", new Vector3(0f, -0.1f, 40f), new Vector3(400f, 0.2f, 420f), ground);
        Box(root, "Road", new Vector3(0f, 0.01f, -40f), new Vector3(7f, 0.02f, 240f), asphalt);
        Box(root, "Driveway", new Vector3(6f, 0.012f, 52f), new Vector3(9f, 0.02f, 4f), asphalt);
        for (float z = -158f; z < 78f; z += 6f) Box(root, "Dash", new Vector3(0f, 0.03f, z), new Vector3(0.15f, 0.01f, 2.4f), paint);

        // Cột đèn đường
        Material pole = Lit(new Color(0.2f, 0.2f, 0.22f), 0.4f);
        Material bulb = Emissive(new Color(1f, 0.8f, 0.45f), 3f);
        for (float z = -140f; z <= 40f; z += 24f)
        {
            Box(root, "Pole", new Vector3(-5f, 3f, z), new Vector3(0.18f, 6f, 0.18f), pole);
            Box(root, "Arm", new Vector3(-4.2f, 5.95f, z), new Vector3(1.6f, 0.12f, 0.2f), pole);
            Box(root, "Bulb", new Vector3(-3.5f, 5.8f, z), new Vector3(0.5f, 0.12f, 0.3f), bulb);
            var l = new GameObject("StreetLight").AddComponent<Light>();
            l.transform.SetParent(root, false);
            l.transform.localPosition = new Vector3(-3.5f, 5.5f, z);
            l.type = LightType.Point;
            l.color = new Color(1f, 0.75f, 0.45f);
            l.range = 13f;
            l.intensity = 2.2f;
        }

        // Rừng cây hai bên đường
        var rng = new System.Random(seed);
        Material bark = Lit(new Color(0.12f, 0.09f, 0.07f), 0.1f);
        Material leaf = Lit(new Color(0.05f, 0.09f, 0.06f), 0.05f);
        for (int i = 0; i < 70; i++)
        {
            float side = rng.NextDouble() < 0.5 ? -1f : 1f;
            float x = side * (9f + (float)rng.NextDouble() * 40f);
            float z = -150f + (float)rng.NextDouble() * 210f;
            if (x > 0f && z > 35f && x < 30f) continue; // chừa chỗ cho căn nhà
            float h = 4f + (float)rng.NextDouble() * 5f;
            Box(root, "Trunk", new Vector3(x, h * 0.35f, z), new Vector3(0.35f, h * 0.7f, 0.35f), bark, PrimitiveType.Cylinder);
            Box(root, "Crown", new Vector3(x, h * 0.85f, z), new Vector3(h * 0.55f, h * 0.7f, h * 0.55f), leaf, PrimitiveType.Sphere);
        }

        BuildHouse(new Vector3(16f, 0f, 58f), rng);
        BuildTruck();

        // Âm thanh máy xe (2D)
        engine = gameObject.AddComponent<AudioSource>();
        engine.clip = AudioLibrary.Pick("Lobby/Engine", () => ProceduralAudio.Growl(0.45f));
        engine.loop = true;
        engine.spatialBlend = 0f;
        engine.volume = 0f;
        if (engine.clip != null) engine.Play();

        // Chữ + màn đen
        canvas = UIFactory.Canvas("DriveCutsceneUI", 950, true);
        houseNo = UIFactory.Text(canvas.transform, "No", "", 46f, new Color(0.98f, 0.72f, 0.25f), new Vector2(0.5f, 0f), new Vector2(0f, 250f), new Vector2(1200f, 70f));
        houseNo.fontStyle = FontStyles.Bold;
        houseName = UIFactory.Text(canvas.transform, "Name", "", 64f, new Color(0.95f, 0.92f, 0.86f), new Vector2(0.5f, 0f), new Vector2(0f, 175f), new Vector2(1600f, 90f));
        houseName.fontStyle = FontStyles.Bold;
        info = UIFactory.Text(canvas.transform, "Info", "", 30f, new Color(0.8f, 0.8f, 0.82f), new Vector2(0.5f, 0f), new Vector2(0f, 110f), new Vector2(1400f, 50f));
        foreach (TextMeshProUGUI tt in new[] { houseNo, houseName, info }) tt.alpha = 0f;
        fader = UIFactory.Image(canvas.transform, "Fade", null, Color.black, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(fader.rectTransform);
        fader.raycastTarget = true;
        StartCoroutine(FadeTo(0f, 0.6f));
    }

    private void BuildHouse(Vector3 at, System.Random rng)
    {
        Transform h = new GameObject("HauntedHouse").transform;
        h.SetParent(root, false);
        h.localPosition = at;
        h.localRotation = Quaternion.Euler(0f, 90f, 0f); // mặt tiền (-Z) nhìn ra đường (-X)
        Material wall = Lit(new Color(0.2f, 0.18f, 0.2f), 0.1f);
        Material roof = Lit(new Color(0.1f, 0.08f, 0.1f), 0.2f);
        Material trim = Lit(new Color(0.3f, 0.27f, 0.25f), 0.1f);
        windowOn = Emissive(new Color(1f, 0.75f, 0.3f), 2.4f);
        windowOff = Lit(new Color(0.05f, 0.05f, 0.07f), 0.6f);

        Box(h, "Body", new Vector3(0f, 2.6f, 0f), new Vector3(11f, 5.2f, 7f), wall);
        Box(h, "Upper", new Vector3(-1.5f, 6.4f, 0f), new Vector3(7f, 2.6f, 6f), wall);
        Box(h, "RoofL", new Vector3(-1.5f, 8.4f, -1.6f), new Vector3(7.6f, 0.35f, 4.2f), roof).localRotation = Quaternion.Euler(-38f, 0f, 0f);
        Box(h, "RoofR", new Vector3(-1.5f, 8.4f, 1.6f), new Vector3(7.6f, 0.35f, 4.2f), roof).localRotation = Quaternion.Euler(38f, 0f, 0f);
        Box(h, "LowRoof", new Vector3(3.8f, 5.4f, 0f), new Vector3(3.6f, 0.3f, 7.4f), roof);
        Box(h, "Tower", new Vector3(4.2f, 7.2f, -2f), new Vector3(2f, 4f, 2f), wall);
        Box(h, "Spire", new Vector3(4.2f, 9.8f, -2f), new Vector3(1.5f, 1.8f, 1.5f), roof).localRotation = Quaternion.Euler(0f, 45f, 0f);
        Box(h, "Chimney", new Vector3(-3.8f, 9f, 1.5f), new Vector3(0.8f, 2.4f, 0.8f), trim);
        Box(h, "Porch", new Vector3(0f, 0.25f, -4.2f), new Vector3(6f, 0.5f, 1.6f), trim);
        Box(h, "Door", new Vector3(0f, 1.6f, -3.52f), new Vector3(1.2f, 2.2f, 0.1f), Lit(new Color(0.18f, 0.1f, 0.06f), 0.2f));
        // Cửa sổ: vài ô sáng chập chờn
        Vector3[] wins =
        {
            new Vector3(-3.6f, 1.9f, -3.52f), new Vector3(3.6f, 1.9f, -3.52f), new Vector3(-3.6f, 4f, -3.52f), new Vector3(-0.2f, 4f, -3.52f),
            new Vector3(3.6f, 4f, -3.52f), new Vector3(-3f, 6.5f, -3.02f), new Vector3(0f, 6.5f, -3.02f), new Vector3(4.2f, 7.6f, -3.02f),
        };
        foreach (Vector3 w in wins)
        {
            Box(h, "Frame", w + new Vector3(0f, 0f, 0.02f), new Vector3(1.2f, 1.5f, 0.05f), trim);
            Transform glass = Box(h, "Window", w - new Vector3(0f, 0f, 0.02f), new Vector3(0.95f, 1.25f, 0.04f), windowOff);
            windows.Add((glass.GetComponent<Renderer>(), (float)rng.NextDouble() * 10f));
        }
        var glow = new GameObject("HouseGlow").AddComponent<Light>();
        glow.transform.SetParent(h, false);
        glow.transform.localPosition = new Vector3(0f, 3f, -6f);
        glow.type = LightType.Point;
        glow.color = new Color(1f, 0.7f, 0.35f);
        glow.range = 14f;
        glow.intensity = 2.5f;
        // Đèn trăng rọi nghiêng làm nổi khối căn nhà
        var rim = new GameObject("HouseRim").AddComponent<Light>();
        rim.transform.SetParent(h, false);
        rim.transform.localPosition = new Vector3(-6f, 14f, -16f);
        rim.transform.LookAt(h.position + Vector3.up * 4f);
        rim.type = LightType.Spot;
        rim.spotAngle = 70f;
        rim.range = 40f;
        rim.intensity = 5f;
        rim.color = new Color(0.6f, 0.7f, 1f);
        // Hàng rào + cây chết
        Material fence = Lit(new Color(0.15f, 0.13f, 0.12f), 0.1f);
        for (int i = -7; i <= 7; i++)
        {
            if (Mathf.Abs(i) <= 1) continue; // cổng
            Box(h, "Picket", new Vector3(i * 0.9f, 0.6f, -8f), new Vector3(0.12f, 1.2f, 0.08f), fence);
        }
        Box(h, "Rail", new Vector3(-4.2f, 0.85f, -8f), new Vector3(5.4f, 0.08f, 0.06f), fence);
        Box(h, "Rail2", new Vector3(4.2f, 0.85f, -8f), new Vector3(5.4f, 0.08f, 0.06f), fence);
        Transform dead = Box(h, "DeadTree", new Vector3(-7.5f, 2.5f, -5f), new Vector3(0.4f, 5f, 0.4f), fence, PrimitiveType.Cylinder);
        Box(h, "Branch", new Vector3(-7f, 4.2f, -5f), new Vector3(0.15f, 2.2f, 0.15f), fence, PrimitiveType.Cylinder).localRotation = Quaternion.Euler(0f, 0f, -50f);
        Box(h, "Branch2", new Vector3(-8.1f, 3.6f, -5f), new Vector3(0.12f, 1.8f, 0.12f), fence, PrimitiveType.Cylinder).localRotation = Quaternion.Euler(0f, 0f, 45f);
    }

    private void BuildTruck()
    {
        truck = new GameObject("Truck").transform;
        truck.SetParent(root, false);
        Material body = Lit(new Color(0.82f, 0.8f, 0.74f), 0.35f);
        Material cabM = Lit(new Color(0.75f, 0.22f, 0.16f), 0.5f);
        Material glass = Lit(new Color(0.05f, 0.08f, 0.14f), 0.95f);
        Material tire = Lit(new Color(0.05f, 0.05f, 0.05f), 0.2f);
        Material head = Emissive(new Color(1f, 0.95f, 0.8f), 4f);
        Material tail = Emissive(new Color(1f, 0.1f, 0.08f), 2.5f);
        Box(truck, "Cargo", new Vector3(0f, 1.75f, -0.8f), new Vector3(2.3f, 2.5f, 4.6f), body);
        Box(truck, "Cab", new Vector3(0f, 1.35f, 2.35f), new Vector3(2.2f, 1.9f, 1.7f), cabM);
        Box(truck, "Windshield", new Vector3(0f, 1.75f, 3.21f), new Vector3(1.9f, 0.8f, 0.05f), glass);
        Box(truck, "Bumper", new Vector3(0f, 0.45f, 3.25f), new Vector3(2.3f, 0.3f, 0.15f), Lit(new Color(0.25f, 0.25f, 0.27f), 0.6f));
        Box(truck, "HeadL", new Vector3(-0.75f, 0.85f, 3.22f), new Vector3(0.35f, 0.2f, 0.05f), head);
        Box(truck, "HeadR", new Vector3(0.75f, 0.85f, 3.22f), new Vector3(0.35f, 0.2f, 0.05f), head);
        Box(truck, "TailL", new Vector3(-1f, 0.8f, -3.12f), new Vector3(0.25f, 0.3f, 0.05f), tail);
        Box(truck, "TailR", new Vector3(1f, 0.8f, -3.12f), new Vector3(0.25f, 0.3f, 0.05f), tail);
        foreach (float z in new[] { 2.2f, -2.2f })
            foreach (float x in new[] { -1.1f, 1.1f })
            {
                Transform w = Box(truck, "Wheel", new Vector3(x, 0.45f, z), new Vector3(0.9f, 0.18f, 0.9f), tire, PrimitiveType.Cylinder);
                w.localRotation = Quaternion.Euler(0f, 0f, 90f);
                wheels.Add(w);
            }
        foreach (float side in new[] { -1f, 1f })
        {
            var logo = new GameObject("Logo").AddComponent<TextMeshPro>();
            logo.transform.SetParent(truck, false);
            logo.transform.localPosition = new Vector3(side * 1.16f, 1.9f, -0.8f);
            logo.transform.localRotation = Quaternion.Euler(0f, side * -90f, 0f);
            logo.text = "<b>HAUNTSTEAD</b>\n<size=60%>RENOVATION CO.</size>";
            logo.fontSize = 4.6f;
            logo.alignment = TextAlignmentOptions.Center;
            logo.color = new Color(0.75f, 0.2f, 0.15f);
            logo.rectTransform.sizeDelta = new Vector2(4.5f, 2.2f);
        }
        foreach (float x in new[] { -0.75f, 0.75f })
        {
            var beam = new GameObject("Headlight").AddComponent<Light>();
            beam.transform.SetParent(truck, false);
            beam.transform.localPosition = new Vector3(x, 0.9f, 3.4f);
            beam.transform.localRotation = Quaternion.Euler(8f, 0f, 0f);
            beam.type = LightType.Spot;
            beam.spotAngle = 55f;
            beam.range = 35f;
            beam.intensity = 6f;
            beam.color = new Color(1f, 0.95f, 0.85f);
        }
        var fill = new GameObject("TruckFill").AddComponent<Light>();
        fill.transform.SetParent(truck, false);
        fill.transform.localPosition = new Vector3(-3f, 4f, 0f);
        fill.type = LightType.Point;
        fill.range = 9f;
        fill.intensity = 2.2f;
        fill.color = new Color(0.75f, 0.8f, 1f);
        truck.localPosition = new Vector3(1.6f, 0f, truckZ);
    }

    // ================================================================ Chạy phim

    private void Update()
    {
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f); // khung khựng lúc nạp nhà không làm phim nhảy cóc
        t += dt;

        // Xe: chạy đều rồi phanh dần, dừng ở cổng (z = 52)
        const float StopZ = 52f;
        float remain = StopZ - truckZ;
        float want = t < ShotB ? 16f : Mathf.Clamp(remain * 0.55f, 0f, 16f);
        truckSpeed = Mathf.MoveTowards(truckSpeed, want, dt * 8f);
        if (remain < 0.05f) truckSpeed = 0f;
        truckZ += truckSpeed * dt;
        float bob = Mathf.Sin(t * 13f) * 0.015f * Mathf.Clamp01(truckSpeed / 8f);
        truck.localPosition = new Vector3(1.6f, bob, truckZ);
        foreach (Transform w in wheels) w.Rotate(Vector3.up, truckSpeed / 0.45f * Mathf.Rad2Deg * dt, Space.Self);
        if (engine != null)
        {
            engine.volume = Mathf.Lerp(engine.volume, ending ? 0f : 0.35f + truckSpeed / 16f * 0.35f, dt * 3f);
            engine.pitch = 0.75f + truckSpeed / 16f * 0.45f;
        }

        // Cửa sổ chập chờn
        foreach (var (r, ph) in windows)
            if (r != null) r.sharedMaterial = ph < 6f || Mathf.PerlinNoise(t * 1.3f + ph, ph) > 0.4f ? windowOn : windowOff; // đa số luôn sáng, vài ô chập chờn

        UpdateCamera(dt);

        if (!titleShown && t > ShotB + 1f) { titleShown = true; StartCoroutine(ShowTitle()); }
        if (!ending && t > MinLength && (LevelReady() || t > MaxWait)) StartCoroutine(Finish());
        FreezeNewPlayer();
        HideGameUi();
    }

    private void UpdateCamera(float dt)
    {
        Vector3 truckPos = Origin + truck.localPosition;
        if (t < ShotA)
        {
            // Đứng bên đường đón xe lao tới (đèn pha rọi vào ống kính)
            camT.position = Origin + new Vector3(4.2f, 0.9f, -78f);
            camT.rotation = Quaternion.LookRotation(truckPos + Vector3.up * 1.4f - camT.position);
            cam.fieldOfView = 42f;
        }
        else if (t < ShotB)
        {
            // Chạy song song thân xe
            float k = (t - ShotA) / (ShotB - ShotA);
            camT.position = truckPos + new Vector3(-11f, 2.4f + k * 0.6f, 2.5f - k * 4f);
            camT.rotation = Quaternion.LookRotation(truckPos + new Vector3(0f, 1.6f, 0.5f) - camT.position);
            cam.fieldOfView = 48f;
        }
        else
        {
            // Toàn cảnh căn nhà, máy quay trôi nhẹ
            float k = t - ShotB;
            camT.position = Origin + new Vector3(-11f + k * 0.25f, 4.5f + k * 0.06f, 30f + k * 0.35f);
            Vector3 look = Vector3.Lerp(truckPos + Vector3.up * 1.5f, Origin + new Vector3(14f, 4f, 56f), Mathf.Clamp01(k / 3.5f));
            camT.rotation = Quaternion.Slerp(camT.rotation, Quaternion.LookRotation(look - camT.position), 1f - Mathf.Exp(-4f * dt));
            cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, 38f, dt);
        }
    }

    private IEnumerator ShowTitle()
    {
        houseNo.text = $"HOUSE  {GameSession.JobsDone + GameSession.JobsFailed + 1}";
        string danger = difficulty < 0.25f ? "<color=#8BD17C>LOW</color>" : difficulty < 0.5f ? "<color=#F2C14E>MEDIUM</color>" : "<color=#F0644B>HIGH</color>";
        info.text = GameSession.ActiveLevel > 0 ? $"Level {GameSession.ActiveLevel}      Danger: {danger}" : $"Danger: {danger}      Crew level {Mathf.Max(1, GameSession.JobLevel)}";
        for (float k = 0f; k < 1f; k += Time.unscaledDeltaTime / 0.5f) { houseNo.alpha = k; yield return null; }
        houseNo.alpha = 1f;
        houseName.alpha = 1f;
        yield return UIAnim.Typewriter(houseName, GameSession.HouseName(seed).ToUpperInvariant(), 24f);
        for (float k = 0f; k < 1f; k += Time.unscaledDeltaTime / 0.5f) { info.alpha = k; yield return null; }
        info.alpha = 1f;
    }

    private bool LevelReady()
    {
        Scene s = SceneManager.GetActiveScene();
        if (!string.IsNullOrEmpty(levelScene) && s.name != levelScene) return false;
        LevelGenerator gen = FindFirstObjectByType<LevelGenerator>();
        return gen != null && gen.Rooms.Count > 0 && Time.timeSinceLevelLoad > 0.5f;
    }

    private IEnumerator Finish()
    {
        ending = true;
        yield return FadeTo(1f, 0.6f);
        // Bỏ phim trường (đèn trăng ảnh hưởng mọi scene), giữ màn đen rồi mở dần vào game
        Destroy(root.gameObject);
        Destroy(cam.gameObject);
        foreach (TextMeshProUGUI tt in new[] { houseNo, houseName, info }) tt.alpha = 0f;
        Unfreeze();
        ShowGameUi();
        yield return new WaitForSecondsRealtime(0.15f);
        yield return FadeTo(0f, 0.7f);
        Destroy(gameObject);
    }

    private IEnumerator FadeTo(float a, float time)
    {
        float from = fader.color.a;
        for (float k = 0f; k < 1f; k += Time.unscaledDeltaTime / time)
        {
            fader.color = new Color(0f, 0f, 0f, Mathf.Lerp(from, a, k));
            yield return null;
        }
        fader.color = new Color(0f, 0f, 0f, a);
    }

    private void End()
    {
        if (!ending) StartCoroutine(Finish());
    }

    /// <summary>Ẩn HUD / UI khác của game (thanh máu, nhiệm vụ, ô đồ, tâm ngắm) trong lúc chiếu.</summary>
    private readonly List<Canvas> hiddenUi = new List<Canvas>();

    private void HideGameUi()
    {
        if (ending) return;
        foreach (Canvas c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (c == null || c == canvas || !c.isRootCanvas || !c.enabled || c.renderMode == RenderMode.WorldSpace) continue;
            if (c.GetComponentInParent<LoadingScreen>() != null) continue;
            c.enabled = false;
            hiddenUi.Add(c);
        }
    }

    private void ShowGameUi()
    {
        foreach (Canvas c in hiddenUi) if (c != null) c.enabled = true;
        hiddenUi.Clear();
    }

    /// <summary>Nhân vật trong nhà mới chưa được đi lại khi phim còn chiếu.</summary>
    private void FreezeNewPlayer()
    {
        if (ending || frozen.Count > 0 || !LevelReady()) return;
        PlayerMotor motor = FindFirstObjectByType<PlayerMotor>();
        if (motor == null) return;
        foreach (Behaviour b in new Behaviour[] { motor.GetComponent<InputManager>(), motor.GetComponent<PlayerInteract>() })
        {
            if (b == null) continue;
            frozen.Add((b, b.enabled));
            b.enabled = false;
        }
    }

    private void Unfreeze()
    {
        foreach (var (b, was) in frozen) if (b != null) b.enabled = was;
        frozen.Clear();
    }

    // ================================================================ Tiện ích dựng hình

    private static Transform Box(Transform parent, string n, Vector3 pos, Vector3 scale, Material m, PrimitiveType type = PrimitiveType.Cube)
    {
        GameObject g = GameObject.CreatePrimitive(type);
        g.name = n;
        Destroy(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        g.GetComponent<Renderer>().sharedMaterial = m;
        return g.transform;
    }

    private static Material Lit(Color c, float smooth)
    {
        var m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        return m;
    }

    private static Material Emissive(Color c, float power)
    {
        Material m = Lit(c, 0.3f);
        m.EnableKeyword("_EMISSION");
        m.SetColor("_EmissionColor", c * power);
        m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        return m;
    }
}
