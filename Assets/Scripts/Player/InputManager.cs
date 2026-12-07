using UnityEngine;
using UnityEngine.InputSystem;

[DefaultExecutionOrder(-10)] // đọc input trước khi PlayerMotor.Update di chuyển -> không trễ 1 frame
[RequireComponent(typeof(PlayerMotor), typeof(PlayerLook))]
public class InputManager : MonoBehaviour
{
    private PlayerInputs playerInput;
    public PlayerInputs.OnFootActions onFoot;

    private PlayerMotor motor;
    private PlayerLook look;

    private void Awake()
    {
        motor = GetComponent<PlayerMotor>();
        look = GetComponent<PlayerLook>();

        playerInput = new PlayerInputs();
        GameSettings.ApplyBindingOverrides(playerInput.asset); // phím đã đổi trong menu Controls
        onFoot = playerInput.OnFoot;
    }

    private void OnEnable()
    {
        // Đăng ký bằng method có tên để có thể huỷ đăng ký (lambda thì không huỷ được)
        onFoot.Jump.performed += OnJump;
        onFoot.Sprint.performed += OnSprintStart;
        onFoot.Sprint.canceled += OnSprintEnd;
        onFoot.Crouch.performed += OnCrouchStart;
        onFoot.Crouch.canceled += OnCrouchEnd;

        onFoot.Enable();
    }

    private void OnDisable()
    {
        onFoot.Disable();

        onFoot.Jump.performed -= OnJump;
        onFoot.Sprint.performed -= OnSprintStart;
        onFoot.Sprint.canceled -= OnSprintEnd;
        onFoot.Crouch.performed -= OnCrouchStart;
        onFoot.Crouch.canceled -= OnCrouchEnd;

        // Bị tắt (chết, mở menu...) thì dừng lại, không giữ input cũ
        if (motor != null)
        {
            motor.SetMoveInput(Vector2.zero);
            motor.SetSprint(false);
            motor.SetCrouch(false);
        }
    }

    private void OnDestroy()
    {
        playerInput?.Dispose();
    }

    private void Update()
    {
        motor.SetMoveInput(onFoot.Movement.ReadValue<Vector2>());

        // Chuột đang mở (menu, keypad...) thì không xoay camera
        if (CursorInputActive)
            look.ProcessLook(onFoot.Look.ReadValue<Vector2>());
    }

    private void OnJump(InputAction.CallbackContext ctx) => motor.Jump();
    private void OnSprintStart(InputAction.CallbackContext ctx) => motor.SetSprint(true);
    private void OnSprintEnd(InputAction.CallbackContext ctx) => motor.SetSprint(false);
    private void OnCrouchStart(InputAction.CallbackContext ctx) => motor.SetCrouch(true);
    private void OnCrouchEnd(InputAction.CallbackContext ctx) => motor.SetCrouch(false);

    // ---------------- Query API cho các script khác ----------------

    /// <summary>Input đã khởi tạo (mất khi script được biên dịch lại lúc đang Play).</summary>
    public bool HasInput => playerInput != null;

    /// <summary>Áp lại phím đã đổi trong menu (đang chơi).</summary>
    public void ReloadBindings()
    {
        if (playerInput == null) return;
        playerInput.asset.RemoveAllBindingOverrides();
        GameSettings.ApplyBindingOverrides(playerInput.asset);
    }

    public bool InteractPressed() => onFoot.Interact.triggered;
    public bool DropPressed() => onFoot.Drop.triggered;

    // Chuột trái: tập trung ở đây để các script khác không đọc Mouse.current trực tiếp.
    // Khi muốn hỗ trợ tay cầm, thêm action "Use" vào PlayerInputs rồi đổi 2 hàm này.
    public bool UsePressed() =>
        CursorInputActive && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;

    public bool UseHeld() =>
        CursorInputActive && Mouse.current != null && Mouse.current.leftButton.isPressed;

    /// <summary>Phím số 1..9 vừa bấm -> index 0..8. -1 nếu không bấm.</summary>
    public int SlotKeyPressed()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null || !CursorInputActive) return -1;

        if (kb.digit1Key.wasPressedThisFrame) return 0;
        if (kb.digit2Key.wasPressedThisFrame) return 1;
        if (kb.digit3Key.wasPressedThisFrame) return 2;
        if (kb.digit4Key.wasPressedThisFrame) return 3;
        if (kb.digit5Key.wasPressedThisFrame) return 4;
        return -1;
    }

    /// <summary>Lăn chuột: xuống = +1 (ô kế), lên = -1. 0 nếu không lăn.</summary>
    public int ScrollStep()
    {
        if (Mouse.current == null || !CursorInputActive) return 0;

        float y = Mouse.current.scroll.ReadValue().y;
        return y < -0.01f ? 1 : y > 0.01f ? -1 : 0;
    }

    // Không có CursorLockManager trong scene thì coi như luôn nhận input (không làm hỏng game)
    private static bool CursorInputActive =>
        CursorLockManager.Instance == null || CursorLockManager.IsLocked;
}
