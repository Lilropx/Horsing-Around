using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Người chơi bị thương (không chết) thì CHẢY MÁU một lúc: để lại vệt máu nhỏ giọt trên sàn theo đường đi.
/// Vệt máu (Drops, có thời gian) là thứ cá mập dưới sàn (FloorShark) đánh hơi và lần theo.
/// Càng mất nhiều máu thì chảy càng lâu. PlayerHealth tự gắn component này.
/// </summary>
[RequireComponent(typeof(PlayerHealth))]
public class BloodTrail : MonoBehaviour
{
    public struct Drop
    {
        public Vector3 position;
        public float time;
        /// <summary>NGO client id của người chảy máu (chơi đơn = 0).</summary>
        public ulong owner;
    }

    /// <summary>Các giọt máu theo thứ tự thời gian (cũ -> mới).</summary>
    public static readonly List<Drop> Drops = new List<Drop>();
    public static BloodTrail Local { get; private set; }

    [SerializeField] private float baseBleedTime = 12f;
    [SerializeField] private float bleedPerDamage = 0.6f;
    [SerializeField] private float maxBleedTime = 45f;
    [SerializeField] private float dropSpacing = 0.7f;
    [Tooltip("Đứng yên vẫn nhỏ giọt mỗi bấy nhiêu giây")]
    [SerializeField] private float idleDripInterval = 2f;
    [SerializeField] private float dropLifetime = 60f;

    public bool IsBleeding => Time.time < bleedUntil;
    public float BleedRemaining => Mathf.Max(0f, bleedUntil - Time.time);

    private PlayerHealth health;
    private float lastHealth;
    private float bleedUntil;
    private Vector3 lastDropPos;
    private float lastDropTime;
    private bool warned;
    private static Material bloodMat;
    private static Mesh cube;

    private void Awake()
    {
        health = GetComponent<PlayerHealth>();
        Drops.Clear();
        Local = this;
    }

    private void OnEnable()
    {
        if (health == null) health = GetComponent<PlayerHealth>();
        lastHealth = health.Current;
        health.onDamaged.AddListener(OnDamaged);
    }

    private void OnDisable()
    {
        if (health != null) health.onDamaged.RemoveListener(OnDamaged);
    }

    private void OnDestroy()
    {
        if (Local == this) Local = null;
    }

    private void OnDamaged()
    {
        float amount = Mathf.Max(0f, lastHealth - health.Current);
        lastHealth = health.Current;
        if (health.Current <= 0f || amount <= 0f) return; // chết rồi thì thôi

        float now = Time.time;
        bleedUntil = Mathf.Min(Mathf.Max(bleedUntil, now) + baseBleedTime + amount * bleedPerDamage, now + maxBleedTime);
        AddDrop(true);
        if (!warned)
        {
            warned = true;
            ScreenOverlay.Instance.Toast("You're bleeding... something under the floor can smell it.", 4f);
        }
    }

    private void Update()
    {
        if (health != null && health.Current > lastHealth) lastHealth = health.Current; // được hồi máu

        // Dọn giọt cũ
        float now = Time.time;
        while (Drops.Count > 0 && now - Drops[0].time > dropLifetime) Drops.RemoveAt(0);

        if (!IsBleeding || health == null || health.IsDead) return;
        Vector3 p = transform.position;
        Vector3 d = p - lastDropPos;
        d.y = 0f;
        if (d.magnitude >= dropSpacing || now - lastDropTime >= idleDripInterval) AddDrop(false);
    }

    private void AddDrop(bool big)
    {
        Vector3 origin = transform.position + Vector3.up * 0.5f;
        Vector3 floor = transform.position;
        if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 3f, 1, QueryTriggerInteraction.Ignore)) floor = hit.point;

        lastDropPos = transform.position;
        lastDropTime = Time.time;
        ulong me = NetWorld.LocalClientId;
        Drops.Add(new Drop { position = floor, time = Time.time, owner = me });
        SpawnDecal(floor, big, dropLifetime);
        NetWorld.ShareBlood(floor, big); // online: báo host (quái đánh hơi) + người khác thấy vệt máu
    }

    /// <summary>Giọt máu của người chơi ở máy khác (online): vẽ vệt máu; host thêm vào vệt để quái đánh hơi.</summary>
    public static void AddRemoteDrop(Vector3 floor, bool big, ulong owner, bool addToTrail)
    {
        if (addToTrail) Drops.Add(new Drop { position = floor, time = Time.time, owner = owner });
        SpawnDecal(floor, big, 60f);
    }

    private static void SpawnDecal(Vector3 floor, bool big, float lifetime)
    {
        if (bloodMat == null)
        {
            bloodMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = "BloodDrop" };
            bloodMat.SetColor("_BaseColor", new Color(0.32f, 0.01f, 0.01f));
            bloodMat.SetFloat("_Smoothness", 0.85f); // ướt
        }
        if (cube == null)
        {
            GameObject tmp = GameObject.CreatePrimitive(PrimitiveType.Cube);
            cube = tmp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(tmp);
        }

        var root = new GameObject("BloodDrop").transform;
        root.position = floor;
        int n = big ? 5 : Random.Range(1, 3);
        for (int i = 0; i < n; i++)
        {
            var go = new GameObject("Drop");
            go.transform.SetParent(root, false);
            float s = big ? Random.Range(0.06f, 0.16f) : Random.Range(0.03f, 0.07f);
            go.transform.localPosition = new Vector3(Random.Range(-0.15f, 0.15f), 0.003f + i * 0.0005f, Random.Range(-0.15f, 0.15f));
            go.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 180f), 0f);
            go.transform.localScale = new Vector3(s, 0.002f, s * Random.Range(0.7f, 1.4f));
            go.AddComponent<MeshFilter>().sharedMesh = cube;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = bloodMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        Destroy(root.gameObject, lifetime);
    }
}
