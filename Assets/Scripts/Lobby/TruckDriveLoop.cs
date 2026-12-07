using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Xe tải đang chạy trên đường đêm (phòng chờ): cảnh vật ngoài cửa sau trôi lùi theo vòng lặp.
///  - Vạch kẻ đường, cột đèn đường (đèn thật lướt qua -> ánh sáng quét qua thùng xe), cây, hàng rào, hộp thư,
///    nhà xa có cửa sổ sáng; một chiếc xe chạy theo sau với đèn pha.
///  - Mỗi vật đi hết đoạn đường thì quay về đầu (đặt lại ngẫu nhiên) -> vòng lặp vô hạn.
///  - Thùng xe rung nhẹ (camera lắc khẽ + thỉnh thoảng xóc ổ gà), tiếng máy ù ù lặp (Audio/Lobby/Drive).
/// Dựng toàn bộ lúc chạy, ẩn cảnh tĩnh cũ (static batching không cho di chuyển). LobbyDirector tự gắn.
/// Hướng: đầu xe +Z, cửa sau ở z = 0, đường kéo dài về -Z.
/// </summary>
[DefaultExecutionOrder(10000)] // chạy sau PlayerLook / HeadBob để cộng thêm rung lên camera
public class TruckDriveLoop : MonoBehaviour
{
    public static TruckDriveLoop Instance { get; private set; }

    [SerializeField] private float speed = 13f;          // m/s
    [SerializeField] private float spanStart = 8f;       // vật xuất hiện ngang thân xe (vách che), trôi về sau
    [SerializeField] private float spanEnd = -62f;
    [SerializeField] private float rumble = 0.006f;      // biên độ rung camera (m)
    [SerializeField] private Vector2 bumpInterval = new Vector2(2.5f, 6f);

    private class Mover
    {
        public Transform t;
        public float speedScale = 1f;
        public System.Action<Mover> onWrap;
    }

    private readonly List<Mover> movers = new List<Mover>();
    private Material asphalt, yellow, darkMetal, glowOrange, trunk, leaves, leavesDark, wood, house, roof, window, white, red;
    private Mesh box;
    private Transform sceneryRoot;
    private Transform car;
    private float carPhase;
    private float speedMul = 1f;
    private float bumpTimer, bump;
    private Vector3 lastOffset, lastWritten;
    private Camera cam;
    private AudioSource engine;
    private System.Random rnd;

    private float Span => spanStart - spanEnd;

