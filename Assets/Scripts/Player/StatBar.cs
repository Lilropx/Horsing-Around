using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Chỉ số dạng SỐ LỚN + icon (HP, Stamina, Sanity...):  [+] 100/100
/// - Số đếm dần về giá trị mới (không nhảy cục)
/// - Nảy nhẹ + loé màu khi giá trị thay đổi
/// - Nhấp nháy màu cảnh báo khi thấp
/// - Thanh fill / thanh trễ / tự ẩn khi đầy: vẫn hỗ trợ (tuỳ chọn) cho UI cũ
/// API không đổi: SetValue(current, max).
/// </summary>
public class StatBar : MonoBehaviour
{
    [Header("Số (kiểu chính)")]
    [Tooltip("Text hiện \"100/100\" (số max nhỏ hơn, nằm cao hơn)")]
    [SerializeField] private TMP_Text valueText;
    [SerializeField] private Graphic icon;
    [Tooltip("Object nảy lên khi giá trị đổi. Để trống = chính object này")]
    [SerializeField] private RectTransform punchTarget;
    [SerializeField, Range(20f, 100f)] private float maxSizePercent = 45f;

    [Header("Màu")]
    [SerializeField] private Color normalColor = new Color(0.45f, 1f, 0.55f);
    [SerializeField] private Color lowColor = new Color(1f, 0.25f, 0.2f);
    [SerializeField] private Color gainFlashColor = Color.white;
    [SerializeField] private Color lossFlashColor = new Color(1f, 0.35f, 0.3f);
    [Tooltip("Dưới mức này (0..1) thì chuyển màu cảnh báo và nhấp nháy")]
    [SerializeField, Range(0f, 1f)] private float lowThreshold = 0.25f;
    [SerializeField] private float lowBlinkSpeed = 5f;

    [Header("Hiệu ứng")]
    [Tooltip("Tốc độ số đếm về giá trị mới")]
    [SerializeField] private float countSpeed = 10f;
    [SerializeField] private float punchScale = 1.15f;
    [SerializeField] private float punchTime = 0.18f;
    [SerializeField] private float flashTime = 0.25f;

    [Header("Thanh (tuỳ chọn)")]
    [SerializeField] private Image fill;
    [SerializeField] private Slider slider;
    [SerializeField] private float fillSpeed = 12f;
    [SerializeField] private Image trailFill;
    [SerializeField] private float trailDelay = 0.4f;
    [SerializeField] private float trailSpeed = 0.6f; // tỷ lệ mỗi giây

    [Header("Text dạng cũ \"cur/max\" (tuỳ chọn)")]
    [SerializeField] private TMP_Text label;

    [Header("Tự ẩn khi đầy (tuỳ chọn)")]
    [SerializeField] private bool hideWhenFull;
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private float hideDelay = 1.5f;
    [SerializeField] private float fadeSpeed = 4f;

    private float current = 1f, max = 1f;
    private float shownValue = 1f;     // số đang hiển thị (đếm dần)
    private float target = 1f;         // tỷ lệ 0..1
    private float shownFill = 1f;
    private float trailShown = 1f;
    private float trailTimer;
    private float idleTimer;
    private float punchTimer;
    private float flashTimer;
    private Color flashColor;
    private bool hasValue;

    private int lastShownInt = int.MinValue, lastMaxInt = int.MinValue;
    private int lastLabelCur = int.MinValue, lastLabelMax = int.MinValue;
    private string valueFormat;
    private Color lastColor;
    private Vector3 baseScale = Vector3.one;

    private void Awake()
    {
        if (punchTarget == null) punchTarget = transform as RectTransform;
        if (punchTarget != null) baseScale = punchTarget.localScale;

        // "{0}<size=45%><voffset=0.9em>/{1}</voffset></size>" -> số max nhỏ, nằm cao (kiểu chỉ số mũ)
        valueFormat = "{0}<size=" + Mathf.RoundToInt(maxSizePercent) + "%><voffset=0.9em>/{1}</voffset></size>";

        if (slider != null)
        {
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.wholeNumbers = false;
        }

        if (hideWhenFull)
        {
            if (canvasGroup == null) TryGetComponent(out canvasGroup);
            if (canvasGroup != null) canvasGroup.alpha = 0f;
        }

        ApplyColor(normalColor, true);
        SetFront(shownFill);
        if (trailFill != null) trailFill.fillAmount = trailShown;
    }

