using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

/// <summary>
/// Gắn lên Player. Quái gọi Restrain() để trói/giữ người chơi (Baker Cat nhào bột, Bóng dưới sàn...).
/// Người chơi bấm liên tục phím giãy (mặc định Space) để thoát trước khi hết giờ.
/// Co-op sau này: người chơi khác gọi Rescue() để cứu.
/// </summary>
public class PlayerRestraint : MonoBehaviour
{
    [SerializeField] private Key struggleKey = Key.Space;
    [Tooltip("Tiến độ giãy tụt dần mỗi giây khi không bấm (0..1)")]
    [SerializeField] private float progressDecay = 0.15f;

    public UnityEvent onRestrained;
    public UnityEvent onEscaped;
    public UnityEvent onStruggle; // mỗi lần bấm giãy (âm thanh, rung camera...)

    public bool IsRestrained { get; private set; }
    public float Progress { get; private set; }

    private InputManager input;
    private PlayerHealth health;

    private string message;
    private float duration;      // <= 0: không giới hạn thời gian
    private float elapsed;
    private float perPress;
    private float damagePerSecond;
    private Action escapedCallback;
    private Action failedCallback;

    private void Awake()
    {
        input = GetComponent<InputManager>();
        health = GetComponent<PlayerHealth>();
    }

    /// <param name="msg">Dòng chữ hiện trên thanh giãy</param>
    /// <param name="time">Thời gian để thoát. Hết giờ -> onFailed. 0 = không giới hạn</param>
    /// <param name="pressesToEscape">Số lần bấm cần để thoát (khi không bị tụt)</param>
    /// <param name="dps">Máu bị rút mỗi giây khi đang bị trói</param>
    public bool Restrain(string msg, float time, int pressesToEscape, float dps, Action onEscapedCb, Action onFailedCb)
    {
        if (IsRestrained || (health != null && health.IsDead)) return false;

        IsRestrained = true;
        message = msg;
        duration = time;
        elapsed = 0f;
        Progress = 0f;
        perPress = 1f / Mathf.Max(1, pressesToEscape);
        damagePerSecond = dps;
        escapedCallback = onEscapedCb;
        failedCallback = onFailedCb;

        if (input != null) input.enabled = false; // không đi, không nhìn quanh được

        onRestrained.Invoke();
        UpdateUI();
        return true;
    }

    /// <summary>Người chơi khác cứu (co-op) hoặc quái tự thả.</summary>
    public void Rescue()
    {
        if (!IsRestrained) return;
        Action cb = escapedCallback;
        Release();
        onEscaped.Invoke();
        cb?.Invoke();
    }

    /// <summary>Thả ngay không gọi callback (vd: người chơi đã chết).</summary>
    public void ForceRelease()
    {
        if (IsRestrained) Release();
    }

    private void Update()
    {
        if (!IsRestrained) return;

        if (health != null && health.IsDead)
        {
            Release();
            return;
        }

        float dt = Time.deltaTime;
        elapsed += dt;

        Keyboard kb = Keyboard.current;
        if (kb != null && !ChatSystem.Typing && kb[struggleKey].wasPressedThisFrame)
        {
            Progress += perPress;
            onStruggle.Invoke();
        }
        else
        {
            Progress = Mathf.Max(0f, Progress - progressDecay * dt);
        }

        if (damagePerSecond > 0f && health != null) health.Damage(damagePerSecond * dt);

        if (Progress >= 1f)
        {
            Rescue();
            return;
        }

        if (duration > 0f && elapsed >= duration)
        {
            Action cb = failedCallback;
            Release();
            cb?.Invoke();
            return;
        }

        UpdateUI();
    }

    private void Release()
    {
        IsRestrained = false;
        escapedCallback = null;
        failedCallback = null;
        if (input != null && (health == null || !health.IsDead)) input.enabled = true;
        ScreenOverlay.Instance.HideStruggle();
    }

    private void UpdateUI()
    {
        float timeLeft = duration > 0f ? 1f - elapsed / duration : 1f;
        ScreenOverlay.Instance.ShowStruggle($"{message}\nMash [{struggleKey}] to struggle!", Progress, timeLeft);
    }
}
