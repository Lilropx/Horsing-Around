using System;
using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// Các coroutine tween cho UI, chạy theo thời gian THẬT (unscaled) để vẫn chạy khi game dừng (timeScale = 0).
/// Dùng: StartCoroutine(UIAnim.Fade(group, 0f, 1f, 0.4f));
/// </summary>
public static class UIAnim
{
    // ================================================================ Easing

    public static float OutCubic(float t) => 1f - Mathf.Pow(1f - t, 3f);
    public static float InCubic(float t) => t * t * t;

    public static float OutBack(float t)
    {
        const float c1 = 1.70158f, c3 = c1 + 1f;
        return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
    }

    public static float OutBounce(float t)
    {
        const float n = 7.5625f, d = 2.75f;
        if (t < 1f / d) return n * t * t;
        if (t < 2f / d) return n * (t -= 1.5f / d) * t + 0.75f;
        if (t < 2.5f / d) return n * (t -= 2.25f / d) * t + 0.9375f;
        return n * (t -= 2.625f / d) * t + 0.984375f;
    }

    // ================================================================ Tween cơ bản

    /// <summary>Chạy hàm step(k) với k 0..1 (đã qua easing) trong 'duration' giây.</summary>
    public static IEnumerator Tween(float duration, Func<float, float> ease, Action<float> step)
    {
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(t / Mathf.Max(0.0001f, duration));
            step(ease != null ? ease(k) : k);
            yield return null;
        }
        step(ease != null ? ease(1f) : 1f);
    }

    public static IEnumerator Wait(float seconds)
    {
        float t = 0f;
        while (t < seconds)
        {
            t += Time.unscaledDeltaTime;
            yield return null;
        }
    }

    public static IEnumerator Fade(CanvasGroup g, float from, float to, float duration) =>
        Tween(duration, OutCubic, k => { if (g != null) g.alpha = Mathf.LerpUnclamped(from, to, k); });

    public static IEnumerator Scale(Transform t, Vector3 from, Vector3 to, float duration, Func<float, float> ease) =>
        Tween(duration, ease, k => { if (t != null) t.localScale = Vector3.LerpUnclamped(from, to, k); });

    public static IEnumerator Move(RectTransform rt, Vector2 from, Vector2 to, float duration, Func<float, float> ease) =>
        Tween(duration, ease, k => { if (rt != null) rt.anchoredPosition = Vector2.LerpUnclamped(from, to, k); });

    /// <summary>Đếm số tăng dần trong ô chữ. format nhận số nguyên, vd: v => $"${v}".</summary>
    public static IEnumerator CountUp(TMP_Text label, int from, int to, float duration, Func<int, string> format, Action onTick = null)
    {
        int last = int.MinValue;
        yield return Tween(duration, OutCubic, k =>
        {
            int v = Mathf.RoundToInt(Mathf.Lerp(from, to, k));
            if (v == last) return;
            last = v;
            if (label != null) label.text = format(v);
            onTick?.Invoke();
        });
    }

    /// <summary>Hiện chữ từng ký tự một.</summary>
    public static IEnumerator Typewriter(TMP_Text label, string text, float charsPerSecond)
    {
        if (label == null) yield break;
        label.text = text;
        label.maxVisibleCharacters = 0;
        float shown = 0f;
        while (shown < text.Length)
        {
            shown += charsPerSecond * Time.unscaledDeltaTime;
            label.maxVisibleCharacters = Mathf.Min(text.Length, Mathf.FloorToInt(shown));
            yield return null;
        }
        label.maxVisibleCharacters = 99999;
    }

    /// <summary>Rung một RectTransform quanh vị trí hiện tại rồi trả về chỗ cũ.</summary>
    public static IEnumerator Shake(RectTransform rt, float strength, float duration)
    {
        if (rt == null) yield break;
        Vector2 basePos = rt.anchoredPosition;
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime;
            float k = 1f - t / duration;
            rt.anchoredPosition = basePos + UnityEngine.Random.insideUnitCircle * strength * k;
            yield return null;
        }
        rt.anchoredPosition = basePos;
    }
}
