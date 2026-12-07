using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Một dòng nhiệm vụ trên HUD: ô tick + tên + "2/5". Nhấp sáng khi có tiến độ.</summary>
public class QuestRowUI : MonoBehaviour
{
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text countText;
    [SerializeField] private Image checkFill;   // hiện khi hoàn thành

    [SerializeField] private Color activeColor = new Color(0.9f, 0.88f, 0.82f);
    [SerializeField] private Color doneColor = new Color(0.55f, 0.55f, 0.55f, 0.8f);
    [SerializeField] private Color flashColor = new Color(1f, 0.75f, 0.3f);
    [SerializeField] private float flashTime = 0.6f;

    private float flashTimer;
    private bool done;

    public void Bind(Quest q)
    {
        bool wasDone = done;
        done = q.IsCompleted;

        if (titleText != null)
        {
            titleText.text = q.title;
            titleText.fontStyle = done ? FontStyles.Strikethrough : FontStyles.Normal;
        }
        if (countText != null) countText.SetText("{0}/{1}", q.current, q.target);
        if (checkFill != null) checkFill.enabled = done;

        // Có tiến độ mới (không phải lần vẽ đầu) -> loé sáng
        if (q.current > 0 && (!done || !wasDone)) flashTimer = flashTime;
        ApplyColor();
    }

    private void Update()
    {
        if (flashTimer <= 0f) return;
        flashTimer -= Time.unscaledDeltaTime;
        ApplyColor();
    }

    private void ApplyColor()
    {
        Color baseColor = done ? doneColor : activeColor;
        Color c = flashTimer > 0f ? Color.Lerp(baseColor, flashColor, flashTimer / flashTime) : baseColor;

        if (titleText != null) titleText.color = c;
        if (countText != null) countText.color = c;
    }
}
