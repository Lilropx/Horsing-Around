using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// Tường có thể đập vỡ.
///  - damageStages: các model hư hại tăng dần (vd. Wall_Damage0/1/2 từ Blender), đổi theo % máu.
///  - prefabChunks: mảnh vỡ cắt sẵn (Wall_Chunks, mỗi con 1 mảnh). Khi vỡ, mảnh được tách ra,
///    gắn BoxCollider + Rigidbody rồi bắn ra theo điểm đánh.
///  - Không có mảnh cắt sẵn thì tự cắt BoxCollider thành lưới khối hộp (cách cũ).
/// Mảnh vỡ tự thu nhỏ rồi biến mất sau chunkLifetime giây.
/// </summary>
[RequireComponent(typeof(BoxCollider))]
public class BreakableWall : MonoBehaviour, IDamageable
{
    [Header("Health")]
    [SerializeField, Min(1f)] private float maxHealth = 100f;
    [Tooltip("Tiền thưởng khi phá xong. 0 = không tính là nhiệm vụ")]
    [SerializeField] private int reward = 20;

    [Header("Model hư hại (tuỳ chọn)")]
    [Tooltip("Từ nhẹ tới nặng. Chỉ một cái bật tại một thời điểm, chia đều theo % máu đã mất")]
    [SerializeField] private GameObject[] damageStages;
    [Tooltip("Cha của các mảnh vỡ cắt sẵn (ẩn cho tới khi vỡ)")]
    [SerializeField] private Transform prefabChunks;

    [Header("Chunks (khi không có mảnh cắt sẵn)")]
    [Tooltip("Số mảnh theo trục X, Y, Z của BoxCollider (không gian local)")]
    [SerializeField] private Vector3Int grid = new Vector3Int(4, 3, 1);
    [Tooltip("Lấy material cho mảnh vỡ. Để trống sẽ lấy Renderer đầu tiên")]
    [SerializeField] private Renderer sourceRenderer;
    [SerializeField] private float chunkDensity = 400f;  // kg/m3
    [SerializeField] private float explosionForce = 6f;  // m/s
    [SerializeField] private float explosionRadius = 2.5f;
    [SerializeField] private string debrisLayerName = "Debris";

    [Header("Cleanup")]
    [SerializeField] private float chunkLifetime = 8f;
    [SerializeField] private float shrinkTime = 1.5f;

    [Header("Khi vỡ")]
    [Tooltip("Bật các object này khi tường vỡ (vd: WallSlot phía sau)")]
    [SerializeField] private GameObject[] activateOnBreak;

    public UnityEvent onHit;    // âm thanh / bụi
    public UnityEvent onBroken;

    public float Health01 => Mathf.Clamp01(health / maxHealth);
    public float Health => health;
    public float MaxHealth => maxHealth;
    public bool IsBroken => broken;

    private float health;
    private bool broken;
    private Vector3 lastHitDir;
    private int stage = -1;

    private BoxCollider box;
    private Renderer[] renderers;
    private Collider[] colliders;
    private int debrisLayer;
    private readonly List<Transform> chunks = new List<Transform>();

    private void Awake()
    {
        health = maxHealth;
        box = GetComponent<BoxCollider>();
        if (prefabChunks != null) prefabChunks.gameObject.SetActive(false);
        renderers = GetComponentsInChildren<Renderer>(); // không gồm mảnh cắt sẵn (đang ẩn)
        colliders = GetComponentsInChildren<Collider>();
        debrisLayer = LayerMask.NameToLayer(debrisLayerName);

        if (sourceRenderer == null && renderers.Length > 0)
            sourceRenderer = renderers[0];
        UpdateStage();
    }

    private void Start()
    {
        if (reward > 0) RenovationManager.RegisterTask(reward);
        TaskTell.Add(gameObject, TaskTell.Kind.Crumbs, () => !IsBroken); // vụn vữa rơi từ tường nứt
    }

