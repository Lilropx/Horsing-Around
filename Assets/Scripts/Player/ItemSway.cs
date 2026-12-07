using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Gắn lên HoldArea (không gắn lên chính vật đang cầm, vì PlayerInteract ghi đè rotation của vật).
/// - Xoay nhẹ theo chuột (look sway)
/// - Trượt nhẹ ngược hướng di chuyển (movement sway): đi tới thì vật lùi về sau một chút,
///   đi ngang thì vật trễ về phía ngược lại.
/// </summary>
public class ItemSway : MonoBehaviour
{
    [Header("Look Sway")]
    [SerializeField] private float smooth = 8f;
    [SerializeField] private float swayMultiplier = 0.05f;
    [SerializeField] private float maxSwayAngle = 6f;

    [Header("Movement Sway")]
    [Tooltip("Mét dịch chuyển cho mỗi 1 m/s vận tốc")]
    [SerializeField] private float moveSwayAmount = 0.012f;
    [SerializeField] private float maxMoveSway = 0.06f;
    [SerializeField] private float moveSmooth = 6f;

    [Tooltip("Để trống sẽ tự tìm ở object cha")]
    [SerializeField] private InputManager inputManager;

    private CharacterController controller;
    private Quaternion initialRotation;
    private Vector3 initialPosition;

    private void Awake()
    {
        initialRotation = transform.localRotation; // sway quanh rotation/position ban đầu
        initialPosition = transform.localPosition;

        if (inputManager == null) inputManager = GetComponentInParent<InputManager>();
        controller = GetComponentInParent<CharacterController>();
    }

    /// <summary>Lấy lại vị trí / góc gốc hiện tại làm tâm lắc.</summary>
    public void Rebase()
    {
        initialRotation = transform.localRotation;
        initialPosition = transform.localPosition;
    }

    private void Update()
    {
        float dt = Time.deltaTime;

        // ---- Xoay theo chuột ----
        Vector2 look = ReadLook();
        float x = Mathf.Clamp(look.x * swayMultiplier, -maxSwayAngle, maxSwayAngle);
        float y = Mathf.Clamp(look.y * swayMultiplier, -maxSwayAngle, maxSwayAngle);

        Quaternion targetRot = initialRotation
                             * Quaternion.AngleAxis(-y, Vector3.right)
                             * Quaternion.AngleAxis(x, Vector3.up);

        transform.localRotation = Quaternion.Slerp(
            transform.localRotation, targetRot, 1f - Mathf.Exp(-smooth * dt));

        // ---- Trượt theo di chuyển ----
        Vector3 offset = Vector3.zero;
        if (controller != null)
        {
            Vector3 localVel = controller.transform.InverseTransformDirection(controller.velocity);
            offset = new Vector3(-localVel.x, 0f, -localVel.z) * moveSwayAmount;
            offset = Vector3.ClampMagnitude(offset, maxMoveSway);
        }

        transform.localPosition = Vector3.Lerp(
            transform.localPosition, initialPosition + offset, 1f - Mathf.Exp(-moveSmooth * dt));
    }

    private Vector2 ReadLook()
    {
        if (inputManager != null && inputManager.HasInput)
            return inputManager.onFoot.Look.ReadValue<Vector2>();

        return Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero;
    }
}