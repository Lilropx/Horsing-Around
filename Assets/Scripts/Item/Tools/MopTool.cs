using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Cây lau nhà. Khi cầm trên tay:
///  - Cán dài nối từ tay tới ĐẦU LAU nằm trên sàn ở chỗ người chơi nhìn (trong tầm với).
///  - Đầu lau đi theo điểm nhìn bằng lò xo (có trễ / quán tính, kéo lê trên sàn).
///  - Các sợi tua mô phỏng dây (verlet): rũ xuống, lắc theo chuyển động, nằm bẹp trên sàn.
///  - GIỮ chuột trái: lau mọi vết bẩn (Dirt) dưới đầu lau. Đưa qua đưa lại (lau mạnh tay) thì sạch nhanh hơn.
///    Lau thì bắn giọt nước bẩn cùng màu vết bẩn.
///  - Cầm lau thì mọi vết bẩn LAU ĐƯỢC hiện viền sáng (Dirt.SetMopHighlight).
/// Phần hình khi cầm (MopRig) là object riêng ở layer Debris (camera chính vẽ, bị tường che bình thường);
/// model gốc (lúc nằm dưới đất) bị ẩn khi đang cầm.
/// </summary>
[DefaultExecutionOrder(100)] // sau PlayerInteract.LateUpdate (đặt đồ vào tay)
public class MopTool : UsableItem
{
    [Header("Lau")]
    [SerializeField] private float cleanPower = 1f;
    [SerializeField] private float cleanRadius = 0.45f;
    [Tooltip("Tốc độ đầu lau (m/s) cộng thêm hiệu quả lau")]
    [SerializeField] private float wipeBonus = 0.7f;

    [Header("Cán + đầu lau")]
    [SerializeField] private float stickLength = 1.75f;
    [SerializeField] private float reach = 2.6f;
    [Tooltip("Nhìn lên / ngang: đầu lau lơ lửng cách mắt bấy nhiêu mét")]
    [SerializeField] private float holdDistance = 1.5f;
    [SerializeField] private float headSpring = 90f;
    [SerializeField] private float headDamping = 12f;
    [Tooltip("Vị trí tay so với camera (phải, lên, trước)")]
    [SerializeField] private Vector3 handOffset = new Vector3(0.28f, -0.32f, 0.3f);

    [Header("Sợi tua")]
    [SerializeField] private int strandCount = 14;
    [SerializeField] private int strandSegments = 3;
    [SerializeField] private float strandLength = 0.34f;
    [SerializeField] private float strandWidth = 0.035f;

    [Header("Hình")]
    [SerializeField] private Mesh boxMesh;
    [SerializeField] private Mesh cylinderMesh;
    [SerializeField] private Material stickMaterial;
    [SerializeField] private Material headMaterial;
    [SerializeField] private Material strandMaterial;
    [Tooltip("Model khi nằm dưới đất (ẩn khi đang cầm)")]
    [SerializeField] private Transform staticModel;

    public override string UseHint => "G - Drop\nHold LMB - Mop the floor";

    private Transform rig, stick, head;
    private readonly List<Transform> strandParts = new List<Transform>();
    private Vector3[] pts, prev;
    private Vector3 headPos, headVel;
    private float floorY;
    private bool cleaningThisFrame;
    private bool initialized;
    private ParticleSystem drops;
    private float scrubPhase;
    private int aimMask;

    protected override void Awake()
    {
        base.Awake();
        aimMask = LayerMask.GetMask("Default", "Hitable");
    }

    public override void Use() { } // chỉ giữ chuột mới lau

    public override void Equip(Transform aim)
    {
        base.Equip(aim);
        if (rig == null) BuildRig();
        rig.gameObject.SetActive(true);
        SetStaticVisible(false);
        initialized = false;
        Dirt.SetMopHighlight(true);
    }

    public override void Unequip()
    {
        base.Unequip();
        if (rig != null) rig.gameObject.SetActive(false);
        SetStaticVisible(true);
        Dirt.SetMopHighlight(false);
    }

    private void OnDisable()
    {
        if (rig != null) rig.gameObject.SetActive(false);
        if (IsEquipped) Dirt.SetMopHighlight(false);
    }

