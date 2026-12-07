using UnityEngine;

[RequireComponent(typeof(CharacterController))]
public class PlayerMotor : MonoBehaviour
{
    [Header("Movement")]
    public float walkSpeed = 5f;
    public float sprintSpeed = 8f;
    public float crouchSpeed = 2.5f;
    public float gravity = -9.8f;
    public float jumpHeight = 1.2f; // 3m là quá cao, thường dùng khoảng 1-1.2

    [Header("Crouch")]
    public float crouchHeight = 1f;
    public float crouchDuration = 0.4f;
    public float uncrouchDuration = 0.2f;
    [Tooltip("Tuỳ chọn: object chứa camera, sẽ hạ thấp xuống khi ngồi")]
    [SerializeField] private Transform cameraHolder;

    [Header("Push Rigidbody")]
    [SerializeField] private float pushSpeed = 2f;
    [SerializeField] private float pushMassLimit = 10f; // vật nặng hơn mức này bị đẩy chậm dần

    private CharacterController controller;
    private Vector3 playerVelocity;

    private bool isSprinting;   // người chơi đang giữ phím chạy
    private bool sprintActive;  // đang chạy thật (có phím + đang di chuyển + còn stamina)
    private PlayerStamina stamina;
    private bool wantsCrouch;   // người chơi đang giữ nút ngồi
    private bool crouching;     // trạng thái ngồi thực tế (có thể vẫn ngồi nếu trần thấp)
    private bool lerping;

    private float crouchTimer;
    private float heightFrom;
    private float standingHeight;
    private float feetOffset;   // cao độ chân so với pivot (giữ cố định khi đổi height)
    private float standingCamY;

    private readonly Collider[] ceilingBuffer = new Collider[16];

    // Tốc độ được TÍNH từ trạng thái, không còn bị nhiều hàm ghi đè lẫn nhau
    /// <summary>Hệ số tốc độ (vd. đang choáng = 0.45). 1 = bình thường.</summary>
    public float SpeedMultiplier { get; set; } = 1f;

    private Vector3 separation;

    /// <summary>
    /// Đẩy nhẹ ra khỏi người chơi khác (NetPlayerAvatar gọi). Đi qua CharacterController.Move cùng bước đi bình thường
    /// -> luôn bị tường chặn, không bao giờ bị ép xuyên tường ra ngoài bản đồ (thân người khác không đẩy vật lý vào mình nữa).
    /// </summary>
    public void AddSeparation(Vector3 velocity)
    {
        velocity.y = 0f;
        separation += velocity;
    }

    private float CurrentSpeed =>
        (crouching ? crouchSpeed : (sprintActive ? sprintSpeed : walkSpeed)) * SpeedMultiplier;

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        TryGetComponent(out stamina); // tuỳ chọn: không có thì chạy/nhảy không tốn stamina
        standingHeight = controller.height;
        feetOffset = controller.center.y - controller.height * 0.5f;

        // Không kéo cameraHolder thì tự lấy camera của PlayerLook -> ngồi là camera hạ thấp
        if (cameraHolder == null && TryGetComponent(out PlayerLook look) && look.cam != null)
            cameraHolder = look.cam.transform;

