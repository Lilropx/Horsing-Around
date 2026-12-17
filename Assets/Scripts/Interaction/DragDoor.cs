using UnityEngine;

/// <summary>
/// Cửa bản lề NẶNG, có quán tính:
///  - Giữ CHUỘT TRÁI khi nhìn vào cánh cửa (DoorDragger) = NẮM vào chỗ đang nhìn. Trong lúc giữ, bạn vẫn xoay người /
///    đi lại bình thường: cánh cửa bị kéo theo "tay" (điểm trước mặt) như kéo cửa thật. Cửa nặng nên đi theo chậm, có trễ.
///    Thả chuột thì cửa còn trôi tiếp theo quán tính rồi chậm dần; đóng nhanh vào khung thì sập lại (tiếng đóng sầm).
///  - Nhấn E: đẩy cửa mở / đóng (một cú đẩy, cửa tự quay theo quán tính).
///  - Quái đi tới cửa đang đóng: cửa bật tung ra (tiếng đập), quái đi qua được.
/// Object này là BẢN LỀ (xoay quanh trục Y), cánh cửa là con có BoxCollider (layer Interactable).
/// Góc 0 = đóng; mở được cả hai chiều trong [-maxAngle, maxAngle].
/// SFX: Resources/Audio/Doors/Creak (kẽo kẹt, lặp), Doors/Slam (đóng sầm / bị phá mở).
/// </summary>
public class DragDoor : Interactable
{
    [SerializeField] private Transform leaf;
    [SerializeField] private float maxAngle = 100f;

    [Header("Sức nặng")]
    [Tooltip("Độ cứng lò xo kéo cửa về phía tay (càng nhỏ càng nặng)")]
    [SerializeField] private float pullStrength = 9f;
    [Tooltip("Cản khi đang nắm")]
    [SerializeField] private float grabDamping = 4f;
    [Tooltip("Ma sát bản lề khi thả tay (càng lớn dừng càng nhanh)")]
    [SerializeField] private float hingeFriction = 1.8f;
    [SerializeField] private float maxSpeed = 110f;
    [Tooltip("Cú đẩy khi nhấn E (độ/giây)")]
    [SerializeField] private float pushImpulse = 150f;
    [Tooltip("Thả tay xa quá cánh cửa (m) thì tuột tay")]
    [SerializeField] private float releaseDistance = 1.3f;
    [SerializeField] private float monsterBangDistance = 1.7f;

    public float Angle => angle;
    public bool IsClosed => Mathf.Abs(angle) < 3f;
    public bool IsGrabbed => grabbed;
    public float Velocity => velocity;

    // Online: máy khác đang làm cửa chuyển động -> bám theo góc nhận được, không tự mô phỏng
    private float remoteUntil;
    private float remoteSpeed;

    /// <summary>Góc cửa từ máy đang điều khiển nó (online).</summary>
    public void ApplyNetAngle(float netAngle)
    {
        if (grabbed) return; // mình đang nắm: tay mình thắng
        float dt = Mathf.Max(0.02f, Time.time - (remoteUntil - 0.35f));
        remoteSpeed = Mathf.Abs(Mathf.DeltaAngle(angle, netAngle)) / dt;
        remoteUntil = Time.time + 0.35f;
        velocity = 0f;
        angle = netAngle;
        ApplyRotation();
    }

    public bool RemoteControlled => Time.time < remoteUntil && !grabbed;

    [SerializeField, HideInInspector] private float angle;
    private float velocity; // độ / giây
    private bool grabbed;
    private Vector3 grabLocal;  // điểm nắm, trong không gian cánh cửa
    private Vector3 handPoint;
    private AudioSource creak;
    private BoxCollider leafCollider;
    private float monsterCheck;
    private static readonly Collider[] Overlap = new Collider[16];
    private int playerMask, blockMask;

    public void Setup(Transform leafTransform, float startAngle)
    {
        leaf = leafTransform;
        angle = startAngle;
        ApplyRotation();
    }

