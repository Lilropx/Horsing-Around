using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// Khoá chuột vào giữa màn hình khi chơi.
/// Nhấn phím toggle (mặc định Esc) để mở/khoá lại, click vào game để khoá lại.
/// Script khác (Keypad, menu...) gọi CursorLockManager.SetLocked(false/true) khi mở/đóng UI.
/// </summary>
public class CursorLockManager : MonoBehaviour
{
    public static CursorLockManager Instance { get; private set; }

    public static bool IsLocked => Cursor.lockState == CursorLockMode.Locked;

    [SerializeField] private bool lockOnStart = true;
    [SerializeField] private Key toggleKey = Key.Escape;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }
        Instance = this;
        if (GetComponent<PauseMenu>() == null) gameObject.AddComponent<PauseMenu>(); // menu ESC khi đang chơi
    }

    private void Start()
    {
        if (lockOnStart) SetLocked(true);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        // Có menu tạm dừng thì ESC do PauseMenu xử lý
        if (PauseMenu.Instance != null && toggleKey == Key.Escape) { }
        else if (kb != null && !ChatSystem.Typing && !ChatSystem.JustClosed && kb[toggleKey].wasPressedThisFrame)
        {
            SetLocked(!IsLocked);
            return;
        }

        // Đang mở chuột: click vào vùng game (không phải UI) để khoá lại
        if (!IsLocked && !PauseMenu.IsOpen
            && Mouse.current != null
            && Mouse.current.leftButton.wasPressedThisFrame
            && (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject())
            && !CursorNeeded())
        {
            SetLocked(true);
        }
    }

    /// <summary>Màn hình cần chuột tự do (biên bản tai nạn / màn thắng; người chết chưa vào dead cam): click không khoá chuột lại.</summary>
    private static bool CursorNeeded()
    {
        if (ShopUI.IsOpen || TutorialFieldManual.IsOpen) return true;
        if (FindFirstObjectByType<EndScreen>() != null) return true;
        if (Spectator.Active != null) return false;
        PlayerHealth h = FindFirstObjectByType<PlayerHealth>();
        return h != null && h.IsDead;
    }

    public static void SetLocked(bool locked)
    {
        Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !locked;
    }
}