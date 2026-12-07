using System;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Điểm đóng đinh đã đánh dấu. Mỗi nhát búa (HammerTool) đóng đinh sâu thêm một nấc.
/// Cần một Collider nhỏ ở layer nằm trong hitLayer của búa.
/// WallSlot sẽ bật/tắt object này khi tấm tường được đặt vào.
/// </summary>
public class NailPoint : MonoBehaviour
{
    [SerializeField, Min(1)] private int hitsRequired = 4;

    [Header("Visual")]
    [SerializeField] private Transform nailVisual;          // cây đinh
    [SerializeField] private Vector3 driveAxis = Vector3.forward; // hướng đinh lún vào (local của nailVisual cha)
    [SerializeField] private float driveDistance = 0.04f;   // tổng quãng lún khi xong
    [SerializeField] private GameObject marker;             // dấu đánh dấu, ẩn khi đã đóng xong

    [Header("Events")]
    public UnityEvent onHit;       // âm thanh "cốp"
    public UnityEvent onCompleted;

    public event Action<NailPoint> Driven;

    public bool IsDriven { get; private set; }
    public int Hits => hits;

    private int hits;
    private Vector3 startLocalPos;
    private bool initialized;

    private void Awake() => Init();

    private void Init()
    {
        if (initialized) return;
        initialized = true;
        if (nailVisual != null) startLocalPos = nailVisual.localPosition;
    }

    public void Hit()
    {
        if (IsDriven) return;
        Init();

        hits++;
        PlayerSfx.Play(PlayerSfx.Nail, transform.position, 0.8f, 14f);
        UpdateVisual();
        onHit.Invoke();

        if (hits >= hitsRequired) Complete();
    }

    private void UpdateVisual()
    {
        if (nailVisual == null) return;

        float progress = (float)hits / hitsRequired;
        nailVisual.localPosition = startLocalPos + driveAxis.normalized * (driveDistance * progress);
    }

    private void Complete()
    {
        IsDriven = true;
        PlayerSfx.Play(PlayerSfx.NailDone, transform.position, 0.6f, 10f, 0.02f);

        if (marker != null) marker.SetActive(false);
        if (TryGetComponent(out Collider col)) col.enabled = false; // không bị đóng thêm

        onCompleted.Invoke();
        Driven?.Invoke(this);
    }
}