using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 1 ô túi đồ: số thứ tự + icon (hoặc tên nếu không có icon).
/// Ô đang chọn: viền sáng màu nhấn, phóng to nhẹ.
/// </summary>
public class InventorySlotUI : MonoBehaviour
{
    [SerializeField] private Image background;
    [SerializeField] private Image frame;
    [SerializeField] private Image icon;
    [SerializeField] private TMP_Text numberText;
    [SerializeField] private TMP_Text nameText;

    [SerializeField] private Color frameNormal = new Color(1f, 1f, 1f, 0.18f);
    [SerializeField] private Color frameActive = new Color(1f, 0.6f, 0.15f, 1f);
    [SerializeField] private Color backgroundNormal = new Color(0f, 0f, 0f, 0.45f);
    [SerializeField] private Color backgroundActive = new Color(0.15f, 0.08f, 0.02f, 0.7f);
    [SerializeField] private Color numberNormal = new Color(1f, 1f, 1f, 0.45f);
    [SerializeField] private float activeScale = 1.12f;
    [SerializeField] private float speed = 14f;

    private bool active;
    private float t;          // 0 = thường, 1 = đang chọn (lerp mượt)
    private float popTimer;   // nảy khi vừa có đồ mới
    private PickableItem shownItem;

    public void Setup(int number)
    {
        if (numberText != null) numberText.text = number.ToString();
    }

    public void Show(PickableItem item, bool isActive)
    {
        if (item != shownItem && item != null) popTimer = 0.2f;
        shownItem = item;
        active = isActive;

        bool hasIcon = item != null && item.icon != null;
        if (icon != null)
        {
            icon.enabled = hasIcon;
            if (hasIcon) icon.sprite = item.icon;
        }
        if (nameText != null)
        {
            nameText.enabled = item != null && !hasIcon;
            if (item != null) nameText.text = item.DisplayName.ToUpperInvariant();
        }
    }

    private void Awake() => Apply(0f);

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;
        float target = active ? 1f : 0f;
        if (Mathf.Approximately(t, target) && popTimer <= 0f) return;

        t = Mathf.MoveTowards(t, target, speed * 0.6f * dt);
        Apply(dt);
    }

    private void Apply(float dt)
    {
        float pop = 0f;
        if (popTimer > 0f)
        {
            popTimer -= dt;
            pop = Mathf.Sin(Mathf.Clamp01(popTimer / 0.2f) * Mathf.PI) * 0.12f;
        }

        transform.localScale = Vector3.one * (Mathf.Lerp(1f, activeScale, t) + pop);
        if (frame != null) frame.color = Color.Lerp(frameNormal, frameActive, t);
        if (background != null) background.color = Color.Lerp(backgroundNormal, backgroundActive, t);
        if (numberText != null) numberText.color = Color.Lerp(numberNormal, frameActive, t);
    }
}
