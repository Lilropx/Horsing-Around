using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>Dựng nhanh UI bằng code (canvas, ảnh, chữ, nút) cho Loading / Win / Lose.</summary>
public static class UIFactory
{
    public static Canvas Canvas(string name, int sortingOrder, bool persistent)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster), typeof(CanvasGroup));
        if (persistent) UnityEngine.Object.DontDestroyOnLoad(go);
        var c = go.GetComponent<Canvas>();
        c.renderMode = RenderMode.ScreenSpaceOverlay;
        c.sortingOrder = sortingOrder;
        var s = go.GetComponent<CanvasScaler>();
        s.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        s.referenceResolution = new Vector2(1920f, 1080f);
        s.matchWidthOrHeight = 0.5f;
        return c;
    }

    public static RectTransform Rect(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        return rt;
    }

    /// <summary>Phủ kín cha.</summary>
    public static RectTransform Stretch(RectTransform rt)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        return rt;
    }

    public static Image Image(Transform parent, string name, Sprite sprite, Color color, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        RectTransform rt = Rect(parent, name, anchor, pos, size);
        var img = rt.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.raycastTarget = false;
        if (sprite != null && sprite.border != Vector4.zero) img.type = UnityEngine.UI.Image.Type.Sliced;
        return img;
    }

    public static TextMeshProUGUI Text(Transform parent, string name, string text, float size, Color color,
        Vector2 anchor, Vector2 pos, Vector2 box, TextAlignmentOptions align = TextAlignmentOptions.Center)
    {
        RectTransform rt = Rect(parent, name, anchor, pos, box);
        var t = rt.gameObject.AddComponent<TextMeshProUGUI>();
        TMP_FontAsset font = Font;
        if (font != null) t.font = font;
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        return t;
    }

    /// <summary>Nút bo góc, phóng to nhẹ khi rê chuột.</summary>
    public static Button Button(Transform parent, string name, string label, Vector2 anchor, Vector2 pos, Vector2 size,
        Color bg, Color fg, Action onClick)
    {
        Image img = Image(parent, name, ProceduralSprites.RoundRect, bg, anchor, pos, size);
        img.raycastTarget = true;
        var btn = img.gameObject.AddComponent<Button>();
        ColorBlock cb = btn.colors;
        cb.highlightedColor = new Color(1.25f, 1.2f, 1.1f);
        cb.pressedColor = new Color(0.8f, 0.8f, 0.8f);
        cb.fadeDuration = 0.08f;
        btn.colors = cb;
        btn.onClick.AddListener(() => onClick?.Invoke());
        img.gameObject.AddComponent<UIHoverScale>();
        TextMeshProUGUI t = Text(img.transform, "Label", label, size.y * 0.42f, fg, new Vector2(0.5f, 0.5f), Vector2.zero, size);
        t.fontStyle = FontStyles.Bold;
        return btn;
    }

    private static TMP_FontAsset cachedFont;

    /// <summary>Mượn font của UI có sẵn trong scene (đủ ký tự), không có thì font mặc định TMP.</summary>
    public static TMP_FontAsset Font
    {
        get
        {
            if (cachedFont != null) return cachedFont;
            // Lấy font DÙNG NHIỀU NHẤT trong scene (bỏ qua font mặc định TMP). Trước đây lấy chữ đầu tiên tìm được
            // (thứ tự ngẫu nhiên) -> mỗi lần chạy UI dựng bằng code ra một font khác (ROGENZ hoặc LiberationSans).
            var counts = new System.Collections.Generic.Dictionary<TMP_FontAsset, int>();
            TMP_FontAsset fallback = TMP_Settings.defaultFontAsset, best = null;
            int bestCount = 0;
            foreach (TMP_Text t in UnityEngine.Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (t.font == null || t.font == fallback) continue;
                counts.TryGetValue(t.font, out int n);
                counts[t.font] = ++n;
                if (n > bestCount) { bestCount = n; best = t.font; }
            }
            if (best != null) return cachedFont = best;
            return fallback;
        }
    }

    public static void EnsureEventSystem()
    {
        if (EventSystem.current != null || UnityEngine.Object.FindFirstObjectByType<EventSystem>() != null) return;
        new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
    }
}

/// <summary>Nút phóng to nhẹ khi rê chuột vào (chạy cả khi timeScale = 0).</summary>
public class UIHoverScale : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    public float hoverScale = 1.08f;
    private float target = 1f;

    public void OnPointerEnter(PointerEventData e) => target = hoverScale;
    public void OnPointerExit(PointerEventData e) => target = 1f;

    private void Update()
    {
        float s = Mathf.Lerp(transform.localScale.x, target, 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime));
        transform.localScale = new Vector3(s, s, 1f);
    }
}
