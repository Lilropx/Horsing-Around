using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Hiệu ứng cho nút chữ trong menu: rê chuột / chọn bằng bàn phím thì chữ sáng lên,
/// trượt sang phải một chút và hiện mũi tên chỉ báo.
/// </summary>
[RequireComponent(typeof(Button))]
public class MenuButton : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
{
    [SerializeField] private TMP_Text label;
    [SerializeField] private RectTransform content;   // phần trượt sang phải (chứa label)
    [SerializeField] private GameObject indicator;    // mũi tên ">"

    [SerializeField] private Color normalColor = new Color(0.75f, 0.73f, 0.7f);
    [SerializeField] private Color highlightColor = Color.white;
    [SerializeField] private Color disabledColor = new Color(0.4f, 0.4f, 0.4f, 0.6f);
    [SerializeField] private float slideDistance = 18f;
    [SerializeField] private float speed = 14f;

    private Button button;
    private bool highlighted;
    private Vector2 restPos;

    private void Awake()
    {
        button = GetComponent<Button>();
        if (content != null) restPos = content.anchoredPosition;
        Apply(true);
    }

    private void OnDisable()
    {
        highlighted = false;
        Apply(true);
    }

    public void OnPointerEnter(PointerEventData e)
    {
        // Rê chuột = chọn -> đồng bộ với điều khiển bàn phím
        if (button.interactable && EventSystem.current != null)
            EventSystem.current.SetSelectedGameObject(gameObject);
    }

    public void OnPointerExit(PointerEventData e) { }

    public void OnSelect(BaseEventData e) => highlighted = true;
    public void OnDeselect(BaseEventData e) => highlighted = false;

    private void Update() => Apply(false);

    private void Apply(bool instant)
    {
        bool on = highlighted && button != null && button.interactable;
        float k = instant ? 1f : 1f - Mathf.Exp(-speed * Time.unscaledDeltaTime);

        // Chỉ ghi khi còn khác biệt -> không bắt TMP/Canvas rebuild mỗi frame khi đã đứng yên
        if (label != null)
        {
            Color target = button != null && !button.interactable ? disabledColor : (on ? highlightColor : normalColor);
            Color c = label.color;
            if (c != target)
                label.color = Mathf.Abs(c.r - target.r) + Mathf.Abs(c.a - target.a) < 0.01f ? target : Color.Lerp(c, target, k);
        }

        if (content != null)
        {
            Vector2 target = restPos + (on ? Vector2.right * slideDistance : Vector2.zero);
            Vector2 p = content.anchoredPosition;
            if (p != target)
                content.anchoredPosition = (p - target).sqrMagnitude < 0.01f ? target : Vector2.Lerp(p, target, k);
        }

        if (indicator != null && indicator.activeSelf != on) indicator.SetActive(on);
    }
}
