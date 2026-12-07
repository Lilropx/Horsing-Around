using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Camera lắc theo bước chân (lên xuống + sang hai bên), nghiêng nhẹ khi đi ngang,
/// thở nhẹ khi đứng yên, giật xuống khi tiếp đất và FOV nới ra khi chạy.
/// Gắn lên Player (cùng object với PlayerMotor / PlayerLook / CharacterController).
/// Script tự tạo object "CameraBob" nằm giữa Player và Camera nên KHÔNG đụng vào
/// độ cao camera mà PlayerMotor đang điều khiển khi ngồi.
/// </summary>
[DefaultExecutionOrder(-50)] // chạy LateUpdate trước PlayerInteract để vật đang cầm không bị trễ 1 frame
[RequireComponent(typeof(CharacterController))]
public class HeadBob : MonoBehaviour
{
    [Header("References (tự tìm nếu để trống)")]
    [SerializeField] private PlayerLook look;
    [SerializeField] private PlayerMotor motor;
    [Tooltip("Để trống = tự tạo object CameraBob giữa Player và Camera")]
    [SerializeField] private Transform bobPivot;

    [Header("Bob khi di chuyển")]
    [Tooltip("Số mét đi được cho 1 chu kỳ (2 bước). Nhỏ = bước nhanh hơn")]
    [SerializeField] private float strideLength = 4f;
    [SerializeField] private float bobHeight = 0.06f;  // mét, ở tốc độ chạy tối đa
    [SerializeField] private float bobSide = 0.03f;    // mét
    [SerializeField] private float bobPitch = 0.4f;    // độ gật đầu mỗi bước
    [SerializeField] private float blendTime = 0.12f;  // thời gian mượt khi bắt đầu/dừng

    [Header("Thở khi đứng yên")]
    [SerializeField] private float idleHeight = 0.004f;
    [SerializeField] private float idleSpeed = 1.2f;

    [Header("Nghiêng khi đi ngang")]
    [SerializeField] private float tiltAngle = 1.5f;
    [SerializeField] private float tiltSmooth = 8f;

    [Header("Tiếp đất")]
    [SerializeField] private float minLandSpeed = 3f;      // rơi chậm hơn mức này thì không giật
    [SerializeField] private float landDipPerSpeed = 0.012f;
    [SerializeField] private float maxLandDip = 0.12f;
    [SerializeField] private float landRecoverTime = 0.15f;

    [Header("FOV khi chạy (0 = tắt)")]
    [SerializeField] private float fovKick = 4f;
    [SerializeField] private float fovSmooth = 8f;

    [Header("Events")]
    public UnityEvent onFootstep; // nối với âm thanh bước chân
    /// <summary>Vừa chạm đất (tham số: tốc độ rơi m/s).</summary>
    public event System.Action<float> Landed;

    /// <summary>Độ nghiêng / gật thêm (độ) do hiệu ứng khác (choáng).</summary>
    public float ExtraRoll { get; set; }
    public float ExtraPitch { get; set; }

    private CharacterController controller;
    private Camera cam;
    private Transform pivot;

    private float phase;
    private float blend, blendVel;
    private float roll;
    private float landOffset, landVel;
    private float prevVerticalVelocity;
    private bool wasGrounded = true;
    private int lastStep;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        if (look == null) look = GetComponent<PlayerLook>();
        if (motor == null) motor = GetComponent<PlayerMotor>();

        cam = look != null ? look.cam : null;
        if (cam == null)
        {
            Debug.LogWarning("HeadBob: không tìm thấy camera (PlayerLook.cam).", this);
            enabled = false;
            return;
        }

