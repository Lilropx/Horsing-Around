using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

/// <summary>
/// Lớp UI phủ màn hình, tự dựng lúc chạy (không cần prefab):
/// - Thanh giãy (bị quái trói / nhào bột)
/// - Thông báo ngắn (toast)
/// - Màn hình chết với nút Restart / Main Menu
/// Gọi qua ScreenOverlay.Instance (tự tạo nếu chưa có).
/// </summary>
public class ScreenOverlay : MonoBehaviour
{
    private static ScreenOverlay instance;

    public static ScreenOverlay Instance
    {
        get
        {
            if (instance == null) instance = FindFirstObjectByType<ScreenOverlay>();
            if (instance == null) instance = new GameObject("ScreenOverlay").AddComponent<ScreenOverlay>();
            return instance;
        }
    }

    private TMP_FontAsset font;

    private GameObject strugglePanel;
    private TextMeshProUGUI struggleText;
    private RectTransform struggleFill;
    private RectTransform struggleTimer;

    private CanvasGroup toastGroup;
    private TextMeshProUGUI toastText;
    private float toastUntil;

    private TextMeshProUGUI hintText;

    private GameObject batteryPanel;
    private RectTransform batteryFill;
    private Image batteryFillImage;
    private TextMeshProUGUI batteryText;
    private int lastBatteryPct = -1;
    private bool lastBatteryOn;

    private GameObject deathPanel;
    private TextMeshProUGUI deathCause;
    private Action onRestart, onMenu;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        Build();
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    private void Update()
    {
        if (toastGroup == null) return;
        float remaining = toastUntil - Time.unscaledTime;
        toastGroup.alpha = Mathf.Clamp01(remaining / 0.5f); // mờ dần nửa giây cuối
    }

    // ================================================================ API

    /// <param name="progress">0..1 tiến độ giãy thoát</param>
    /// <param name="timeLeft01">0..1 thời gian còn lại</param>
    public void ShowStruggle(string text, float progress, float timeLeft01)
    {
        strugglePanel.SetActive(true);
        struggleText.text = text;
        struggleFill.anchorMax = new Vector2(Mathf.Clamp01(progress), 1f);
        struggleTimer.anchorMax = new Vector2(Mathf.Clamp01(timeLeft01), 1f);
    }

    public void HideStruggle() => strugglePanel.SetActive(false);

    public void Toast(string text, float duration = 3f)
    {
        toastText.text = text;
        toastUntil = Time.unscaledTime + duration;
        toastGroup.alpha = 1f;
    }

    public void ShowDeath(string cause, Action restart, Action mainMenu)
    {
        onRestart = restart;
        onMenu = mainMenu;
        deathCause.text = string.IsNullOrEmpty(cause) ? "" : cause;
        HideStruggle();
        deathPanel.SetActive(true);
        EnsureEventSystem();
    }

    public void HideDeath() => deathPanel.SetActive(false);

    /// <summary>Dòng nhắc cố định giữa dưới màn hình (vd: "Hiding... [E] Leave"). null/rỗng = ẩn.</summary>
    public void SetHint(string text)
    {
        bool show = !string.IsNullOrEmpty(text);
        hintText.gameObject.SetActive(show);
        if (show) hintText.text = text;
    }

    /// <summary>Ô pin đèn pin (góc trái dưới). battery01: 0..1</summary>
    public void SetBattery(float battery01, bool on)
    {
        if (!batteryPanel.activeSelf) batteryPanel.SetActive(true);

        int pct = Mathf.CeilToInt(Mathf.Clamp01(battery01) * 100f);
        if (pct == lastBatteryPct && on == lastBatteryOn) return;
        lastBatteryPct = pct;
        lastBatteryOn = on;

        batteryFill.anchorMax = new Vector2(Mathf.Clamp01(battery01), 1f);
        batteryFillImage.color = pct <= 15 ? new Color(0.95f, 0.25f, 0.2f)
                               : pct <= 40 ? new Color(0.95f, 0.75f, 0.25f)
                               : new Color(0.55f, 0.9f, 0.45f);
        batteryText.text = $"[F] Flashlight {(on ? "ON" : "OFF")}  {pct}%";
        batteryText.color = on ? Color.white : new Color(1f, 1f, 1f, 0.6f);
    }

    // ================================================================ Dựng UI