    /// <summary>Cập nhật giá trị. Gọi mỗi khi chỉ số thay đổi.</summary>
    public void SetValue(float newCurrent, float newMax)
    {
        newMax = Mathf.Max(0.0001f, newMax);
        float newTarget = Mathf.Clamp01(newCurrent / newMax);

        if (!hasValue)
        {
            // Lần đầu: hiện ngay, không hiệu ứng
            hasValue = true;
            shownValue = newCurrent;
            shownFill = trailShown = newTarget;
        }
        else
        {
            int before = Mathf.CeilToInt(current), after = Mathf.CeilToInt(newCurrent);
            if (after != before)
            {
                // Bỏ qua thay đổi nhỏ liên tục (stamina hồi từng chút) để không nảy liên tục
                float delta = Mathf.Abs(newCurrent - current) / newMax;
                if (delta >= 0.05f || after < before && delta >= 0.02f)
                {
                    punchTimer = punchTime;
                    flashTimer = flashTime;
                    flashColor = after < before ? lossFlashColor : gainFlashColor;
                }
            }
            if (newTarget < target) trailTimer = trailDelay;
        }

        current = newCurrent;
        max = newMax;
        target = newTarget;

        if (label != null)
        {
            int c = Mathf.CeilToInt(current), m = Mathf.CeilToInt(max);
            if (c != lastLabelCur || m != lastLabelMax)
            {
                lastLabelCur = c;
                lastLabelMax = m;
                label.SetText("{0:0}/{1:0}", c, m);
            }
        }
    }

    private void Update()
    {
        float dt = Time.unscaledDeltaTime;

        // ---- Số đếm dần ----
        shownValue = Mathf.Lerp(shownValue, current, 1f - Mathf.Exp(-countSpeed * dt));
        if (Mathf.Abs(shownValue - current) < 0.5f) shownValue = current;
        WriteValue();

        // ---- Màu: bình thường / thấp (nhấp nháy) / loé khi đổi ----
        Color baseColor = normalColor;
        if (target <= lowThreshold && target < 0.999f)
        {
            float blink = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * lowBlinkSpeed * Mathf.PI);
            baseColor = Color.Lerp(lowColor, lowColor * 0.55f, blink);
            baseColor.a = 1f;
        }

        if (flashTimer > 0f)
        {
            flashTimer -= dt;
            baseColor = Color.Lerp(baseColor, flashColor, Mathf.Clamp01(flashTimer / flashTime));
        }
        ApplyColor(baseColor, false);

        // ---- Nảy ----
        if (punchTarget != null)
        {
            if (punchTimer > 0f)
            {
                punchTimer -= dt;
                float k = Mathf.Clamp01(punchTimer / punchTime);
                punchTarget.localScale = baseScale * Mathf.Lerp(1f, punchScale, Mathf.Sin(k * Mathf.PI * 0.5f));
            }
            else if (punchTarget.localScale != baseScale)
            {
                punchTarget.localScale = baseScale;
            }
        }

        // ---- Thanh fill (tuỳ chọn) ----
        if (fill != null || slider != null)
        {
            shownFill = Mathf.Lerp(shownFill, target, 1f - Mathf.Exp(-fillSpeed * dt));
            if (Mathf.Abs(shownFill - target) < 0.0005f) shownFill = target;
            SetFront(shownFill);
        }

        if (trailFill != null)
        {
            if (target >= trailShown) trailShown = target;
            else if (trailTimer > 0f) trailTimer -= dt;
            else trailShown = Mathf.MoveTowards(trailShown, target, trailSpeed * dt);
            trailFill.fillAmount = trailShown;
        }

        // ---- Tự ẩn khi đầy ----
        if (hideWhenFull && canvasGroup != null)
        {
            if (target < 0.999f) idleTimer = hideDelay;
            else idleTimer -= dt;

            float targetAlpha = idleTimer > 0f ? 1f : 0f;
            canvasGroup.alpha = Mathf.MoveTowards(canvasGroup.alpha, targetAlpha, fadeSpeed * dt);
        }
    }

    // Chỉ ghi text khi số nguyên thay đổi -> không tạo rác, không rebuild mesh mỗi frame
    private void WriteValue()
    {
        if (valueText == null) return;

        int shown = Mathf.CeilToInt(shownValue);
        int m = Mathf.CeilToInt(max);
        if (shown == lastShownInt && m == lastMaxInt) return;

        lastShownInt = shown;
        lastMaxInt = m;
        valueText.SetText(valueFormat, shown, m);
    }

    private void ApplyColor(Color c, bool force)
    {
        if (!force && c == lastColor) return;
        lastColor = c;

        if (valueText != null) valueText.color = c;
        if (icon != null) icon.color = c;
    }

    private void SetFront(float value)
    {
        if (fill != null) fill.fillAmount = value;
        if (slider != null) slider.value = value;
    }
}
