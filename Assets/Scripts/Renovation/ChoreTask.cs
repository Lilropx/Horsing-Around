using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Nhiệm vụ "việc vặt" nhiều bước (thay bóng đèn, ván sàn kêu, đổ rác, sơn tường).
/// Trạng thái chỉ là 1 số nguyên State (0..Steps) nên đồng bộ online rất gọn:
///  - Gameplay gọi Advance() -> NetWorld.ChoreStep: chơi đơn áp dụng ngay; online thì host duyệt, tăng State,
///    (tuỳ chọn) huỷ món đồ đã dùng rồi phát State tuyệt đối cho mọi client (Op.ChoreState).
///  - Tiền + QuestLog cộng trong ApplyState, chạy giống nhau trên mọi máy.
/// PayPerStep = true: mỗi bước là 1 phần việc được trả tiền riêng (vd. mỗi túi rác); false: trả khi xong hết.
/// </summary>
public abstract class ChoreTask : Interactable
{
    public static readonly List<ChoreTask> All = new List<ChoreTask>();

    [SerializeField] protected int reward = 15;
    [Tooltip("Id nhiệm vụ trên QuestLog (RenovationDirector đặt)")]
    public string questId;

    public int State { get; private set; }
    public abstract int Steps { get; }
    public bool IsDone => State >= Steps;
    protected virtual bool PayPerStep => false;
    /// <summary>Tổng tiền nhiệm vụ này đóng góp vào chỉ tiêu.</summary>
    public int TotalValue => PayPerStep ? reward * Steps : reward;

    private bool completedFired;

    protected virtual void OnEnable() => All.Add(this);
    protected virtual void OnDisable() => All.Remove(this);

    protected virtual void Start() => RenovationManager.RegisterTask(TotalValue);

    /// <summary>Đặt tiền công (RenovationDirector gọi lúc sinh nhà, trước Start).</summary>
    public void SetReward(int value) => reward = Mathf.Max(0, value);

    /// <summary>Yêu cầu tiến 1 bước (consume = món đồ trên tay bị tiêu hao, có thể null).</summary>
    protected void Advance(PickableItem consume = null) => NetWorld.ChoreStep(this, consume);

    /// <summary>Host kiểm tra yêu cầu (của mình hoặc client) có hợp lệ không.</summary>
    public virtual bool HostCanAdvance(PickableItem item) => !IsDone;

    /// <summary>Đặt trạng thái (tiến lên: cộng tiền / nhiệm vụ từng bước). Gọi lại với cùng giá trị thì không làm gì.</summary>
    public void ApplyState(int s)
    {
        s = Mathf.Clamp(s, 0, Steps);
        if (s < State)
        {
            ResetChore();
            if (s <= 0) return;
        }
        while (State < s)
        {
            State++;
            OnStep(State);
            if (PayPerStep)
            {
                RenovationManager.CompleteTask(reward);
                QuestLog.Report(questId);
            }
        }
        if (IsDone && !completedFired)
        {
            completedFired = true;
            if (!PayPerStep)
            {
                RenovationManager.CompleteTask(reward);
                QuestLog.Report(questId);
            }
            OnCompleted();
        }
    }

    /// <summary>Việc đã xong bị phá lại (vd. bóng đèn mới lại vỡ): trừ tiền, nhiệm vụ lùi, làm lại từ đầu.</summary>
    public void ResetChore()
    {
        if (State == 0) return;
        if (PayPerStep)
        {
            for (int i = 0; i < State; i++) RenovationManager.RevertTask(reward);
            QuestLog.Instance?.Regress(questId, State);
        }
        else if (completedFired)
        {
            RenovationManager.RevertTask(reward);
            QuestLog.Instance?.Regress(questId);
        }
        State = 0;
        completedFired = false;
        OnReset();
    }

    protected virtual void OnStep(int state) { }
    protected virtual void OnCompleted() { }
    protected virtual void OnReset() { }

    public override string OnLook() => string.Empty;
    protected override void Interact() { }

    /// <summary>Món đang cầm trên tay người chơi máy này nếu đúng itemId, không thì null.</summary>
    protected static PickableItem HeldItem(string itemId)
    {
        PlayerInteract pi = FindFirstObjectByType<PlayerInteract>();
        GameObject held = pi != null ? pi.HeldObject : null;
        return held != null && held.TryGetComponent(out PickableItem it) && it.itemId == itemId ? it : null;
    }
}
