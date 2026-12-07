using UnityEngine;

/// <summary>
/// Lớp cha của mọi vật tương tác được (nhấn E). Viền highlight dùng Quick Outline:
/// nếu object chưa có component Outline thì sẽ tự thêm vào lần đầu được nhìn tới.
/// </summary>
public abstract class Interactable : MonoBehaviour
{
    public bool useEvents;
    public string promptMessage;

    private static readonly Color HighlightColor = new Color(1f, 0.82f, 0.45f);
    private const float HighlightWidth = 4f;

    private InteractionEvent interactionEvent;
    private Outline outline;

    /// <summary>Text hiện trên prompt. Override để đổi theo trạng thái (vd: Open/Close).</summary>
    public virtual string OnLook() => promptMessage;

    public void BaseInteract()
    {
        if (useEvents)
        {
            if (interactionEvent == null) TryGetComponent(out interactionEvent);

            if (interactionEvent != null)
                interactionEvent.onInteract.Invoke();
            else
                Debug.LogWarning($"{name}: useEvents = true nhưng thiếu InteractionEvent.", this);
        }

        Interact();
    }

    /// <summary>Bật/tắt viền highlight. Outline được tạo lười (chỉ khi cần) và cache lại.</summary>
    public void SetHighlight(bool on)
    {
        if (outline == null)
        {
            if (!on) return; // chưa từng highlight thì không cần tạo

            if (!TryGetComponent(out outline))
            {
                outline = gameObject.AddComponent<Outline>();
                outline.OutlineMode = Outline.Mode.OutlineVisible;
                outline.OutlineColor = HighlightColor;
                outline.OutlineWidth = HighlightWidth;
            }
        }

        outline.enabled = on;
    }

    protected virtual void Interact()
    {
    }
}
