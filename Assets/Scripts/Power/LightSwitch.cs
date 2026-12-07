using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Công tắc đèn của một phòng (LightingDirector đặt cạnh cửa vào). Nhấn E bật/tắt.
/// Mất điện / phòng hỏng đèn / quái sợ sáng đang hiện hình thì bấm vô dụng.
/// Đèn báo nhỏ phát sáng mờ để tìm được công tắc trong bóng tối.
/// Quy ước gắn tường: +Z hướng vào tường.
/// </summary>
public class LightSwitch : Interactable
{
    [SerializeField] private RoomModule room;
    [SerializeField] private Transform toggle;
    [SerializeField] private Renderer indicator;
    [SerializeField] private float clickNoiseRadius = 2f;

    [Header("Màu đèn báo")]
    [SerializeField] private Color onColor = new Color(0.4f, 1f, 0.4f);
    [SerializeField] private Color offColor = new Color(1f, 0.75f, 0.25f);  // dễ tìm trong tối
    [SerializeField] private Color deadColor = new Color(0.35f, 0.05f, 0.05f);

    public UnityEvent onClick;

    private MaterialPropertyBlock mpb;
    private int lastVisual = -1;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

    public RoomModule Room
    {
        get => room;
        set => room = value;
    }

    private void Awake()
    {
        mpb = new MaterialPropertyBlock();
        if (room == null) room = GetComponentInParent<RoomModule>();
    }

    public override string OnLook()
    {
        PowerSystem p = PowerSystem.Instance;
        if (p == null || room == null) return "Light switch";
        if (p.IsRoomBroken(room)) return "Light switch (the bulbs are broken)";
        return p.IsRoomSwitchOn(room) ? "Turn lights off" : "Turn lights on";
    }

    protected override void Interact()
    {
        PowerSystem p = PowerSystem.Instance;
        if (p == null || room == null) return;

        PowerSystem.SwitchResult result = p.ToggleSwitch(room);
        PlayerSfx.Play(PlayerSfx.LightSwitch, transform.position, 0.7f, 10f, 0.05f);
        // Online (client): đã bật/tắt thử ở máy mình, nhờ host làm thật (trạng thái điện của host ghi đè)
        if (result != PowerSystem.SwitchResult.Broken && result != PowerSystem.SwitchResult.Locked) NetWorld.RequestSwitch(room);
        NoiseSystem.Emit(transform.position, clickNoiseRadius, NoiseType.Tool, gameObject);
        onClick.Invoke();

        switch (result)
        {
            case PowerSystem.SwitchResult.NoPower: ScreenOverlay.Instance.Toast("No power... find the fuse box"); break;
            case PowerSystem.SwitchResult.Broken: ScreenOverlay.Instance.Toast("The bulbs in this room are broken"); break;
            case PowerSystem.SwitchResult.DeadBulbs: ScreenOverlay.Instance.Toast("The lights won't come on... reset the fuse box"); break;
            case PowerSystem.SwitchResult.Locked: ScreenOverlay.Instance.Toast("The switch won't budge. Something is holding it..."); break;
        }
    }

    private void Update()
    {
        PowerSystem p = PowerSystem.Instance;
        if (p == null || room == null) return;

        bool switchOn = p.IsRoomSwitchOn(room);
        bool lit = p.IsRoomLit(room);
        int visual = lit ? 2 : switchOn ? 1 : 0;
        if (visual == lastVisual) return;
        lastVisual = visual;

        if (toggle != null) toggle.localRotation = Quaternion.Euler(switchOn ? -18f : 18f, 0f, 0f);

        if (indicator != null)
        {
            Color c = lit ? onColor : switchOn ? deadColor : offColor;
            indicator.GetPropertyBlock(mpb);
            mpb.SetColor(BaseColorId, c);
            mpb.SetColor(EmissionId, c * (lit ? 1.5f : 2.5f));
            indicator.SetPropertyBlock(mpb);
        }
    }
}