        pivot = bobPivot != null ? bobPivot : CreatePivot();
    }

    // Player > [CameraBob] > Camera. Local transform của camera được giữ nguyên.
    private Transform CreatePivot()
    {
        Transform camT = cam.transform;
        Transform parent = camT.parent != null ? camT.parent : transform;

        Transform p = new GameObject("CameraBob").transform;
        p.SetParent(parent, false);
        camT.SetParent(p, false);
        return p;
    }

    private void OnDisable()
    {
        if (pivot != null)
        {
            pivot.localPosition = Vector3.zero;
            pivot.localRotation = Quaternion.identity;
        }
    }

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        Vector3 vel = controller.velocity;
        Vector3 flat = new Vector3(vel.x, 0f, vel.z);
        float speed = flat.magnitude;
        bool grounded = controller.isGrounded;

        float maxSpeed = Mathf.Max(0.01f, motor != null ? motor.sprintSpeed : 8f);
        float intensity = GameSettings.HeadBob ? 1f : 0f; // tắt trong Settings > Gameplay

        // --- Mức độ lắc theo tốc độ (đi chậm / ngồi lắc nhẹ, chạy lắc mạnh) ---
        float targetBlend = grounded ? Mathf.Clamp01(speed / maxSpeed) : 0f;
        blend = Mathf.SmoothDamp(blend, targetBlend, ref blendVel, blendTime);

        // --- Pha theo quãng đường đi được: đi nhanh bước nhanh, dừng thì đứng im ---
        if (grounded)
            phase += speed / Mathf.Max(0.1f, strideLength) * Mathf.PI * 2f * dt;

        float bounce = Mathf.Cos(phase * 2f);              // 2 nhịp mỗi chu kỳ = 1 nhịp mỗi bước
        float bobY = bounce * bobHeight * blend;
        float bobX = Mathf.Sin(phase) * bobSide * blend;   // lắc trái phải
        float nod = -bounce * bobPitch * blend;            // chạm đất thì đầu gật xuống

        float idleY = Mathf.Sin(Time.time * idleSpeed) * idleHeight * (1f - blend);

        // --- Tiếp đất ---
        if (grounded && !wasGrounded)
        {
            float fall = -prevVerticalVelocity;
            Landed?.Invoke(fall); // âm thanh tiếp đất (PlayerAudio)
            if (fall > minLandSpeed)
                landOffset = Mathf.Min(landOffset, -Mathf.Min(maxLandDip, fall * landDipPerSpeed));
            prevVerticalVelocity = 0f;
        }
        else if (!grounded)
        {
            prevVerticalVelocity = vel.y;
        }
        wasGrounded = grounded;
        landOffset = Mathf.SmoothDamp(landOffset, 0f, ref landVel, landRecoverTime);

        // --- Nghiêng khi đi ngang (nghiêng về hướng đang đi) ---
        float side = Vector3.Dot(flat, transform.right) / maxSpeed;
        float targetRoll = -side * tiltAngle; // đổi dấu nếu thấy nghiêng ngược chiều mong muốn
        roll = Mathf.Lerp(roll, targetRoll, 1f - Mathf.Exp(-tiltSmooth * dt));

        // --- Áp dụng ---
        pivot.localPosition = new Vector3(bobX, bobY + idleY + landOffset, 0f) * intensity;
        // ExtraRoll / ExtraPitch: lắc kiểu con lắc khi bị choáng (PlayerStun) - không phụ thuộc cài đặt HeadBob
        pivot.localRotation = Quaternion.Euler(nod * intensity + ExtraPitch, 0f, roll * intensity + ExtraRoll);

        // --- Bước chân: phát sự kiện ở điểm thấp nhất của mỗi nhịp ---
        int step = Mathf.FloorToInt((phase + Mathf.PI * 0.5f) / Mathf.PI);
        if (step != lastStep)
        {
            lastStep = step;
            if (grounded && blend > 0.25f) onFootstep.Invoke();
        }

        // --- FOV: lấy từ Settings, nới ra khi chạy ---
        float targetFov = GameSettings.FieldOfView;
        if (fovKick > 0f && motor != null)
        {
            float sprintT = Mathf.InverseLerp(motor.walkSpeed * 1.05f, motor.sprintSpeed, speed);
            targetFov += fovKick * sprintT;
        }
        cam.fieldOfView = Mathf.Lerp(cam.fieldOfView, targetFov, 1f - Mathf.Exp(-fovSmooth * dt));
    }
}