    private void OnEnable()
    {
        if (IsEquipped && rig != null)
        {
            rig.gameObject.SetActive(true);
            initialized = false;
            Dirt.SetMopHighlight(true);
        }
    }

    private void OnDestroy()
    {
        if (rig != null) Destroy(rig.gameObject);
        if (IsEquipped) Dirt.SetMopHighlight(false);
    }

    private void SetStaticVisible(bool on)
    {
        if (staticModel == null) return;
        foreach (Renderer r in staticModel.GetComponentsInChildren<Renderer>(true)) r.enabled = on;
    }

    // ================================================================ Lau

    public override void UseHeld()
    {
        if (!IsEquipped || rig == null || !OnFloor) return; // nhấc lên thì không lau
        PlayerAnimEvents.Scrubbing();
        cleaningThisFrame = true;

        float speed = new Vector2(headVel.x, headVel.z).magnitude;
        float amount = cleanPower * Time.deltaTime * (0.6f + Mathf.Min(speed, 2f) * wipeBonus);

        var hits = Physics.OverlapSphere(headPos, cleanRadius, hitLayer.value != 0 ? hitLayer : ~0, QueryTriggerInteraction.Collide);
        var seen = new HashSet<Dirt>();
        foreach (Collider c in hits)
        {
            Dirt d = c.GetComponentInParent<Dirt>();
            if (d == null || !seen.Add(d)) continue;
            NetWorld.Clean(d, amount);
            EmitDrops(d.TintColor, 2);
        }
    }

    private void EmitDrops(Color color, int count)
    {
        if (drops == null) return;
        var ep = new ParticleSystem.EmitParams
        {
            position = headPos + Vector3.up * 0.05f,
            startColor = color,
            applyShapeToPosition = true,
        };
        drops.Emit(ep, count);
    }

    // ================================================================ Mô phỏng

    private void LateUpdate()
    {
        if (!IsEquipped || rig == null || Aim == null) return;
        float dt = Mathf.Max(Time.deltaTime, 0.0001f);

        Vector3 hand = HandPoint();
        Vector3 target = FindTarget(hand);

        if (!initialized)
        {
            headPos = target;
            headVel = Vector3.zero;
            InitStrands();
            initialized = true;
        }

        // Chà qua lại một chút khi đang lau
        if (cleaningThisFrame)
        {
            scrubPhase += dt * 14f;
            target += (Aim.right * Mathf.Sin(scrubPhase) * 0.12f + Vector3.ProjectOnPlane(Aim.forward, Vector3.up).normalized * Mathf.Sin(scrubPhase * 0.5f) * 0.05f);
        }
        cleaningThisFrame = false;

        // Lò xo kéo đầu lau về điểm đích
        Vector3 acc = (target - headPos) * headSpring - headVel * headDamping;
        headVel += acc * dt;
        headPos += headVel * dt;
        if (headPos.y < floorY) { headPos.y = floorY; if (headVel.y < 0f) headVel.y = 0f; }

        // Cán không dài hơn stickLength
        Vector3 d = headPos - hand;
        if (d.magnitude > stickLength)
        {
            headPos = hand + d.normalized * stickLength;
            d = headPos - hand;
        }

        // Không xuyên tường: quét cầu từ tay tới đầu lau, vướng thì dừng đầu lau trước vật cản
        Vector3 toHead = headPos - hand;
        float dist = toHead.magnitude;
        if (dist > 0.01f && Physics.SphereCast(hand, HeadRadius, toHead / dist, out RaycastHit block, dist, aimMask, QueryTriggerInteraction.Ignore))
        {
            headPos = hand + toHead / dist * Mathf.Max(0.05f, block.distance);
            headVel = Vector3.ProjectOnPlane(headVel, block.normal); // trượt dọc tường, không đâm vào
            if (headPos.y < floorY) headPos.y = floorY;
        }

        // Cán: từ tay tới đỉnh đầu lau
        Vector3 headTop = headPos + Vector3.up * 0.07f;
        Vector3 sd = headTop - hand;
        stick.position = hand + sd * 0.5f;
        stick.rotation = Quaternion.LookRotation(sd.normalized, Vector3.up);
        stick.localScale = new Vector3(0.035f, 0.035f, sd.magnitude);

        // Đầu lau: nghiêng theo cán một chút
        Quaternion headRot = Quaternion.FromToRotation(Vector3.up, Vector3.Slerp(Vector3.up, -sd.normalized, 0.35f));
        head.SetPositionAndRotation(headPos + Vector3.up * 0.05f, headRot);

        SimulateStrands(dt, headRot);
    }