    public void TakeDamage(float amount, Vector3 point, Vector3 direction)
    {
        if (broken) return;

        health -= amount;
        lastHitDir = direction;
        PlayerSfx.Play(PlayerSfx.WallHit, point, 0.9f, 18f);
        onHit.Invoke();
        UpdateStage();

        if (health <= 0f) Break(point);
    }

    private void UpdateStage()
    {
        if (damageStages == null || damageStages.Length == 0) return;
        int n = damageStages.Length;
        int s = Mathf.Clamp(Mathf.FloorToInt((1f - Health01) * n), 0, n - 1);
        if (s == stage) return;
        stage = s;
        for (int i = 0; i < n; i++)
        {
            if (damageStages[i] != null) damageStages[i].SetActive(i == s);
        }
    }

    private void Break(Vector3 hitPoint)
    {
        broken = true;
        PlayerSfx.Play(PlayerSfx.WallBreak, hitPoint, 1f, 25f, 0.05f);

        if (prefabChunks != null && prefabChunks.childCount > 0) ReleasePrefabChunks(hitPoint);
        else SpawnChunks(hitPoint);

        // Ẩn tường nguyên vẹn nhưng giữ object sống để chạy dọn dẹp
        // Ẩn MỌI renderer còn lại dưới tường (kể cả mức hư hại vừa bật sau Awake - trước đây sót Wall_Damage2 đứng nguyên)
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) r.enabled = false;
        if (damageStages != null) foreach (GameObject s in damageStages) if (s != null) s.SetActive(false);
        foreach (Collider c in GetComponentsInChildren<Collider>(true)) c.enabled = false;

        for (int i = 0; i < activateOnBreak.Length; i++)
        {
            GameObject go = activateOnBreak[i];
            if (go == null) continue;

            // Tường sẽ bị Destroy sau khi dọn mảnh vỡ -> tách object con ra để không bị xoá theo
            if (go.transform.IsChildOf(transform))
                go.transform.SetParent(transform.parent, true);

            go.SetActive(true);
        }

        if (reward > 0) RenovationManager.CompleteTask(reward);
        onBroken.Invoke();