    private void Awake()
    {
        if (leaf == null && transform.childCount > 0) leaf = transform.GetChild(0);
        if (leaf != null) leafCollider = leaf.GetComponent<BoxCollider>();
        playerMask = LayerMask.GetMask("Player");
        blockMask = LayerMask.GetMask("Player", "Interactable"); // người chơi (cả capsule đồng đội) + cánh cửa khác
        if (string.IsNullOrEmpty(promptMessage)) promptMessage = "Hold LMB - grab the door\n[E] Push open / closed";
    }

    private void Start()
    {
        creak = gameObject.AddComponent<AudioSource>();
        creak.loop = true;
        creak.spatialBlend = 1f;
        creak.rolloffMode = AudioRolloffMode.Linear;
        creak.maxDistance = 14f;
        creak.volume = 0f;
        creak.clip = AudioLibrary.Pick("Doors/Creak", ProceduralAudio.Creak);
        creak.Play();
        // Vòng lặp kẽo kẹt (đã nối liền bởi SfxProcessor) - mỗi cửa bắt đầu ở 1 chỗ khác nhau
        if (creak.clip != null && creak.clip.length > 0.3f) creak.time = Random.Range(0f, creak.clip.length * 0.9f);
    }

    // ================================================================ Điều khiển

    /// <summary>Nắm cánh cửa tại điểm (thế giới).</summary>
    public void BeginGrab(Vector3 worldPoint)
    {
        grabbed = true;
        grabLocal = transform.InverseTransformPoint(worldPoint);
        handPoint = worldPoint;
    }

    /// <summary>Vị trí "tay" mỗi frame. Trả về false nếu tuột tay (tay ở quá xa cánh cửa).</summary>
    public bool SetHand(Vector3 worldPoint)
    {
        handPoint = worldPoint;
        Vector3 grip = transform.TransformPoint(grabLocal);
        Vector3 d = handPoint - grip;
        d.y = 0f;
        if (d.magnitude > releaseDistance) { grabbed = false; return false; }
        return true;
    }

    public void EndGrab() => grabbed = false;

    protected override void Interact()
    {
        Vector3 p = Camera.main != null ? Camera.main.transform.position : transform.position;
        float dir = IsClosed ? AwaySign(p) : -Mathf.Sign(angle);
        velocity = dir * pushImpulse;
    }

    /// <summary>Quái / vụ nổ phá cửa: bật mạnh ra xa 'from'.</summary>
    public void Bang(Vector3 from, bool openFurther = false, GameObject by = null)
    {
        float dir = AwaySign(from);
        if (openFurther && Mathf.Abs(angle) > 10f)
        {
            // Cửa mở dở: chỉ hất MỞ THÊM (sát tường), không bao giờ đóng sập lại -> hết cảnh đóng mở liên tục
            dir = Mathf.Sign(angle);
            if (!CanOpenFurther(dir)) return;
        }
        grabbed = false;
        velocity = dir * 420f;
        if (by != null) lastMonsterBang = Time.time;
        AudioLibrary.PlayAt("Doors/Slam", leaf != null ? leaf.position : transform.position, 1f, 25f, ProceduralAudio.Slam);
        // Tiếng động tính là của con quái gây ra (nó không tự đi điều tra tiếng của chính mình)
        NoiseSystem.Emit(transform.position, 10f, NoiseType.Impact, by != null ? by : gameObject);
    }

    private float lastMonsterBang = -99f;

    /// <summary>Xoay thêm 6 độ theo hướng dir có làm cánh cửa quét vào con quái không.</summary>
    private bool CanOpenFurther(float dir)
    {
        if (Mathf.Abs(angle) >= maxAngle - 1f) return false;
        float old = angle;
        Physics.SyncTransforms();
        float before = MonsterClearance();
        angle = Mathf.Clamp(old + dir * 6f, -maxAngle, maxAngle);
        ApplyRotation();
        Physics.SyncTransforms();
        float after = MonsterClearance();
        angle = old;
        ApplyRotation();
        Physics.SyncTransforms();
        return after >= before - 0.001f || after > 0.05f;
    }

    // ================================================================ Mô phỏng