    private void Awake()
    {
        Instance = this;
        rnd = new System.Random(1234);
        box = BoxMesh();
        Materials();
        HideStaticScenery();
        sceneryRoot = new GameObject("MovingScenery").transform;
        sceneryRoot.SetParent(transform, false);
        Build();
        bumpTimer = R(bumpInterval.x, bumpInterval.y);

        engine = gameObject.AddComponent<AudioSource>();
        engine.clip = AudioLibrary.Pick("Lobby/Drive", () => ProceduralAudio.Growl(0.35f));
        engine.loop = true;
        engine.spatialBlend = 0f;
        engine.volume = 0.22f;
        engine.Play();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>Kéo cần lái: tăng tốc (gọi khi chuẩn bị chuyển cảnh tới căn nhà).</summary>
    public void Accelerate() => speedMul = 1.8f;

    // ================================================================ Dựng cảnh

    private void Build()
    {
        // Vạch kẻ giữa đường: mỗi 4 m
        for (float z = spanStart; z > spanEnd; z -= 4f)
            Add(Part("Dash", new Vector3(0f, -0.835f, z), new Vector3(0.15f, 0.02f, 1.8f), yellow));

        // Cọc tiêu / hàng rào thấp hai bên lề: mỗi 3 m
        int post = 0;
        for (float z = spanStart; z > spanEnd; z -= 3f, post++)
        {
            Add(Part("FenceL", new Vector3(-7.6f, -0.45f, z), new Vector3(0.12f, 0.8f, 0.12f), wood));
            Add(Part("FenceR", new Vector3(7.6f, -0.45f, z), new Vector3(0.12f, 0.8f, 0.12f), wood));
            if (post % 2 == 0)
            {
                Add(Part("RailL", new Vector3(-7.6f, -0.2f, z - 1.5f), new Vector3(0.06f, 0.08f, 3f), wood));
                Add(Part("RailR", new Vector3(7.6f, -0.2f, z - 1.5f), new Vector3(0.06f, 0.08f, 3f), wood));
            }
        }

        // Cột đèn đường (đèn thật): mỗi 17.5 m, so le hai bên
        int li = 0;
        for (float z = spanStart - 2f; z > spanEnd; z -= 17.5f, li++)
        {
            float side = li % 2 == 0 ? -1f : 1f;
            var pole = new GameObject("StreetLamp").transform;
            pole.SetParent(sceneryRoot, false);
            pole.localPosition = new Vector3(side * 6.2f, 0f, z);
            Part("Pole", new Vector3(0f, 2f, 0f), new Vector3(0.15f, 6f, 0.15f), darkMetal, pole);
            Part("Arm", new Vector3(-side * 0.6f, 4.95f, 0f), new Vector3(1.3f, 0.08f, 0.1f), darkMetal, pole);
            Part("Lamp", new Vector3(-side * 1.1f, 4.85f, 0f), new Vector3(0.6f, 0.1f, 0.25f), glowOrange, pole);
            var l = new GameObject("Light").AddComponent<Light>();
            l.transform.SetParent(pole, false);
            l.transform.localPosition = new Vector3(-side * 1.1f, 4.5f, 0f);
            l.type = LightType.Point;
            l.color = new Color(1f, 0.6f, 0.3f);
            l.intensity = 6f;
            l.range = 11f;
            l.shadows = LightShadows.None;
            Add(pole);
        }

        // Cây hai bên (2 hàng), hộp thư lác đác
        for (float z = spanStart; z > spanEnd; z -= 4.5f)
        {
            foreach (float side in new[] { -1f, 1f })
            {
                if (rnd.NextDouble() < 0.25) continue;
                var tree = new GameObject("Tree").transform;
                tree.SetParent(sceneryRoot, false);
                Add(tree, RandomizeTree);
                tree.localPosition = new Vector3(side * R(9f, 15f), 0f, z + R(-1.5f, 1.5f));
                RandomizeTree(movers[movers.Count - 1]);
            }
        }
        for (float z = spanStart; z > spanEnd; z -= 14f)
        {
            var mb = new GameObject("Mailbox").transform;
            mb.SetParent(sceneryRoot, false);
            mb.localPosition = new Vector3(R(0f, 1f) < 0.5f ? -7.1f : 7.1f, 0f, z + R(-3f, 3f));
            Part("Post", new Vector3(0f, -0.35f, 0f), new Vector3(0.08f, 1.1f, 0.08f), wood, mb);
            Part("Box", new Vector3(0f, 0.25f, 0f), new Vector3(0.25f, 0.2f, 0.45f), R(0f, 1f) < 0.5f ? red : darkMetal, mb);
            Add(mb);
        }

        // Nhà xa (trôi chậm hơn một chút cho có chiều sâu)
        for (float z = spanStart; z > spanEnd; z -= 16f)
        {
            foreach (float side in new[] { -1f, 1f })
            {
                if (rnd.NextDouble() < 0.35) continue;
                var h = new GameObject("House").transform;
                h.SetParent(sceneryRoot, false);
                h.localPosition = new Vector3(side * R(22f, 30f), 0f, z + R(-4f, 4f));
                BuildHouse(h);
                Add(h).speedScale = 0.85f;
            }
        }

        // Xe chạy theo sau (đèn pha chiếu vào thùng xe)
        car = new GameObject("FollowCar").transform;
        car.SetParent(sceneryRoot, false);
        Part("Body", new Vector3(0f, -0.25f, 0f), new Vector3(1.8f, 0.6f, 4f), darkMetal, car);
        Part("Cabin", new Vector3(0f, 0.25f, -0.3f), new Vector3(1.6f, 0.5f, 2f), darkMetal, car);
        Part("Windshield", new Vector3(0f, 0.27f, 0.72f), new Vector3(1.5f, 0.42f, 0.04f), asphalt, car);
        foreach (float x in new[] { -0.65f, 0.65f })
        {
            Part("Headlight", new Vector3(x, -0.25f, 2.01f), new Vector3(0.35f, 0.15f, 0.02f), white, car);
            var spot = new GameObject("Beam").AddComponent<Light>();
            spot.transform.SetParent(car, false);
            spot.transform.localPosition = new Vector3(x, -0.2f, 2.1f);
            spot.transform.localRotation = Quaternion.Euler(4f, 0f, 0f);
            spot.type = LightType.Spot;
            spot.spotAngle = 40f;
            spot.range = 22f;
            spot.intensity = 9f;
            spot.color = new Color(1f, 0.95f, 0.82f);
            spot.shadows = LightShadows.None;
        }
        foreach (float x in new[] { -0.9f, 0.9f })
            foreach (float z in new[] { -1.3f, 1.3f })
                Part("Wheel", new Vector3(x, -0.55f, z), new Vector3(0.2f, 0.5f, 0.5f), asphalt, car);
        car.localPosition = new Vector3(-1.6f, 0f, -18f);
    }

    private void BuildHouse(Transform h)
    {
        float w = R(5f, 8f), d = R(5f, 7f), hh = R(3f, 5f);
        Part("Walls", new Vector3(0f, hh * 0.5f - 0.9f, 0f), new Vector3(d, hh, w), house, h);
        Transform r = Part("Roof", new Vector3(0f, hh - 0.9f + 0.6f, 0f), new Vector3(d * 0.75f, d * 0.75f, w + 0.4f), roof, h);
        r.localRotation = Quaternion.Euler(0f, 0f, 45f);
        float face = h.localPosition.x > 0f ? -1f : 1f; // mặt hướng ra đường
        int windows = 1 + rnd.Next(3);
        for (int i = 0; i < windows; i++)
        {
            bool lit = rnd.NextDouble() < 0.6;
            Part("Window", new Vector3(face * (d * 0.5f + 0.02f), R(0.4f, hh - 1.6f), R(-w * 0.35f, w * 0.35f)), new Vector3(0.04f, 0.7f, 0.6f), lit ? window : asphalt, h);
        }
    }

    private void RandomizeTree(Mover m)
    {
        Transform t = m.t;
        for (int i = t.childCount - 1; i >= 0; i--) Destroy(t.GetChild(i).gameObject);
        float hgt = R(2.5f, 5f);
        Part("Trunk", new Vector3(0f, hgt * 0.25f - 0.9f, 0f), new Vector3(0.3f, hgt * 0.5f, 0.3f), trunk, t);
        int layers = 2 + rnd.Next(2);
        Material leaf = rnd.NextDouble() < 0.5 ? leaves : leavesDark;
        for (int i = 0; i < layers; i++)
        {
            float s = R(1.6f, 2.6f) * (1f - i * 0.25f);
            Transform f = Part("Leaves", new Vector3(0f, hgt * 0.45f - 0.9f + i * s * 0.55f, 0f), new Vector3(s, s * 0.8f, s), leaf, t);
            f.localRotation = Quaternion.Euler(0f, R(0f, 90f), 0f);
        }
        Vector3 p = t.localPosition;
        float side = p.x >= 0f ? 1f : -1f;
        p.x = side * R(9f, 15f);
        t.localPosition = p;
    }

    // ================================================================ Chạy

    private void Update()
    {
        float dt = Time.deltaTime;
        float v = speed * speedMul;
        foreach (Mover m in movers)
        {
            if (m.t == null) continue;
            Vector3 p = m.t.localPosition;
            p.z -= v * m.speedScale * dt;
            if (p.z < spanEnd)
            {
                p.z += Span;
                m.t.localPosition = p;
                m.onWrap?.Invoke(m);
                continue;
            }
            m.t.localPosition = p;
        }

        // Xe theo sau: lúc gần lúc xa, thỉnh thoảng lạng sang làn
        carPhase += dt;
        if (car != null)
            car.localPosition = new Vector3(-1.6f + Mathf.Sin(carPhase * 0.13f) * 0.6f, Mathf.Sin(carPhase * 9f) * 0.01f,
                -20f + Mathf.Sin(carPhase * 0.21f) * 7f);

        // Ổ gà
        bumpTimer -= dt;
        if (bumpTimer <= 0f)
        {
            bumpTimer = R(bumpInterval.x, bumpInterval.y);
            bump = 1f;
            AudioLibrary.PlayAt("Lobby/Bump", Camera.main != null ? Camera.main.transform.position : transform.position, 0.25f, 6f,
                ProceduralAudio.Knock, 0.1f, 0f);
        }
        bump = Mathf.MoveTowards(bump, 0f, dt * 2.5f);
        if (engine != null) engine.pitch = 0.9f + 0.08f * Mathf.Sin(Time.time * 0.7f) + (speedMul - 1f) * 0.4f;
    }

    private void LateUpdate()
    {
        if (cam == null)
        {
            cam = Camera.main;
            if (cam == null) return;
            // Trời đêm liền mạch phía trên tấm nền trời (không lộ skybox sáng ở mép trên cửa sau)
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.025f, 0.035f, 0.08f);
        }
        Transform ct = cam.transform;
        // Bỏ phần rung khung trước (nếu không ai ghi đè vị trí camera trong khung này)
        Vector3 baseLocal = ct.localPosition == lastWritten ? ct.localPosition - lastOffset : ct.localPosition;
        float t = Time.time;
        Vector3 off = new Vector3(
            (Mathf.PerlinNoise(t * 3.1f, 0.2f) - 0.5f) * rumble,
            (Mathf.PerlinNoise(0.7f, t * 4.3f) - 0.5f) * rumble * 1.6f - Mathf.Sin(bump * Mathf.PI * 3f) * bump * 0.03f,
            0f) * speedMul;
        ct.localPosition = baseLocal + off;
        lastOffset = off;
        lastWritten = ct.localPosition;
    }