    /// <summary>
    /// Điểm đặt đầu lau: theo tia nhìn. Nhìn xuống sàn trong tầm với -> đầu lau nằm trên sàn (lau được);
    /// nhìn ngang / lên -> đầu lau được NHẤC lên giữa không trung trước mặt (sợi tua rũ xuống).
    /// Chỉ va chạm với sàn (không xuyên xuống dưới sàn).
    /// </summary>
    private Vector3 FindTarget(Vector3 hand)
    {
        Vector3 origin = Aim.position;
        Vector3 fwd = Aim.forward;
        Vector3 target;
        if (Physics.Raycast(origin, fwd, out RaycastHit hit, reach, aimMask, QueryTriggerInteraction.Ignore))
            target = hit.normal.y > 0.6f ? hit.point : hit.point + hit.normal * HeadRadius; // tường / đồ đạc: dừng cách mặt nó
        else
            target = origin + fwd * holdDistance;

        // Sàn ngay dưới điểm đích
        if (Physics.Raycast(target + Vector3.up * 0.4f, Vector3.down, out RaycastHit down, 6f, aimMask, QueryTriggerInteraction.Ignore))
            floorY = down.point.y;
        else floorY = hand.y - 1.6f;

        target.y = Mathf.Max(target.y, floorY);
        return target;
    }

    /// <summary>Đầu lau đang chạm sàn (mới lau được).</summary>
    private bool OnFloor => headPos.y - floorY < 0.12f;

    private const float HeadRadius = 0.12f;

    /// <summary>
    /// Điểm tay cầm cán: tính từ CAMERA (không dùng vị trí vật cầm - điểm đó nằm khá xa trước mặt,
    /// đứng sát tường sẽ lọt ra sau tường). Bị tường chắn giữa mắt và tay thì kéo tay lùi lại.
    /// </summary>
    private Vector3 HandPoint()
    {
        Vector3 eye = Aim.position;
        Vector3 hand = eye + Aim.right * handOffset.x + Aim.up * handOffset.y + Aim.forward * handOffset.z;
        Vector3 d = hand - eye;
        float len = d.magnitude;
        if (len > 0.001f && Physics.SphereCast(eye, 0.05f, d / len, out RaycastHit h, len, aimMask, QueryTriggerInteraction.Ignore))
            hand = eye + d / len * Mathf.Max(0.02f, h.distance - 0.02f);
        return hand;
    }

    private void InitStrands()
    {
        int n = strandSegments + 1;
        pts = new Vector3[strandCount * n];
        prev = new Vector3[strandCount * n];
        for (int s = 0; s < strandCount; s++)
        for (int i = 0; i < n; i++)
        {
            Vector3 p = Anchor(s, Quaternion.identity) + Vector3.down * (strandLength / strandSegments * i);
            pts[s * n + i] = prev[s * n + i] = p;
        }
    }

    private Vector3 Anchor(int s, Quaternion headRot)
    {
        float a = s / (float)strandCount * Mathf.PI * 2f;
        float r = (s % 2 == 0) ? 0.07f : 0.045f;
        return headPos + Vector3.up * 0.03f + headRot * new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
    }

