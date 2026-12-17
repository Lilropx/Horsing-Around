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

    private void Awake()
    {
        activeColor = new Color32(46,39,25,255);
        doneColor = new Color32(96,82,56,255);
        flashColor = new Color32(147,57,14,255);
        GetComponent<LayoutElement>().preferredHeight = 52;
        foreach (var text in new[] { titleText, countText })
        {
            text.fontSize = 20;
            text.GetComponent<LayoutElement>().preferredHeight = 52;
        }
        checkFill.transform.parent.GetComponent<LayoutElement>().minWidth = 20;
        countText.GetComponent<LayoutElement>().minWidth = 54;
        titleText.textWrappingMode = TextWrappingModes.Normal;
        titleText.enableAutoSizing = true;
        titleText.fontSizeMin = 16;
        titleText.fontSizeMax = 20;
        titleText.maxVisibleLines = 2;
        titleText.overflowMode = TextOverflowModes.Ellipsis;
        checkFill.color = checkFill.transform.parent.GetComponent<Image>().color = activeColor;
        UIFactory.Image(transform, "Rule", null, new Color(0.27f,0.2f,0.11f,0.35f),
            new Vector2(.5f,0), Vector2.zero, new Vector2(304,1)).gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        ApplyColor();
    }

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
