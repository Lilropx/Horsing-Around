using TMPro;
using UnityEngine;

/// <summary>
/// Thùng rác ở sảnh vào: ném / thả túi rác ("trash_bag") vào miệng thùng -> mỗi túi được trả tiền.
/// Online: chỉ host bắt túi rơi vào (vật lý đồ ở host là chuẩn), client nhận số túi qua Op.ChoreState.
/// Số túi cần đổ do RenovationDirector đặt (SetGoal) trước Start.
/// </summary>
public class TrashBin : ChoreTask
{
    public const string BagId = "trash_bag";

    [SerializeField] private int goal = 3;
    [SerializeField] private TMP_Text label;

    public override int Steps => goal;
    protected override bool PayPerStep => true;

    public void SetGoal(int bags, int rewardPerBag)
    {
        goal = Mathf.Max(1, bags);
        reward = rewardPerBag;
    }

    protected override void Start()
    {
        base.Start();
        Refresh();
    }

    private void OnTriggerStay(Collider other)
    {
        if (IsDone || (NetWorld.Active && !NetWorld.IsHost)) return;
        PickableItem it = other.GetComponentInParent<PickableItem>();
        if (it == null || it.itemId != BagId) return;
        if (it.TryGetComponent(out Rigidbody rb) && rb.isKinematic) return; // còn đang cầm trên tay
        Advance(it);
    }

    public override bool HostCanAdvance(PickableItem item) => !IsDone && item != null && item.itemId == BagId;

    public override string OnLook() => IsDone ? "All trash hauled out" : $"Trash bin - throw TRASH BAGS in ({State}/{goal})";

    protected override void OnStep(int state)
    {
        AudioLibrary.PlayAt("Chores/TrashDrop", transform.position, 0.8f, 10f, ProceduralAudio.Slam, 0.1f);
        ScreenOverlay.Instance?.Toast(state >= goal ? "All trash hauled out!" : $"Trash {state}/{goal}", 2f);
        Refresh();
    }

    protected override void OnReset() => Refresh();

    private void Refresh()
    {
        if (label != null) label.text = $"TRASH\n{State}/{goal}";
    }
}
