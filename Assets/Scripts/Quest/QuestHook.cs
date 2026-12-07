using UnityEngine;

/// <summary>
/// Cầu nối để báo tiến độ nhiệm vụ từ UnityEvent mà không cần tham chiếu tới QuestLog trong scene
/// (dùng được trong prefab). Ví dụ trên BrokenWindow:
///   QuestHook.questId = "fix_windows",  Repairable.onRepaired -> QuestHook.Report
/// </summary>
public class QuestHook : MonoBehaviour
{
    [SerializeField] private string questId;
    [SerializeField, Min(1)] private int amount = 1;

    public void Report() => QuestLog.Report(questId, amount);
    public void StartQuest() { if (QuestLog.Instance != null) QuestLog.Instance.StartQuest(questId); }
    public void Complete() { if (QuestLog.Instance != null) QuestLog.Instance.Complete(questId); }
}
