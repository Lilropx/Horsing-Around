using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

[Serializable]
public class Quest
{
    [Tooltip("Mã duy nhất, dùng để báo tiến độ. Vd: clean_floor")]
    public string id;
    [Tooltip("Tên hiện trên HUD. Vd: Lau sạch sàn nhà")]
    public string title;
    [Min(1)] public int target = 1;
    [Tooltip("Tắt = ẩn cho tới khi gọi QuestLog.StartQuest(id)")]
    public bool activeOnStart = true;

    [NonSerialized] public int current;
    [NonSerialized] public bool active;

    public bool IsCompleted => current >= target;
    public float Progress => target > 0 ? Mathf.Clamp01((float)current / target) : 1f;
}

/// <summary>
/// Danh sách nhiệm vụ của màn chơi. Đặt 1 object trong scene, thêm nhiệm vụ trong Inspector
/// (mặc định để trống) hoặc bằng code: QuestLog.Instance.AddQuest("id", "Tên", 3).
///
/// Báo tiến độ:
/// - Code:        QuestLog.Report("clean_floor");
/// - UnityEvent:  gắn QuestHook lên object (vd: Repairable) rồi nối onRepaired -> QuestHook.Report
/// </summary>
[DefaultExecutionOrder(-90)]
public class QuestLog : MonoBehaviour
{
    public static QuestLog Instance { get; private set; }

    [SerializeField] private List<Quest> quests = new List<Quest>();

    [Header("Events")]
    public UnityEvent<string> onQuestCompleted; // id
    public UnityEvent onAllCompleted;

    /// <summary>Có thay đổi (thêm / tiến độ / hoàn thành). HUD lắng nghe để vẽ lại.</summary>
    public event Action<Quest> Changed;

    public IReadOnlyList<Quest> Quests => quests;
    public int ActiveCount { get { int n = 0; foreach (Quest q in quests) if (q.active) n++; return n; } }

    private bool allCompletedFired;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("Có 2 QuestLog trong scene, bỏ bớt 1.", this);
            Destroy(this);
            return;
        }
        Instance = this;

        foreach (Quest q in quests)
        {
            q.current = 0;
            q.active = q.activeOnStart;
        }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ---------------- API tĩnh (an toàn khi scene không có QuestLog) ----------------

    public static void Report(string id, int amount = 1)
    {
        if (Instance != null) Instance.AddProgress(id, amount);
    }

    // ---------------- API ----------------

    /// <summary>Thêm nhiệm vụ lúc chơi. Trùng id thì trả về nhiệm vụ cũ.</summary>
    public Quest AddQuest(string id, string title, int target = 1)
    {
        Quest q = Find(id);
        if (q != null) return q;

        q = new Quest { id = id, title = title, target = Mathf.Max(1, target), active = true };
        quests.Add(q);
        allCompletedFired = false;
        Changed?.Invoke(q);
        return q;
    }

    /// <summary>Hiện nhiệm vụ đang ẩn (activeOnStart = false).</summary>
    public void StartQuest(string id)
    {
        Quest q = Find(id);
        if (q == null || q.active) return;

        q.active = true;
        allCompletedFired = false;
        Changed?.Invoke(q);
    }

    public void AddProgress(string id, int amount = 1)
    {
        Quest q = Find(id);
        if (q == null)
        {
            Debug.LogWarning($"QuestLog: không có nhiệm vụ id \"{id}\".", this);
            return;
        }
        if (q.IsCompleted) return;

        q.active = true; // làm được thì tự hiện
        q.current = Mathf.Clamp(q.current + amount, 0, q.target);
        Changed?.Invoke(q);

        if (q.IsCompleted)
        {
            onQuestCompleted.Invoke(q.id);
            CheckAllCompleted();
        }
    }

    /// <summary>Lùi tiến độ (việc đã làm bị phá). Chạy được cả khi nhiệm vụ đã hoàn thành.</summary>
    public void Regress(string id, int amount = 1)
    {
        Quest q = Find(id);
        if (q == null) return;

        q.current = Mathf.Max(0, q.current - Mathf.Abs(amount));
        q.active = true;
        allCompletedFired = false;
        Changed?.Invoke(q);
    }

    /// <summary>Tăng số lượng cần làm (vd: quái để lại thêm vết bẩn).</summary>
    public void AddTarget(string id, int amount = 1)
    {
        Quest q = Find(id);
        if (q == null) return;

        q.target += Mathf.Abs(amount);
        q.active = true;
        allCompletedFired = false;
        Changed?.Invoke(q);
    }

    /// <summary>Hoàn thành ngay.</summary>
    public void Complete(string id)
    {
        Quest q = Find(id);
        if (q != null) AddProgress(id, q.target - q.current);
    }

    public Quest Find(string id)
    {
        for (int i = 0; i < quests.Count; i++)
        {
            if (quests[i].id == id) return quests[i];
        }
        return null;
    }

    private void CheckAllCompleted()
    {
        if (allCompletedFired) return;

        foreach (Quest q in quests)
        {
            if (q.active && !q.IsCompleted) return;
        }
        allCompletedFired = true;
        onAllCompleted.Invoke();
    }
}
