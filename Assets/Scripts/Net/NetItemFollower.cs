using UnityEngine;

/// <summary>
/// (Client, online) Đồ nằm tự do do HOST mô phỏng vật lý: ở client đồ là kinematic và trượt mượt tới tư thế host gửi.
/// Vừa thả / ném từ tay mình thì cho tự rơi ở máy mình tới khi tư thế đầu tiên của host về (đỡ khựng).
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class NetItemFollower : MonoBehaviour
{
    private Rigidbody rb;
    private Vector3 targetPos;
    private Quaternion targetRot;
    private bool hasTarget;
    private float localSimUntil;

    public bool Suspended { get; set; } // đang trong tay ai đó

    private void Awake() => rb = GetComponent<Rigidbody>();

    /// <summary>Vừa thả từ tay mình: tự rơi cục bộ tối đa vài giây chờ host.</summary>
    public void BeginLocalSim(float seconds = 2f)
    {
        hasTarget = false;
        localSimUntil = Time.time + seconds;
    }

    public void SetTarget(Vector3 pos, Quaternion rot, bool snap)
    {
        targetPos = pos;
        targetRot = rot;
        hasTarget = true;
        localSimUntil = 0f;
        if (snap) Place(pos, rot);
    }

    private void Place(Vector3 pos, Quaternion rot)
    {
        if (rb != null && !rb.isKinematic)
        {
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.isKinematic = true;
        }
        if (rb != null)
        {
            rb.interpolation = RigidbodyInterpolation.None;
            rb.position = pos;
            rb.rotation = rot;
        }
        transform.SetPositionAndRotation(pos, rot);
    }

    private void LateUpdate()
    {
        if (Suspended || rb == null) return;
        if (!hasTarget)
        {
            // Đang tự rơi cục bộ, hết giờ chờ thì đứng yên ở chỗ đang có
            if (Time.time >= localSimUntil && !rb.isKinematic)
            {
                targetPos = transform.position;
                targetRot = transform.rotation;
                hasTarget = true;
                Place(targetPos, targetRot);
            }
            return;
        }
        float k = 1f - Mathf.Exp(-Time.deltaTime * 14f);
        Place(Vector3.Lerp(transform.position, targetPos, k), Quaternion.Slerp(transform.rotation, targetRot, k));
    }
}
