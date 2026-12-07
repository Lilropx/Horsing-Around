using System.Collections;
using UnityEngine;

/// <summary>
/// Vật dùng được khi đang cầm (búa, bàn chải...). PlayerInteract gọi Equip khi nhặt
/// (truyền camera để ngắm) và Unequip khi thả.
/// Có Animator (trigger "Attack") thì dùng animation, không có thì tự vung swingPivot bằng code.
/// </summary>
public class UsableItem : MonoBehaviour
{
    [Header("Setting")]
    public float useRange = 2f;
    [Tooltip("Layer trúng được. KHÔNG gồm HeldItem")]
    public LayerMask hitLayer;
    [SerializeField] private float cooldown = 0.4f;

    [Header("Vung (khi không có Animator)")]
    [Tooltip("Object con chứa model. Để trống = không vung")]
    [SerializeField] protected Transform swingPivot;
    [SerializeField] private Vector3 swingEuler = new Vector3(70f, 0f, 0f);
    [SerializeField] private float swingTime = 0.3f;
    [Tooltip("Phần trăm thời gian vung tới lúc trúng đích (0..1)")]
    [SerializeField, Range(0f, 1f)] private float impactPoint = 0.35f;

    protected Animator animator;

    /// <summary>Hướng ngắm (camera người chơi). Null khi không ai cầm.</summary>
    protected Transform Aim { get; private set; }
    public bool IsEquipped => Aim != null;

    private static readonly int AttackHash = Animator.StringToHash("Attack");
    private float nextUseTime;
    private Quaternion pivotRestRotation = Quaternion.identity;
    private Coroutine swingRoutine;

    protected virtual void Awake()
    {
        animator = GetComponentInChildren<Animator>();
        if (swingPivot != null) pivotRestRotation = swingPivot.localRotation;
    }

    /// <summary>Dòng hướng dẫn khi đang cầm (null = mặc định "Left Click - Use").</summary>
    public virtual string UseHint => null;

    public virtual void Equip(Transform aim) => Aim = aim;

    public virtual void Unequip()
    {
        Aim = null;
        if (swingRoutine != null)
        {
            StopCoroutine(swingRoutine);
            swingRoutine = null;
        }
        if (swingPivot != null) swingPivot.localRotation = pivotRestRotation;
    }

    /// <summary>Gọi 1 lần khi click chuột trái. Có cooldown.</summary>
    public virtual void Use()
    {
        if (Time.time < nextUseTime) return;
        nextUseTime = Time.time + cooldown;
        OnSwingStart();

        if (animator != null)
        {
            animator.SetTrigger(AttackHash);
            OnUse();
        }
        else if (swingPivot != null && swingTime > 0f)
        {
            swingRoutine = StartCoroutine(SwingRoutine()); // OnUse chạy lúc búa chạm đích
        }
        else
        {
            OnUse();
        }
    }

    /// <summary>Từ lúc bấm tới lúc chạm đích (giây) - 0 nếu đập ngay.</summary>
    public float ImpactDelay => animator == null && swingPivot != null ? swingTime * impactPoint : 0f;
    /// <summary>Cả cú vung dài bao lâu (giây).</summary>
    public float SwingDuration => animator == null && swingPivot != null ? swingTime : cooldown;
    protected Transform SwingPivot => swingPivot;

    /// <summary>Ngay khi bắt đầu vung (trước lúc chạm đích ImpactDelay giây).</summary>
    protected virtual void OnSwingStart() { }

    /// <summary>Hook cho lớp con (đập, đóng đinh...), chỉ chạy khi qua được cooldown.</summary>
    protected virtual void OnUse() { }

    /// <summary>Gọi mỗi frame khi đang giữ chuột trái (lau chùi, xịt...).</summary>
    public virtual void UseHeld() { }

    /// <summary>Raycast từ camera theo hướng nhìn.</summary>
    protected bool TryAim(out RaycastHit hit)
    {
        hit = default;
        return Aim != null
            && Physics.Raycast(Aim.position, Aim.forward, out hit, useRange, hitLayer, QueryTriggerInteraction.Collide);
    }

    private IEnumerator SwingRoutine()
    {
        float t = 0f;
        bool impacted = false;

        while (t < 1f)
        {
            t += Time.deltaTime / swingTime;

            // Vung nhanh tới điểm trúng rồi thu về chậm hơn
            float k = t < impactPoint
                ? Mathf.SmoothStep(0f, 1f, t / impactPoint)
                : 1f - Mathf.SmoothStep(0f, 1f, (t - impactPoint) / (1f - impactPoint));

            swingPivot.localRotation = pivotRestRotation * Quaternion.Euler(swingEuler * k);

            if (!impacted && t >= impactPoint)
            {
                impacted = true;
                if (IsEquipped) OnUse(); // bị thả giữa chừng thì không tính
            }
            yield return null;
        }

        swingPivot.localRotation = pivotRestRotation;
        swingRoutine = null;
    }
}
