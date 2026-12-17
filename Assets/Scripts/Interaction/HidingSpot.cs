using System.Collections;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Chỗ trốn (tủ quần áo). Nhấn E để chui vào; PlayerHiding lo phần còn lại.
/// Quy ước prefab: lưng tủ ở +Z (sát tường), cửa ở -Z.
///   hidePoint: chân người chơi khi đứng trong tủ
///   exitPoint: chỗ đứng khi bước ra (trước cửa tủ)
/// </summary>
public class HidingSpot : Interactable
{
    [SerializeField] private Transform hidePoint;
    [SerializeField] private Transform exitPoint;

    [Header("Cửa (tuỳ chọn)")]
    [SerializeField] private Transform[] doors = new Transform[0];
    [Tooltip("Góc mở của từng cửa quanh trục Y (cùng thứ tự với doors)")]
    [SerializeField] private float[] doorOpenAngles = new float[0];
    [SerializeField] private float doorSwingTime = 0.35f;

    public UnityEvent onDoor; // tiếng cót két

    public bool Occupied { get; set; }

    public Vector3 HidePosition => hidePoint != null ? hidePoint.position : transform.position;
    public Vector3 ExitPosition => exitPoint != null ? exitPoint.position : transform.position - transform.forward;
    /// <summary>Người chơi trong tủ nhìn ra ngoài (về phía cửa, -Z).</summary>
    public Quaternion FacingRotation => Quaternion.LookRotation(Vector3.ProjectOnPlane(-transform.forward, Vector3.up), Vector3.up);

    private Quaternion[] closedRot;
    private Coroutine doorRoutine;

    private void Awake()
    {
        closedRot = new Quaternion[doors.Length];
        for (int i = 0; i < doors.Length; i++)
            if (doors[i] != null) closedRot[i] = doors[i].localRotation;
    }

    public override string OnLook() => Occupied ? string.Empty : "Hide";

    protected override void Interact()
    {
        if (Occupied) return;
        PlayerHiding hiding = PlayerHiding.Local;
        if (hiding == null)
        {
            Debug.LogWarning("[HidingSpot] Player chưa có component PlayerHiding.", this);
            return;
        }
        hiding.Enter(this);
    }

    /// <summary>Mở cửa ra rồi đóng lại (khi chui vào / bước ra).</summary>
    public void PlayDoor()
    {
        onDoor.Invoke();
        if (doors.Length == 0) return;
        if (doorRoutine != null) StopCoroutine(doorRoutine);
        doorRoutine = StartCoroutine(DoorRoutine());
    }

    private IEnumerator DoorRoutine()
    {
        float t = 0f;
        float total = doorSwingTime * 2f;
        while (t < total)
        {
            t += Time.deltaTime;
            float k = t < doorSwingTime ? t / doorSwingTime : 1f - (t - doorSwingTime) / doorSwingTime;
            k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(k));
            SetDoors(k);
            yield return null;
        }
        SetDoors(0f);
        doorRoutine = null;
    }

    /// <summary>Cửa tủ rung bần bật (bị cào từ bên ngoài / bị giật). strength 0..1.</summary>
    public void Rattle(float strength)
    {
        if (doors.Length == 0 || doorRoutine != null) return;
        doorRoutine = StartCoroutine(RattleRoutine(Mathf.Clamp01(strength)));
    }

    private IEnumerator RattleRoutine(float strength)
    {
        float t = 0f, total = 0.35f + 0.25f * strength;
        while (t < total)
        {
            t += Time.deltaTime;
            SetDoors(Random.Range(0f, 0.06f * strength) * (1f - t / total));
            yield return null;
        }
        SetDoors(0f);
        doorRoutine = null;
    }

    private void SetDoors(float k)
    {
        for (int i = 0; i < doors.Length; i++)
        {
            if (doors[i] == null) continue;
            float angle = i < doorOpenAngles.Length ? doorOpenAngles[i] : 90f;
            doors[i].localRotation = closedRot[i] * Quaternion.Euler(0f, angle * k, 0f);
        }
    }
}
