using TMPro;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Hiện tiền và tiến độ cải tạo. Gắn lên Canvas HUD trong scene có RenovationManager.
/// Mọi tham chiếu đều tuỳ chọn.
/// </summary>
public class RenovationHUD : MonoBehaviour
{
    [SerializeField] private TMP_Text moneyText;   // "$120 / $500"
    [SerializeField] private StatBar progressBar;  // tiến độ 0..100%

    public UnityEvent onGoalReached; // hiện thông báo "Hoàn thành!", mở cửa ra về...

    private RenovationManager manager;

    // Đăng ký ở Start (không phải OnEnable) để chắc chắn RenovationManager.Awake đã chạy
    private void Start()
    {
        manager = RenovationManager.Instance;
        if (manager == null)
        {
            Debug.LogWarning("RenovationHUD: không có RenovationManager trong scene.", this);
            return;
        }

        manager.OnMoneyChanged += OnMoneyChanged;
        manager.OnProgressChanged += OnProgressChanged;
        manager.OnGoalReached += OnGoalReached;

        OnMoneyChanged(manager.Money);
        OnProgressChanged(manager.Progress);
    }

    private void OnDestroy()
    {
        if (manager == null) return;

        manager.OnMoneyChanged -= OnMoneyChanged;
        manager.OnProgressChanged -= OnProgressChanged;
        manager.OnGoalReached -= OnGoalReached;
    }

    private void OnMoneyChanged(int money)
    {
        if (moneyText != null) moneyText.SetText("${0} / ${1}", money, manager.MoneyGoal);
    }

    private void OnProgressChanged(float progress)
    {
        if (progressBar != null) progressBar.SetValue(progress * 100f, 100f);
    }

    private void OnGoalReached() => onGoalReached.Invoke();
}
