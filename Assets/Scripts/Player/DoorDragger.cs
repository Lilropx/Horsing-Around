using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Giữ chuột trái khi nhìn vào cánh cửa (DragDoor) để NẮM cửa. Trong lúc nắm vẫn xoay người / đi lại bình thường;
/// "tay" là điểm trước mặt camera ở khoảng cách lúc nắm, cánh cửa bị kéo theo tay (cửa nặng, có quán tính).
/// Chuột trái không dùng dụng cụ đang cầm khi đang nhìn / nắm cửa. CrosshairUI tự gắn component này lên Player.
/// </summary>
[DefaultExecutionOrder(-5)] // sau InputManager (-10), trước PlayerInteract (0)
public class DoorDragger : MonoBehaviour
{
    [SerializeField] private float reach = 2.6f;
    [SerializeField] private Vector2 holdDistance = new Vector2(0.7f, 1.8f);

    /// <summary>Đang nắm cửa.</summary>
    public static bool IsDragging { get; private set; }
    /// <summary>Đang nhìn vào cửa hoặc nắm cửa (PlayerInteract không dùng chuột trái cho dụng cụ).</summary>
    public static bool Blocking => IsDragging || aimed != null;

    public static bool CanGrab(DragDoor door) => door != null && aimed == door;
    private static DragDoor aimed;
    private DragDoor dragging;
    private float grabDistance;
    private Camera cam;
    private int mask;

    private void Awake()
    {
        PlayerLook look = GetComponent<PlayerLook>();
        cam = look != null ? look.cam : Camera.main;
        mask = LayerMask.GetMask("Interactable", "Default");
    }

    private void OnDisable() { Release(); aimed = null; }

    private void Update()
    {
        Mouse mouse = Mouse.current;
        bool cursorFree = CursorLockManager.Instance != null && !CursorLockManager.IsLocked;
        if (mouse == null || cam == null || cursorFree || PlayerHiding.PlayerIsHidden)
        {
            Release();
            aimed = null;
            return;
        }

        if (dragging != null)
        {
            Vector3 hand = cam.transform.position + cam.transform.forward * grabDistance;
            if (!mouse.leftButton.isPressed || !dragging.SetHand(hand)) Release();
            else return;
        }

        aimed = null;
        if (Physics.Raycast(cam.transform.position, cam.transform.forward, out RaycastHit hit, reach, mask, QueryTriggerInteraction.Ignore))
            aimed = hit.collider.GetComponentInParent<DragDoor>();

        if (aimed != null && mouse.leftButton.wasPressedThisFrame)
        {
            dragging = aimed;
            IsDragging = true;
            grabDistance = Mathf.Clamp(hit.distance, holdDistance.x, holdDistance.y);
            dragging.BeginGrab(hit.point);
        }
    }

    private void Release()
    {
        if (dragging != null) dragging.EndGrab();
        dragging = null;
        IsDragging = false;
    }
}
