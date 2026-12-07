using System;
using UnityEngine;

/// <summary>
/// Tấm ván đóng bít cửa sổ. Đập búa (IDamageable) vài lần để cạy: ván xô lệch dần rồi bung ra,
/// rơi xuống sàn (vật lý) và tự biến mất sau vài giây. Layer Hitable để búa đánh trúng.
/// </summary>
public class WindowBoard : MonoBehaviour, IDamageable
{
    [SerializeField] private int hitsToPry = 3;
    [SerializeField] private float lifetimeAfterFall = 8f;

    public bool Removed { get; private set; }
    public event Action Pried;

    private int hits;

    public void TakeDamage(float amount, Vector3 point, Vector3 direction)
    {
        if (Removed) return;
        hits++;
        PlayerSfx.Play(PlayerSfx.BoardHit, point, 0.9f, 14f, 0.15f);

        if (hits < hitsToPry)
        {
            // Lỏng dần: xoay lệch quanh một đầu đinh + bật ra một chút
            float side = (hits % 2 == 0) ? 1f : -1f;
            transform.Rotate(0f, 0f, side * 6f, Space.Self);
            transform.position -= transform.forward * 0.012f;
            return;
        }

        Removed = true;
        PlayerSfx.Play(PlayerSfx.BoardOff, transform.position, 0.9f, 14f);
        transform.SetParent(null, true);
        int debris = LayerMask.NameToLayer("Debris");
        if (debris >= 0) foreach (Transform t in GetComponentsInChildren<Transform>()) t.gameObject.layer = debris;
        Rigidbody rb = gameObject.AddComponent<Rigidbody>();
        rb.mass = 2f;
        rb.AddForce(-transform.forward * 1.5f + Vector3.up * 0.5f, ForceMode.VelocityChange);
        rb.AddTorque(UnityEngine.Random.insideUnitSphere * 3f, ForceMode.VelocityChange);
        Destroy(gameObject, lifetimeAfterFall);
        Pried?.Invoke();
    }
}