        StartCoroutine(CleanupRoutine());
    }

    private void ReleasePrefabChunks(Vector3 hitPoint)
    {
        prefabChunks.gameObject.SetActive(true);
        var list = new List<Transform>();
        foreach (Transform c in prefabChunks) list.Add(c);

        // Hướng đổ: theo hướng cú đập (vào phía sau tường), không có thì theo mặt sau tường
        Vector3 push = lastHitDir.sqrMagnitude > 0.01f ? lastHitDir : transform.forward;
        push.y = 0f;
        push = push.sqrMagnitude > 0.01f ? push.normalized : transform.forward;

        Collider player = null;
        PlayerMotor motor = FindFirstObjectByType<PlayerMotor>();
        if (motor != null) player = motor.GetComponent<CharacterController>();

        var cols = new List<Collider>();
        foreach (Transform t in list)
        {
            t.SetParent(null, true); // không bị ẩn / xoá theo tường
            if (debrisLayer != -1) t.gameObject.layer = debrisLayer;

            Bounds lb = t.TryGetComponent(out MeshFilter mf) && mf.sharedMesh != null
                ? mf.sharedMesh.bounds : new Bounds(Vector3.zero, Vector3.one * 0.2f);
            var col = t.gameObject.AddComponent<BoxCollider>();
            col.center = lb.center;
            col.size = Vector3.Max(lb.size * 0.85f, Vector3.one * 0.03f); // nhỏ hơn mesh chút: mảnh cạnh nhau không kẹt vào nhau
            cols.Add(col);
            if (player != null) Physics.IgnoreCollision(col, player); // mảnh vỡ không chặn đường người chơi

            Vector3 s = t.lossyScale;
            float volume = Mathf.Abs(lb.size.x * s.x * lb.size.y * s.y * lb.size.z * s.z);
            Rigidbody rb = t.gameObject.AddComponent<Rigidbody>();
            rb.mass = Mathf.Max(0.05f, volume * chunkDensity);
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;

            // Gần điểm đập thì văng mạnh, xa thì chỉ đổ sập xuống
            Vector3 center = t.TransformPoint(lb.center);
            float near = 1f - Mathf.Clamp01(Vector3.Distance(center, hitPoint) / explosionRadius);
            Vector3 v = push * (explosionForce * (0.35f + near) * Random.Range(0.7f, 1.2f))
                        + (center - hitPoint).normalized * near * 1.5f + Vector3.up * Random.Range(0.3f, 1.5f);
            rb.linearVelocity = v;
            rb.angularVelocity = Random.insideUnitSphere * 6f;

            chunks.Add(t);
        }

        // Các mảnh xuất phát chồng lên nhau: bỏ va chạm giữa chúng để không kẹt thành bức tường mới
        for (int i = 0; i < cols.Count; i++)
            for (int j = i + 1; j < cols.Count; j++)
                Physics.IgnoreCollision(cols[i], cols[j]);
    }

    private void SpawnChunks(Vector3 hitPoint)
    {
        Material mat = sourceRenderer != null ? sourceRenderer.sharedMaterial : null;

        int gx = Mathf.Max(1, grid.x);
        int gy = Mathf.Max(1, grid.y);
        int gz = Mathf.Max(1, grid.z);

        Vector3 size = box.size;
        Vector3 cell = new Vector3(size.x / gx, size.y / gy, size.z / gz);
        Vector3 origin = box.center - size * 0.5f + cell * 0.5f;

        Vector3 lossy = transform.lossyScale;
        Vector3 worldCell = Vector3.Scale(
            cell, new Vector3(Mathf.Abs(lossy.x), Mathf.Abs(lossy.y), Mathf.Abs(lossy.z)));

        float volume = worldCell.x * worldCell.y * worldCell.z;
        float mass = Mathf.Max(0.05f, volume * chunkDensity);

        for (int x = 0; x < gx; x++)
            for (int y = 0; y < gy; y++)
                for (int z = 0; z < gz; z++)
                {
                    Vector3 local = origin + new Vector3(x * cell.x, y * cell.y, z * cell.z);

                    GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    go.name = name + "_Chunk";

                    Transform t = go.transform;
                    t.SetPositionAndRotation(transform.TransformPoint(local), transform.rotation);
                    t.localScale = worldCell; // không có parent nên localScale = scale thế giới

                    if (debrisLayer != -1) go.layer = debrisLayer;
                    if (mat != null) go.GetComponent<MeshRenderer>().sharedMaterial = mat;

                    Rigidbody rb = go.AddComponent<Rigidbody>();
                    rb.mass = mass;
                    rb.AddExplosionForce(explosionForce, hitPoint, explosionRadius, 0.2f, ForceMode.VelocityChange);
                    rb.AddTorque(Random.insideUnitSphere * 2f, ForceMode.VelocityChange);

                    chunks.Add(t);
                }
    }

    private IEnumerator CleanupRoutine()
    {
        yield return new WaitForSeconds(chunkLifetime);

        Vector3[] startScale = new Vector3[chunks.Count];
        for (int i = 0; i < chunks.Count; i++)
            startScale[i] = chunks[i] != null ? chunks[i].localScale : Vector3.zero;

        float t = 0f;
        while (t < shrinkTime)
        {
            t += Time.deltaTime;
            float k = 1f - Mathf.Clamp01(t / shrinkTime);

            for (int i = 0; i < chunks.Count; i++)
            {
                if (chunks[i] != null) chunks[i].localScale = startScale[i] * k;
            }
            yield return null;
        }

        for (int i = 0; i < chunks.Count; i++)
        {
            if (chunks[i] != null) Destroy(chunks[i].gameObject);
        }

        Destroy(gameObject);
    }
}