    /// <summary>Dấu của góc làm cánh cửa đi RA XA vị trí p.</summary>
    private float AwaySign(Vector3 p)
    {
        // Góc tăng -> cánh cửa đi về phía -forward của khung (xoay +Y đưa +X về -Z)
        Vector3 toP = p - transform.position;
        return Vector3.Dot(toP, Frame.forward) >= 0f ? 1f : -1f;
    }

    private Transform Frame => transform.parent != null ? transform.parent : transform;

    private void ApplyRotation() => transform.localRotation = Quaternion.Euler(0f, angle, 0f);

    private void Update()
    {
        float dt = Mathf.Min(Time.deltaTime, 0.05f);
        bool remote = RemoteControlled;
        if (remote) velocity = 0f;
        else remoteSpeed = 0f;

        if (grabbed)
        {
            // Góc mà điểm nắm sẽ trùng hướng với tay (nhìn từ trên xuống quanh bản lề)
            Vector3 toHand = handPoint - transform.position;
            toHand.y = 0f;
            Vector3 closedDir = Frame.right;
            float sideSign = Mathf.Sign(grabLocal.x == 0f ? 1f : grabLocal.x);
            float want = Vector3.SignedAngle(closedDir * sideSign, toHand, Vector3.up);
            want = Mathf.Clamp(want, -maxAngle, maxAngle);
            float accel = Mathf.DeltaAngle(angle, want) * pullStrength - velocity * grabDamping;
            velocity += accel * dt;
        }
        else
        {
            velocity *= Mathf.Exp(-hingeFriction * dt);
            if (Mathf.Abs(velocity) < 2f) velocity = 0f;
        }
        velocity = Mathf.Clamp(velocity, -maxSpeed * (grabbed ? 1f : 3f), maxSpeed * (grabbed ? 1f : 3f));

        if (velocity != 0f) Step(dt);

        // Quái tới gần cửa đóng -> phá mở
        monsterCheck -= dt;
        if (monsterCheck <= 0f)
        {
            monsterCheck = 0.25f;
            Vector3 c = leaf != null ? leaf.position : transform.position;
            bool cooling = Time.time - lastMonsterBang < 2.5f || Mathf.Abs(velocity) > 30f; // vừa bị phá / đang đung đưa: để yên
            foreach (MonsterBase m in cooling ? new MonsterBase[0] : MonsterBase.All.ToArray())
            {
                if (m == null || !m.isActiveAndEnabled) continue;
                if (m is FloorShark shark && !shark.Surfaced) continue; // bơi dưới sàn: chui qua dưới cửa
                if (!BlocksDoors(m)) continue; // Shade đang vô hình, gián đang bám tường / trần
                Vector3 d = m.transform.position - c;
                d.y = 0f;
                // Cửa đóng / hé: quái tới gần là phá mở
                if (Mathf.Abs(angle) < 60f && d.sqrMagnitude < monsterBangDistance * monsterBangDistance) { Bang(m.transform.position, openFurther: Mathf.Abs(angle) > 10f, by: m.gameObject); break; }
                // Cửa mở dở chắn ngang đường: quái đi sát cánh cửa thì hất cánh cửa sát vào tường (không đi xuyên qua)
                if (Mathf.Abs(angle) < maxAngle - 4f && MonsterTouchesLeaf(m, 0.3f)) { Bang(m.transform.position, openFurther: true, by: m.gameObject); break; }
            }
        }

        if (!remote) NetWorld.DoorTick(this);

        if (creak != null)
        {
            float speed = remote ? remoteSpeed : Mathf.Abs(velocity);
            creak.volume = Mathf.MoveTowards(creak.volume, Mathf.Clamp01(speed / 90f) * 0.8f, dt * 4f);
            creak.pitch = 0.8f + Mathf.Clamp01(speed / 150f) * 0.35f;
        }
    }