    // ================================================================ Tiện ích

    private Mover Add(GameObject go) => Add(go.transform);

    private Mover Add(Transform t, System.Action<Mover> onWrap = null)
    {
        var m = new Mover { t = t, onWrap = onWrap };
        movers.Add(m);
        return m;
    }

    private GameObject Part(string name, Vector3 localPos, Vector3 size, Material mat) => Part(name, localPos, size, mat, sceneryRoot).gameObject;

    private Transform Part(string name, Vector3 localPos, Vector3 size, Material mat, Transform parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = size;
        go.AddComponent<MeshFilter>().sharedMesh = box;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go.transform;
    }

    private float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);

    /// <summary>Cảnh tĩnh do LobbyBuilder dựng (bị static batching, không di chuyển được) -> ẩn đi, thay bằng bản động.</summary>
    private void HideStaticScenery()
    {
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            string n = t.name;
            if (n.StartsWith("Dash") || n.StartsWith("Pole") || n.StartsWith("StreetLight")) t.gameObject.SetActive(false);
        }
    }

    private static Mesh BoxMesh()
    {
        GameObject tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Mesh m = tmp.GetComponent<MeshFilter>().sharedMesh;
        Destroy(tmp);
        return m;
    }

    private void Materials()
    {
        Material template = null;
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            if (r.sharedMaterial != null && r.sharedMaterial.shader != null && r.sharedMaterial.shader.name.Contains("Lit")) { template = r.sharedMaterial; break; }
        Material M(Color c, Color? emission = null)
        {
            var m = template != null ? new Material(template) : new Material(Shader.Find("Universal Render Pipeline/Lit"));
            if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", null);
            m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.15f);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
            if (emission.HasValue)
            {
                m.EnableKeyword("_EMISSION");
                m.SetColor("_EmissionColor", emission.Value);
            }
            else m.DisableKeyword("_EMISSION");
            return m;
        }
        asphalt = M(new Color(0.05f, 0.05f, 0.06f));
        yellow = M(new Color(0.9f, 0.75f, 0.1f), new Color(0.25f, 0.2f, 0.02f));
        darkMetal = M(new Color(0.18f, 0.19f, 0.21f));
        glowOrange = M(new Color(1f, 0.6f, 0.2f), new Color(2f, 1f, 0.3f));
        trunk = M(new Color(0.22f, 0.14f, 0.08f));
        leaves = M(new Color(0.08f, 0.2f, 0.09f));
        leavesDark = M(new Color(0.05f, 0.13f, 0.07f));
        wood = M(new Color(0.35f, 0.25f, 0.15f));
        house = M(new Color(0.3f, 0.28f, 0.27f));
        roof = M(new Color(0.18f, 0.08f, 0.07f));
        window = M(new Color(1f, 0.8f, 0.45f), new Color(1.4f, 0.9f, 0.35f));
        white = M(Color.white, new Color(3f, 2.9f, 2.6f));
        red = M(new Color(0.6f, 0.08f, 0.06f));
    }
}
