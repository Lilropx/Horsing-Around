using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Vật bị hỏng cần sửa bằng vật liệu (cửa sổ vỡ...). Người chơi phải CẦM đúng vật liệu
/// (PickableItem.itemId trùng requiredItemId) rồi nhấn E để sửa. Vật liệu bị tiêu hao.
///
/// Có thể bị BÍT VÁN trước (boards): mỗi tấm ván (WindowBoard) phải cạy ra bằng búa rồi mới lắp được.
/// Cửa sổ: ván bít -> cạy hết ván (búa) -> kính vỡ lộ ra -> cầm TẤM KÍNH, nhấn E -> kính mới.
/// Thợ mù đập vỡ lại (BreakAgain) -> chỉ cần lắp kính lại (không bít ván nữa).
/// </summary>
public class Repairable : Interactable
{
    [Header("Repair")]
    [SerializeField] private string requiredItemId = "glass_pane";
    [SerializeField] private int reward = 25;
    [Tooltip("Tên vật liệu hiện trên prompt")]
    [SerializeField] private string materialName = "a glass pane";

    [Header("Prompt")]
    [Tooltip("Để trống = tự tạo theo materialName")]
    [SerializeField] private string brokenPrompt = "";

    [Header("Ván bít (tuỳ chọn)")]
    [SerializeField] private WindowBoard[] boards;

    [Header("Visual")]
    [SerializeField] private GameObject brokenVisual;
    [SerializeField] private GameObject repairedVisual;

    [Header("Events")]
    public UnityEvent onRepaired;
    public UnityEvent onWrongItem; // phát âm thanh / hiện thông báo
    public UnityEvent onBoardsRemoved;

    [Tooltip("Bị phá lại sau khi đã sửa (Thợ mù đập vỡ cửa sổ)")]
    public UnityEvent onBrokenAgain;

    private bool repaired;
    private PlayerInteract player;
    private int originalLayer;
    private bool boardsGone;

    public bool IsRepaired => repaired;
    public bool IsBoarded => !boardsGone;
    public int BoardsLeft
    {
        get
        {
            int n = 0;
            if (boards != null) foreach (WindowBoard b in boards) if (b != null && !b.Removed) n++;
            return n;
        }
    }

    public override string OnLook()
    {
        if (repaired) return string.Empty;
        if (IsBoarded) return $"Boarded up - pry off the planks with a HAMMER ({BoardsLeft} left)";
        return string.IsNullOrEmpty(brokenPrompt) ? $"[E] Install {materialName} (hold it in your hand)" : brokenPrompt;
    }

    /// <summary>Phá lại vật đã sửa: hiện lại trạng thái hỏng, trừ tiền, cần sửa lại từ đầu.</summary>
    public void BreakAgain()
    {
        if (!repaired) return;

        repaired = false;
        SetVisual(false);
        gameObject.layer = originalLayer; // tương tác lại được

        RenovationManager.RevertTask(reward);
        onBrokenAgain.Invoke();
        NetWorld.OnBrokenAgain(this); // host: báo cả phòng (thợ mù chỉ chạy ở host)
    }

    private void Start()
    {
        originalLayer = gameObject.layer;
        if (name.Contains("Window")) TaskTell.Add(gameObject, TaskTell.Kind.Draft, () => !IsRepaired); // gió lùa qua cửa sổ vỡ
        boardsGone = BoardsLeft == 0;
        if (boards != null)
        {
            foreach (WindowBoard b in boards)
            {
                if (b != null) b.Pried += OnBoardPried;
            }
        }

        SetVisual(false);
        RenovationManager.RegisterTask(reward);
    }

    private void OnBoardPried()
    {
        if (boardsGone || BoardsLeft > 0) return;
        boardsGone = true;
        onBoardsRemoved.Invoke();
    }

    protected override void Interact()
    {
        if (repaired) return;
        if (IsBoarded)
        {
            onWrongItem.Invoke();
            ScreenOverlay.Instance.Toast("Remove the boards first - hit them with a hammer", 2.5f);
            return;
        }

        if (player == null) player = FindFirstObjectByType<PlayerInteract>();
        GameObject held = player != null ? player.HeldObject : null;

        if (held == null
            || !held.TryGetComponent(out PickableItem item)
            || item.itemId != requiredItemId)
        {
            onWrongItem.Invoke();
            ScreenOverlay.Instance.Toast($"You need to hold {materialName}", 2f);
            return;
        }

        // Online: host duyệt rồi mọi máy cùng lắp (tấm kính bị gỡ khỏi tay khi sự kiện về)
        if (NetWorld.Active)
        {
            NetWorld.RequestRepair(this, item);
            return;
        }

        player.ConsumeHeld();
        ApplyRepair();
    }

    /// <summary>Lắp kính xong (không đụng tới vật liệu - người gọi tự lo). Dùng chung cho chơi đơn và online.</summary>
    public void ApplyRepair()
    {
        if (repaired) return;
        repaired = true;
        PlayerSfx.Play(PlayerSfx.GlassInstall, transform.position, 0.9f, 14f, 0.03f);
        SetVisual(true);

        // Đưa ra khỏi layer tương tác (giả định layer 0 = Default không nằm trong mask của PlayerInteract)
        gameObject.layer = 0;

        RenovationManager.CompleteTask(reward);
        onRepaired.Invoke();
    }

    private void SetVisual(bool isRepaired)
    {
        if (brokenVisual != null) brokenVisual.SetActive(!isRepaired);
        if (repairedVisual != null) repairedVisual.SetActive(isRepaired);
    }
}