    private void SimulateStrands(float dt, Quaternion headRot)
    {
        int n = strandSegments + 1;
        float seg = strandLength / strandSegments;
        Vector3 gravity = Vector3.down * 9.81f * dt * dt;
        float ground = floorY + 0.012f;

        for (int s = 0; s < strandCount; s++)
        {
            int b = s * n;
            pts[b] = prev[b] = Anchor(s, headRot);
            for (int i = 1; i < n; i++)
            {
                Vector3 p = pts[b + i];
                Vector3 v = (p - prev[b + i]) * 0.9f;
                prev[b + i] = p;
                p += v + gravity;
                pts[b + i] = p;
            }

            for (int iter = 0; iter < 3; iter++)
            {
                for (int i = 1; i < n; i++)
                {
                    Vector3 a = pts[b + i - 1], c = pts[b + i];
                    Vector3 delta = c - a;
                    float len = delta.magnitude;
                    if (len < 1e-5f) continue;
                    Vector3 fix = delta * ((len - seg) / len);
                    if (i == 1) pts[b + i] -= fix;
                    else { pts[b + i - 1] += fix * 0.5f; pts[b + i] -= fix * 0.5f; }
                }
                for (int i = 1; i < n; i++)
                {
                    if (pts[b + i].y < ground)
                    {
                        Vector3 p = pts[b + i];
                        p.y = ground;
                        pts[b + i] = p;
                        // Ma sát với sàn: kéo lê chứ không trượt
                        prev[b + i] = Vector3.Lerp(prev[b + i], p, 0.5f);
                    }
                }
            }
            // Sợi tua không xuyên tường / đồ đạc
            for (int i = 1; i < n; i++)
            {
                if (Physics.Linecast(pts[b + i - 1], pts[b + i], out RaycastHit sh, aimMask, QueryTriggerInteraction.Ignore))
                {
                    pts[b + i] = sh.point + sh.normal * 0.01f;
                    prev[b + i] = pts[b + i];
                }
            }


            for (int i = 1; i < n; i++)
            {
                Transform t = strandParts[s * strandSegments + i - 1];
                Vector3 a = pts[b + i - 1], c = pts[b + i];
                Vector3 dir = c - a;
                t.position = (a + c) * 0.5f;
                if (dir.sqrMagnitude > 1e-6f) t.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);
                t.localScale = new Vector3(strandWidth, strandWidth * 0.6f, dir.magnitude + 0.01f);
            }
        }
    }

    // ================================================================ Dựng hình

    private void BuildRig()
    {
        rig = new GameObject("MopRig").transform;
        int layer = LayerMask.NameToLayer("Debris");
        if (layer < 0) layer = 0;
        rig.gameObject.layer = layer;

        Mesh box = boxMesh != null ? boxMesh : Resources.GetBuiltinResource<Mesh>("Cube.fbx");
        Mesh cyl = cylinderMesh != null ? cylinderMesh : box;

        stick = Part("Stick", box, stickMaterial, layer);
        head = Part("Head", cyl, headMaterial, layer);
        head.localScale = new Vector3(0.16f, 0.06f, 0.16f);
        Transform cap = Part("Cap", cyl, stickMaterial, layer);
        cap.SetParent(head, false);
        cap.localPosition = new Vector3(0f, 0.6f, 0f);
        cap.localScale = new Vector3(0.45f, 0.8f, 0.45f);

        strandParts.Clear();
        for (int i = 0; i < strandCount * strandSegments; i++)
            strandParts.Add(Part("Strand", box, strandMaterial, layer));

        // Giọt nước bẩn khi lau
        var psGo = new GameObject("Drops");
        psGo.layer = layer;
        psGo.transform.SetParent(rig, false);
        drops = psGo.AddComponent<ParticleSystem>();
        var main = drops.main;
        main.playOnAwake = false;
        main.loop = false;
        main.startLifetime = 0.6f;
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.8f, 2f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.02f, 0.045f);
        main.gravityModifier = 1.2f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 200;
        var emission = drops.emission;
        emission.rateOverTime = 0f;
        var shape = drops.shape;
        shape.shapeType = ParticleSystemShapeType.Hemisphere;
        shape.radius = 0.12f;
        var col = drops.collision;
        col.enabled = true;
        col.type = ParticleSystemCollisionType.World;
        col.dampen = 0.6f;
        col.bounce = 0.1f;
        var pr = psGo.GetComponent<ParticleSystemRenderer>();
        Shader ps = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        Material m = ps != null ? new Material(ps) : strandMaterial != null ? new Material(strandMaterial) : null; // Particles/Unlit nhận màu từng hạt
        if (m != null) pr.sharedMaterial = m;
        pr.renderMode = ParticleSystemRenderMode.Mesh;
        pr.mesh = box;
        drops.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private Transform Part(string n, Mesh mesh, Material mat, int layer)
    {
        var go = new GameObject(n);
        go.layer = layer;
        go.transform.SetParent(rig, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        if (mat != null) mr.sharedMaterial = mat;
        return go.transform;
    }
}
