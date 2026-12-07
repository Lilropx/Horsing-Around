using System;
using UnityEngine;

/// <summary>
/// Quản lý tiến độ cải tạo + tiền. Đặt 1 object duy nhất trong scene.
/// Các task (Dirt, Repairable...) tự đăng ký giá trị khi Start và báo hoàn thành khi xong.
/// </summary>
[DefaultExecutionOrder(-100)] // chạy Awake trước các task để Instance luôn sẵn sàng
public class RenovationManager : MonoBehaviour
{
    public static RenovationManager Instance { get; private set; }

    [SerializeField] private int moneyGoal = 500; // nên <= tổng giá trị các task trong scene

    public int Money { get; private set; }
    public int MoneyGoal => moneyGoal;

    /// <summary>Đặt chỉ tiêu tiền (RenovationDirector gọi sau khi rải nhiệm vụ cho nhà sinh tự động).</summary>
    public void SetMoneyGoal(int goal)
    {
        moneyGoal = Mathf.Max(1, goal);
        OnMoneyChanged?.Invoke(Money); // để HUD vẽ lại "tiền / chỉ tiêu"
    }
    public int TotalValue { get; private set; }
    public int CompletedValue { get; private set; }
    public float Progress => TotalValue > 0 ? (float)CompletedValue / TotalValue : 0f;

    public event Action<float> OnProgressChanged; // 0..1
    public event Action<int> OnMoneyChanged;
    public event Action OnGoalReached;

    private bool goalReached;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public static void RegisterTask(int value)
    {
        if (Instance != null) Instance.TotalValue += value;
    }

    /// <summary>Việc đã xong bị phá (quái phá lại): trừ tiến độ và tiền.</summary>
    public static void RevertTask(int value)
    {
        RenovationManager m = Instance;
        if (m == null) return;

        m.CompletedValue = Mathf.Max(0, m.CompletedValue - value);
        m.Money = Mathf.Max(0, m.Money - value);

        m.OnProgressChanged?.Invoke(m.Progress);
        m.OnMoneyChanged?.Invoke(m.Money);
    }

    public static void CompleteTask(int value)
    {
        RenovationManager m = Instance;
        if (m == null) return;

        m.CompletedValue += value;
        m.Money += value;

        m.OnProgressChanged?.Invoke(m.Progress);
        m.OnMoneyChanged?.Invoke(m.Money);

        if (!m.goalReached && m.Money >= m.moneyGoal)
        {
            m.goalReached = true;
            m.OnGoalReached?.Invoke();
        }
    }
}