    private void Step(float dt)
    {
        float old = angle;
        float next = angle + velocity * dt;

        // Chốt cửa: đi qua 0 mà không nắm -> sập vào khung
        if (!grabbed && Mathf.Sign(old) != Mathf.Sign(next) && old != 0f)
        {
            if (Mathf.Abs(velocity) > 50f)
                AudioLibrary.PlayAt("Doors/Slam", transform.position, Mathf.Clamp01(Mathf.Abs(velocity) / 250f), 18f, ProceduralAudio.Slam);
            next = 0f;
            velocity = 0f;
        }

        // Chạm giới hạn bản lề: dội nhẹ
        if (Mathf.Abs(next) > maxAngle)
        {
            next = Mathf.Sign(next) * maxAngle;
            velocity = -velocity * 0.15f;
        }

        Physics.SyncTransforms();
        float clearBefore = MonsterClearance();
        angle = next;
        ApplyRotation();
        Physics.SyncTransforms();
        float clearAfter = MonsterClearance();
        bool intoMonster = clearAfter < 0f && clearAfter < clearBefore - 0.001f; // chỉ chặn khi cánh cửa quét VÀO con quái

        // Không quét xuyên người chơi (cả đồng đội), cánh cửa khác, hay con quái đang đứng chắn
        if (intoMonster || LeafBlocked())
        {
            angle = old;
            velocity = 0f;
            ApplyRotation();
        }
    }

    /// <summary>Cánh cửa (ở góc hiện tại) đang chồng lên người chơi, cánh cửa khác hoặc con quái.</summary>
    private bool LeafBlocked()
    {
        if (leafCollider == null) return false;
        Physics.SyncTransforms();
        Vector3 c = leafCollider.transform.TransformPoint(leafCollider.center);
        Vector3 half = Vector3.Scale(leafCollider.size, leafCollider.transform.lossyScale) * 0.5f;
        int n = Physics.OverlapBoxNonAlloc(c, half, Overlap, leafCollider.transform.rotation, blockMask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < n; i++)
        {
            Collider o = Overlap[i];
            if (o == null || o == leafCollider) continue;
            if (((1 << o.gameObject.layer) & playerMask) != 0) return true;
            DragDoor other = o.GetComponentInParent<DragDoor>();
            if (other != null && other != this) return true; // 2 cửa sát nhau: không kéo xuyên qua nhau
        }
        return false;
    }

    /// <summary>Khoảng hở nhỏ nhất giữa cánh cửa và thân các con quái (âm = đang chồng lên).</summary>
    private float MonsterClearance()
    {
        float best = float.MaxValue;
        if (leafCollider == null) return best;
        foreach (MonsterBase m in MonsterBase.All)
        {
            if (m == null || !m.isActiveAndEnabled) continue;
            if (m is FloorShark shark && !shark.Surfaced) continue;
            if (!BlocksDoors(m)) continue;
            float r = m.TryGetComponent(out UnityEngine.AI.NavMeshAgent ag) ? ag.radius : 0.35f;
            Vector3 p = m.transform.position + Vector3.up * 0.5f;
            Vector3 d = p - leafCollider.ClosestPoint(p);
            d.y = 0f;
            best = Mathf.Min(best, d.magnitude - r);
        }
        return best;
    }

    /// <summary>Quái có thân đứng trên sàn: Shade lúc chưa hiện hình và gián đang bám tường / trần / bay không đụng cửa.</summary>
    private static bool BlocksDoors(MonsterBase m) =>
        !(m is ShadeMonster shade && !shade.IsManifested) && !(m is GiantRoach roach && !roach.OnFloor);

    /// <summary>Thân con quái (bán kính NavMeshAgent) chạm cánh cửa (cộng thêm margin).</summary>
    private bool MonsterTouchesLeaf(MonsterBase m, float margin)
    {
        if (leafCollider == null) return false;
        float r = m.TryGetComponent(out UnityEngine.AI.NavMeshAgent ag) ? ag.radius : 0.35f;
        Vector3 p = m.transform.position + Vector3.up * 0.5f;
        Vector3 q = leafCollider.ClosestPoint(p);
        Vector3 d = p - q;
        d.y = 0f;
        return d.sqrMagnitude < (r + margin) * (r + margin);
    }
}
