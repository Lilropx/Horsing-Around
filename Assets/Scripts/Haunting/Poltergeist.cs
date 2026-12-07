using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// "Con ma" đơn giản không cần model/NavMesh: định kỳ hù người chơi bằng cách
/// làm đèn chập chờn hoặc làm đồ vật rung rồi bay về phía người chơi.
/// Ma càng nổi giận (cải tạo càng nhiều) thì hù càng dồn dập.
/// </summary>
public class Poltergeist : MonoBehaviour
{
    [Header("Target")]
    [SerializeField] private Transform target; // kéo Player vào

    [Header("Timing")]
    [SerializeField] private Vector2 intervalRange = new Vector2(10f, 25f);
    [SerializeField, Range(0.1f, 1f)] private float minIntervalScale = 0.35f; // khi tiến độ = 100%

    [Header("Haunt")]
    [SerializeField] private float radius = 8f;
    [SerializeField, Range(0f, 1f)] private float flickerChance = 0.5f;
    [SerializeField] private float sanityDamage = 8f;

    [Header("Throw")]
    [SerializeField] private LayerMask throwableMask; // layer của đồ vật (Interactable). KHÔNG gồm HeldItem
    [SerializeField] private float warnTime = 1f;     // thời gian rung báo trước
    [SerializeField] private float launchSpeed = 6f;

    public UnityEvent onHaunt; // nối âm thanh thì thầm, tiếng cười...

    private static readonly WaitForFixedUpdate WaitFixed = new WaitForFixedUpdate();

    private readonly Collider[] buffer = new Collider[32];
    private SanitySystem sanity;
    private float timer;

    private float Anger =>
        RenovationManager.Instance != null ? RenovationManager.Instance.Progress : 0f;

    private void Start()
    {
        if (target != null) sanity = target.GetComponent<SanitySystem>();
        ResetTimer();
    }

    private void Update()
    {
        if (target == null) return;

        timer -= Time.deltaTime;
        if (timer > 0f) return;

        Haunt();
        ResetTimer();
    }

    private void ResetTimer()
    {
        float scale = Mathf.Lerp(1f, minIntervalScale, Anger);
        timer = Random.Range(intervalRange.x, intervalRange.y) * scale;
    }

    private void Haunt()
    {
        // Ưu tiên 1 kiểu, không làm được (không có đèn / đồ vật gần) thì thử kiểu còn lại
        bool acted = Random.value < flickerChance
            ? FlickerNearby() || ThrowNearby()
            : ThrowNearby() || FlickerNearby();

        // Không có gì xảy ra thì không trừ sanity (người chơi không thấy gì mà vẫn mất sanity là vô lý)
        if (!acted) return;

        onHaunt.Invoke();
        if (sanity != null) sanity.Damage(sanityDamage);
    }

    private bool FlickerNearby()
    {
        bool any = false;
        float r2 = radius * radius;
        for (int i = 0; i < FlickerLight.All.Count; i++)
        {
            FlickerLight l = FlickerLight.All[i];
            if ((l.transform.position - target.position).sqrMagnitude <= r2)
            {
                l.Flicker();
                any = true;
            }
        }
        return any;
    }

    private bool ThrowNearby()
    {
        int count = Physics.OverlapSphereNonAlloc(
            target.position, radius, buffer, throwableMask, QueryTriggerInteraction.Ignore);

        if (count == 0) return false;

        int start = Random.Range(0, count);
        for (int n = 0; n < count; n++)
        {
            Rigidbody rb = buffer[(start + n) % count].attachedRigidbody;

            // Bỏ qua vật đang được cầm (kinematic) hoặc không có Rigidbody
            if (rb == null || rb.isKinematic) continue;

            StartCoroutine(ShakeThenLaunch(rb));
            return true;
        }
        return false;
    }

    private IEnumerator ShakeThenLaunch(Rigidbody rb)
    {
        // Báo trước bằng cách rung để người chơi kịp phản ứng
        float t = 0f;
        while (t < warnTime)
        {
            if (rb == null || rb.isKinematic) yield break; // bị nhặt giữa chừng
            rb.AddForce(Random.insideUnitSphere * 0.4f, ForceMode.VelocityChange);
            t += Time.fixedDeltaTime;
            yield return WaitFixed;
        }

        if (rb == null || rb.isKinematic) yield break;

        Vector3 aim = target.position + Vector3.up * 0.5f + Random.insideUnitSphere * 0.5f;
        Vector3 dir = (aim - rb.position).normalized;
        rb.AddForce(dir * launchSpeed, ForceMode.VelocityChange);
    }
}