        if (cameraHolder != null)
            standingCamY = cameraHolder.localPosition.y;
    }

    private Vector2 moveInput;

    // Motor tự di chuyển + áp trọng lực mỗi frame, kể cả khi InputManager bị tắt
    // (vd: chết giữa không trung) -> không bị lơ lửng.
    private void Update()
    {
        UpdateCrouch();
        Move(moveInput);
    }

    // ---------------- Input entry points ----------------

    /// <summary>Hướng di chuyển từ input (x = ngang, y = tới/lùi).</summary>
    public void SetMoveInput(Vector2 input) => moveInput = input;
    public void SetCrouch(bool crouchPressed) => wantsCrouch = crouchPressed;
    public bool IsCrouching => wantsCrouch;
    public void SetSprint(bool sprintPressed) => isSprinting = sprintPressed;

    public void Jump()
    {
        if (!controller.isGrounded) return;

        // Đang ngồi thì chỉ nhảy được khi phía trên đầu đủ chỗ
        if (crouching && !CanStandUp()) return;

        // Hết stamina thì không nhảy được
        if (stamina != null && !stamina.TryJump()) return;

        playerVelocity.y = Mathf.Sqrt(jumpHeight * -2f * gravity);
        PlayerSfx.Play(PlayerSfx.Jump, transform.position, 0.5f, 10f);
    }

    public bool IsSprinting => sprintActive;

    private void UpdateSprint(Vector2 input)
    {
        bool moving = input.sqrMagnitude > 0.01f;

        sprintActive = isSprinting && moving && !crouching
                       && (stamina == null || stamina.CanSprint);

        if (sprintActive && stamina != null)
            stamina.DrainSprint(Time.deltaTime);
    }

    private void Move(Vector2 input)
    {
        UpdateSprint(input);

        Vector3 move = transform.right * input.x + transform.forward * input.y;
        move = Vector3.ClampMagnitude(move, 1f) * CurrentSpeed; // đi chéo không nhanh hơn

        if (controller.isGrounded && playerVelocity.y < 0f)
            playerVelocity.y = -2f;

        playerVelocity.y += gravity * Time.deltaTime;

        move += Vector3.ClampMagnitude(separation, 6f); // tách khỏi người chơi khác (tường vẫn chặn)
        separation = Vector3.zero;
        move.y = playerVelocity.y;
        controller.Move(move * Time.deltaTime); // gộp thành 1 lần Move
    }

    // ---------------- Crouch ----------------

    private void UpdateCrouch()
    {
        // Thả nút ngồi nhưng trần thấp -> vẫn ngồi cho tới khi đủ chỗ đứng
        bool target = wantsCrouch || (crouching && !CanStandUp());

        if (target != crouching)
        {
            crouching = target;
            heightFrom = controller.height; // lerp từ chiều cao hiện tại, không bị giật
            crouchTimer = 0f;
            lerping = true;
        }

        if (!lerping) return;

        float duration = Mathf.Max(0.01f, crouching ? crouchDuration : uncrouchDuration);
        crouchTimer += Time.deltaTime;

        float p = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(crouchTimer / duration));
        float targetHeight = crouching ? crouchHeight : standingHeight;
        SetHeight(Mathf.Lerp(heightFrom, targetHeight, p));

        if (crouchTimer >= duration) lerping = false;
    }

    private void SetHeight(float h)
    {
        controller.height = h;

        // Giữ chân cố định, chỉ thu phần đầu
        Vector3 c = controller.center;
        c.y = feetOffset + h * 0.5f;
        controller.center = c;

        if (cameraHolder != null)
        {
            Vector3 p = cameraHolder.localPosition;
            p.y = standingCamY - (standingHeight - h);
            cameraHolder.localPosition = p;
        }
    }

    private bool CanStandUp()
    {
        float r = controller.radius * 0.95f;
        Vector3 feet = transform.TransformPoint(
            new Vector3(controller.center.x, feetOffset, controller.center.z));

        Vector3 p1 = feet + Vector3.up * r;
        Vector3 p2 = feet + Vector3.up * (standingHeight - r);

        int n = Physics.OverlapCapsuleNonAlloc(
            p1, p2, r, ceilingBuffer, ~0, QueryTriggerInteraction.Ignore);

        for (int i = 0; i < n; i++)
        {
            Collider c = ceilingBuffer[i];
            // Bỏ qua chính mình và mọi vật có Rigidbody (đồ đang cầm, đồ vật, mảnh vỡ)
            if (c == controller || c.attachedRigidbody != null) continue;
            if (c.transform.IsChildOf(transform)) continue; // collider con của chính Player
            return false;
        }
        return true;
    }

    // ---------------- Push ----------------

    private void OnControllerColliderHit(ControllerColliderHit hit)
    {
        Rigidbody rb = hit.collider.attachedRigidbody;
        if (rb == null || rb.isKinematic) return;

        // Đang đứng/rơi lên trên vật thì không đẩy
        if (hit.moveDirection.y < -0.3f) return;

        Vector3 dir = new Vector3(hit.moveDirection.x, 0f, hit.moveDirection.z);
        if (dir.sqrMagnitude < 0.0001f) return;

        float massFactor = Mathf.Clamp01(pushMassLimit / rb.mass);
        Vector3 target = dir.normalized * (pushSpeed * massFactor);

        // Gán vận tốc ngang thay vì cộng lực mỗi frame -> không phụ thuộc FPS và không tích luỹ
        Vector3 v = rb.linearVelocity;
        rb.linearVelocity = new Vector3(target.x, v.y, target.z);
    }
}