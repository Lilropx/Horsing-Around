using UnityEngine;

/// <summary>
/// Gắn lên Player. Bước chân gây ồn theo tốc độ: chạy rất ồn, đi vừa, ngồi xổm gần như im.
/// Tiếp đất sau khi nhảy/rơi cũng gây ồn.
/// </summary>
[RequireComponent(typeof(CharacterController))]
public class PlayerNoise : MonoBehaviour
{
    [Header("Bán kính nghe được (m)")]
    [SerializeField] private float sprintRadius = 12f;
    [SerializeField] private float walkRadius = 5f;
    [SerializeField] private float crouchRadius = 1.2f;
    [SerializeField] private float landingRadius = 8f;

    [Header("Nhịp bước (giây)")]
    [SerializeField] private float sprintInterval = 0.32f;
    [SerializeField] private float walkInterval = 0.5f;
    [SerializeField] private float crouchInterval = 0.75f;

    [SerializeField] private float minLandingSpeed = 4f;

    private CharacterController controller;
    private PlayerMotor motor;
    private float stepTimer;
    private bool wasGrounded = true;
    private float fallSpeed;

    /// <summary>Bán kính tiếng ồn bước chân gần nhất (để UI hiện "độ ồn" nếu muốn).</summary>
    public float CurrentLoudness { get; private set; }

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        motor = GetComponent<PlayerMotor>();
    }

    private void Update()
    {
        Vector3 v = controller.velocity;
        float horizontal = new Vector2(v.x, v.z).magnitude;
        bool grounded = controller.isGrounded;

        // Tiếp đất
        if (!grounded) fallSpeed = Mathf.Max(fallSpeed, -v.y);
        if (grounded && !wasGrounded && fallSpeed >= minLandingSpeed)
            NoiseSystem.Emit(transform.position, landingRadius * Mathf.Clamp(fallSpeed / 8f, 0.6f, 1.5f), NoiseType.Landing, gameObject);
        if (grounded) fallSpeed = 0f;
        wasGrounded = grounded;

        // Bước chân
        if (!grounded || horizontal < 0.5f)
        {
            CurrentLoudness = 0f;
            stepTimer = 0f;
            return;
        }

        float radius, interval;
        bool sprinting = motor != null && motor.IsSprinting;
        float crouchSpeed = motor != null ? motor.crouchSpeed : 2.5f;

        if (sprinting) { radius = sprintRadius; interval = sprintInterval; }
        else if (horizontal <= crouchSpeed + 0.2f) { radius = crouchRadius; interval = crouchInterval; }
        else { radius = walkRadius; interval = walkInterval; }

        CurrentLoudness = radius;

        stepTimer -= Time.deltaTime;
        if (stepTimer <= 0f)
        {
            stepTimer = interval;
            NoiseSystem.Emit(transform.position, radius, NoiseType.Footstep, gameObject);
        }
    }
}
