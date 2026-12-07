using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Panel nhiệm vụ / tiến trình (góc trái trên, dưới chỉ số):
///   TASKS                 $120 / $500
///   [=========-------]  (tiến độ cải tạo từ RenovationManager, ẩn nếu không có)
///   [ ] Lau sàn           0/3
///   [x] Sửa cửa sổ        1/1
/// Các dòng nhiệm vụ lấy từ QuestLog, tự tạo từ rowTemplate.
/// </summary>
public class QuestHUD : MonoBehaviour
{
    [Header("Tiến trình chung")]
    [SerializeField] private TMP_Text moneyText;
    [SerializeField] private Image progressFill;      // Image Type = Filled, Horizontal
    [SerializeField] private GameObject progressRoot; // ẩn khi không có RenovationManager
    [SerializeField] private float fillSpeed = 6f;

    [Header("Danh sách nhiệm vụ")]
    [SerializeField] private QuestRowUI rowTemplate;
    [SerializeField] private Transform rowContainer;
    [Tooltip("Hiện khi chưa có nhiệm vụ nào")]
    [SerializeField] private GameObject emptyLabel;

    private readonly Dictionary<Quest, QuestRowUI> rows = new Dictionary<Quest, QuestRowUI>();
    private QuestLog log;
    private RenovationManager renovation;
    private float progressTarget, progressShown;

    private void Start()
    {
        if (rowTemplate != null) rowTemplate.gameObject.SetActive(false);

        log = QuestLog.Instance;
        if (log != null)
        {
            log.Changed += OnQuestChanged;
            foreach (Quest q in log.Quests) OnQuestChanged(q);
        }

        renovation = RenovationManager.Instance;
        if (renovation != null)
        {
            renovation.OnMoneyChanged += OnMoneyChanged;
            renovation.OnProgressChanged += OnProgressChanged;
            OnMoneyChanged(renovation.Money);
            progressShown = progressTarget = renovation.Progress;
        }

        if (progressRoot != null) progressRoot.SetActive(renovation != null);
        if (moneyText != null) moneyText.gameObject.SetActive(renovation != null);
        if (progressFill != null) progressFill.fillAmount = progressShown;
        RefreshEmpty();
    }

    private void OnDestroy()
    {
        if (log != null) log.Changed -= OnQuestChanged;
        if (renovation != null)
        {
            renovation.OnMoneyChanged -= OnMoneyChanged;
            renovation.OnProgressChanged -= OnProgressChanged;
        }
    }

    private void Update()
    {
        if (progressFill == null || Mathf.Approximately(progressShown, progressTarget)) return;

        progressShown = Mathf.Lerp(progressShown, progressTarget, 1f - Mathf.Exp(-fillSpeed * Time.unscaledDeltaTime));
        if (Mathf.Abs(progressShown - progressTarget) < 0.001f) progressShown = progressTarget;
        progressFill.fillAmount = progressShown;
    }

    private void OnQuestChanged(Quest q)
    {
        if (!q.active) return;

        if (!rows.TryGetValue(q, out QuestRowUI row))
        {
            if (rowTemplate == null || rowContainer == null) return;

            row = Instantiate(rowTemplate, rowContainer);
            row.name = "Quest_" + q.id;
            row.gameObject.SetActive(true);
            rows.Add(q, row);
            RefreshEmpty();
        }

        row.Bind(q);
    }

    private void OnMoneyChanged(int money)
    {
        if (moneyText != null) moneyText.SetText("${0} / ${1}", money, renovation.MoneyGoal);
    }

    private void OnProgressChanged(float p) => progressTarget = p;

    private void RefreshEmpty()
    {
        if (emptyLabel != null) emptyLabel.SetActive(rows.Count == 0);
    }
}
