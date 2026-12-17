using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Gắn lên Player. Trốn vào HidingSpot (tủ quần áo): người chơi đứng yên bên trong, nhìn qua khe cửa,
/// nhấn E lần nữa để ra. Trong lúc trốn:
///  - Không đi lại, không tương tác, đèn pin tự tắt (vẫn xoay nhìn được).
///  - Quái sợ sáng không bắt được (nó sẽ đến lục tủ một lúc rồi bỏ đi), Baker Cat ngồi chờ trước tủ.
/// </summary>
public class PlayerHiding : MonoBehaviour
{
    public static PlayerHiding Local { get; private set; }

    [SerializeField] private float enterExitNoiseRadius = 4f;
    [Tooltip("Độ cao mắt so với sàn tủ khi trốn (nhìn qua khe nan chớp)")]
    [SerializeField] private float eyeHeight = 1.55f;

    private float standOffset = 1f;
    private GameObject stashedItem; // đồ đang cầm, ẩn đi trong lúc trốn
    private Transform cam;

    public UnityEvent onHide;
    public UnityEvent onLeave;

    public bool IsHidden => spot != null;
    public HidingSpot Spot => spot;

    /// <summary>Tiện cho quái: người chơi (local) có đang trốn không.</summary>
    public static bool PlayerIsHidden => Local != null && Local.IsHidden;

    private HidingSpot spot;
    private float enteredAt;

    private CharacterController controller;
    private PlayerMotor motor;
    private PlayerInteract interact;
    private InputManager input;
    private Flashlight flashlight;
    private PlayerHealth health;
    private PlayerRestraint restraint;

    private void Awake()
    {
        Local = this;
        controller = GetComponent<CharacterController>();
        motor = GetComponent<PlayerMotor>();
        interact = GetComponent<PlayerInteract>();
        input = GetComponent<InputManager>();
        flashlight = GetComponent<Flashlight>();
        health = GetComponent<PlayerHealth>();
        restraint = GetComponent<PlayerRestraint>();
        if (TryGetComponent(out PlayerLook look) && look.cam != null) cam = look.cam.transform;
        if (!TryGetComponent(out ClosetDread _)) gameObject.AddComponent<ClosetDread>(); // trốn quá lâu: Shade lôi đi
    }

    /// <summary>Quái nhớ tủ giật cửa (ClosetSearch / tin Unhide từ host): bị lôi ra ngoài (quái khựng lại 1,5 giây: chạy ngay!).</summary>
    public void ForceOut()
    {
        if (!IsHidden) return;
        HidingSpot s = spot;
        Leave();
        s.Rattle(1f);
    }

    private void OnDestroy()
    {
        if (Local == this) Local = null;
    }

    public bool Enter(HidingSpot target)
    {
        if (target == null || IsHidden || target.Occupied) return false;
        if (health != null && health.IsDead) return false;
        if (restraint != null && restraint.IsRestrained) return false;

        spot = target;
        spot.Occupied = true;
        NetSfx.Player(PlayerSfx.HideIn, target.transform.position + Vector3.up, 0.8f, 12f);
        enteredAt = Time.time;

        // PlayerInteract sắp bị tắt: xoá viền highlight + dòng nhắc nó đang hiện
        spot.SetHighlight(false);
        if (TryGetComponent(out PlayerUI ui)) ui.UpdateInteractionPrompt(string.Empty);

        // PlayerInteract bị tắt thì không còn kéo đồ đang cầm theo tay -> cất đồ đi, ra tủ lấy lại
        stashedItem = interact != null ? interact.HeldObject : null;
        if (stashedItem != null) stashedItem.SetActive(false);

        if (flashlight != null) flashlight.SetOn(false);
        if (motor != null) motor.enabled = false;
        if (interact != null) interact.enabled = false;
        if (controller != null) controller.enabled = false; // để đứng lọt trong tủ

        // Gốc Player không nằm ở chân -> nhớ khoảng cách gốc-sàn để lúc ra đặt lại đúng,
        // và tính độ cao sao cho MẮT nằm ở eyeHeight (nhìn qua khe nan chớp)
        standOffset = Physics.Raycast(transform.position + Vector3.up * 0.1f, Vector3.down, out RaycastHit ground, 5f, 1, QueryTriggerInteraction.Ignore)
            ? transform.position.y - ground.point.y
            : standOffset;
        float camOffset = cam != null ? cam.position.y - transform.position.y : 1.6f;

        Vector3 hidePos = spot.HidePosition;
        hidePos.y = spot.HidePosition.y + eyeHeight - camOffset;
        transform.SetPositionAndRotation(hidePos, spot.FacingRotation);

        spot.PlayDoor();
        NoiseSystem.Emit(spot.transform.position, enterExitNoiseRadius, NoiseType.Impact, spot.gameObject);
        ScreenOverlay.Instance.SetHint("Hiding...  [E] Leave");
        onHide.Invoke();
        return true;
    }

    public void Leave()
    {
        if (!IsHidden) return;

        HidingSpot s = spot;
        spot = null;
        s.Occupied = false;
        NetSfx.Player(PlayerSfx.HideOut, s.transform.position + Vector3.up, 0.8f, 12f);

        transform.position = s.ExitPosition + Vector3.up * standOffset;
        if (controller != null) controller.enabled = true;
        if (motor != null) motor.enabled = true;
        if (interact != null) interact.enabled = true;

        // Lấy lại đồ đã cất (PlayerInteract.LateUpdate sẽ đặt nó về tay ngay frame này)
        if (stashedItem != null) stashedItem.SetActive(true);
        stashedItem = null;

        s.PlayDoor();
        NoiseSystem.Emit(s.transform.position, enterExitNoiseRadius, NoiseType.Impact, s.gameObject);
        ScreenOverlay.Instance.SetHint(null);
        onLeave.Invoke();
    }

    private void Update()
    {
        if (!IsHidden) return;

        if (health != null && health.IsDead)
        {
            Leave();
            return;
        }

        // Bỏ qua cú bấm E vừa dùng để chui vào tủ
        if (Time.time - enteredAt > 0.3f && input != null && input.enabled && input.InteractPressed())
            Leave();
    }
}