    private void Build()
    {
        // Mượn font của UI có sẵn trong scene (đã có đủ ký tự), không có thì dùng font mặc định TMP
        TMP_Text existing = FindFirstObjectByType<TMP_Text>();
        font = existing != null ? existing.font : TMP_Settings.defaultFontAsset;

        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        gameObject.AddComponent<GraphicRaycaster>();

        // --- Thanh giãy (dưới giữa màn hình)
        strugglePanel = Panel(transform, "Struggle", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 180f), new Vector2(760f, 120f), new Color(0f, 0f, 0f, 0.55f));
        struggleText = Text(strugglePanel.transform, "Text", "", 30, new Vector2(0f, 0.45f), Vector2.one, Color.white);
        GameObject barBg = Panel(strugglePanel.transform, "Bar", new Vector2(0.05f, 0.18f), new Vector2(0.95f, 0.38f), Vector2.zero, Vector2.zero, new Color(1f, 1f, 1f, 0.15f));
        struggleFill = Panel(barBg.transform, "Fill", Vector2.zero, new Vector2(0f, 1f), Vector2.zero, Vector2.zero, new Color(0.95f, 0.75f, 0.3f, 1f)).GetComponent<RectTransform>();
        GameObject timerBg = Panel(strugglePanel.transform, "Timer", new Vector2(0.05f, 0.06f), new Vector2(0.95f, 0.12f), Vector2.zero, Vector2.zero, new Color(1f, 1f, 1f, 0.1f));
        struggleTimer = Panel(timerBg.transform, "Fill", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.9f, 0.2f, 0.15f, 1f)).GetComponent<RectTransform>();
        strugglePanel.SetActive(false);

        // --- Toast (trên giữa)
        GameObject toast = new GameObject("Toast", typeof(RectTransform));
        toast.transform.SetParent(transform, false);
        var trt = (RectTransform)toast.transform;
        trt.anchorMin = trt.anchorMax = new Vector2(0.5f, 1f);
        trt.pivot = new Vector2(0.5f, 1f);
        trt.anchoredPosition = new Vector2(0f, -120f);
        trt.sizeDelta = new Vector2(1200f, 80f);
        toastGroup = toast.AddComponent<CanvasGroup>();
        toastGroup.alpha = 0f;
        toastGroup.blocksRaycasts = false;
        toastText = Text(toast.transform, "Text", "", 34, Vector2.zero, Vector2.one, new Color(1f, 0.92f, 0.75f));

        // --- Dòng nhắc cố định (giữa dưới)
        hintText = Text(transform, "Hint", "", 30, new Vector2(0.3f, 0.12f), new Vector2(0.7f, 0.2f), new Color(1f, 1f, 1f, 0.85f));
        hintText.gameObject.SetActive(false);

        // --- Pin đèn pin (trái dưới, không đè thanh túi đồ bên phải)
        batteryPanel = Panel(transform, "Battery", Vector2.zero, Vector2.zero, new Vector2(230f, 70f), new Vector2(400f, 70f), new Color(0f, 0f, 0f, 0.45f));
        batteryText = Text(batteryPanel.transform, "Text", "", 24, new Vector2(0f, 0.42f), Vector2.one, Color.white);
        GameObject battBg = Panel(batteryPanel.transform, "Bar", new Vector2(0.05f, 0.15f), new Vector2(0.95f, 0.36f), Vector2.zero, Vector2.zero, new Color(1f, 1f, 1f, 0.15f));
        GameObject battFill = Panel(battBg.transform, "Fill", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.55f, 0.9f, 0.45f));
        batteryFill = battFill.GetComponent<RectTransform>();
        batteryFillImage = battFill.GetComponent<Image>();
        batteryPanel.SetActive(false);

        // --- Màn hình chết
        deathPanel = Panel(transform, "Death", Vector2.zero, Vector2.one, Vector2.zero, Vector2.zero, new Color(0.05f, 0f, 0f, 0.85f));
        Text(deathPanel.transform, "Title", "YOU DIED", 96, new Vector2(0f, 0.55f), new Vector2(1f, 0.75f), new Color(0.9f, 0.2f, 0.15f));
        deathCause = Text(deathPanel.transform, "Cause", "", 36, new Vector2(0.1f, 0.45f), new Vector2(0.9f, 0.55f), new Color(0.9f, 0.85f, 0.8f));
        Button(deathPanel.transform, "Restart", "Restart", new Vector2(0.5f, 0.32f), () => onRestart?.Invoke());
        Button(deathPanel.transform, "MainMenu", "Main Menu", new Vector2(0.5f, 0.22f), () => onMenu?.Invoke());
        deathPanel.SetActive(false);
    }

    private static GameObject Panel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
        Vector2 pos, Vector2 size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        if (size == Vector2.zero) // kéo giãn theo anchor
        {
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }
        go.GetComponent<Image>().color = color;
        return go;
    }

    private TextMeshProUGUI Text(Transform parent, string name, string text, float size,
        Vector2 anchorMin, Vector2 anchorMax, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        var t = go.AddComponent<TextMeshProUGUI>();
        if (font != null) t.font = font;
        t.text = text;
        t.fontSize = size;
        t.color = color;
        t.alignment = TextAlignmentOptions.Center;
        t.raycastTarget = false;
        return t;
    }

    private void Button(Transform parent, string name, string label, Vector2 anchor, Action onClick)
    {
        GameObject go = Panel(parent, name, anchor, anchor, Vector2.zero, new Vector2(360f, 80f), new Color(0.2f, 0.18f, 0.16f, 0.95f));
        var btn = go.AddComponent<Button>();
        ColorBlock cb = btn.colors;
        cb.highlightedColor = new Color(1.4f, 1.3f, 1.2f);
        btn.colors = cb;
        btn.onClick.AddListener(() => onClick());
        Text(go.transform, "Label", label, 36, Vector2.zero, Vector2.one, Color.white);
    }

    private static void EnsureEventSystem()
    {
        if (EventSystem.current != null || FindFirstObjectByType<EventSystem>() != null) return;
        new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
    }
}
