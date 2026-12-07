using UnityEngine;

/// <summary>
/// Báo hiệu quái ĐANG Ở GẦN trước khi người chơi thấy nó:
///  - Âm thanh riêng của quái (thở, gầm gừ, kêu...) phát 3D theo nhịp ngẫu nhiên khi người chơi trong tầm nghe.
///    File: Assets/Resources/Audio/Monsters/&lt;tên prefab&gt;/Presence/ (vd. Monsters/BakerCat/Presence). Trống -> tiếng gầm tổng hợp.
///  - Đèn trong bán kính quanh quái chập chờn; chập chờn nhiều thì bóng đèn có thể vỡ (FlickerLight).
/// Không chạy khi quái đang ngủ (MonsterAnchor) hoặc AI bị tắt. MonsterDirector tự gắn khi thả quái.
/// </summary>
[DisallowMultipleComponent]
public class MonsterPresence : MonoBehaviour
{
    [Header("Âm thanh")]
    [SerializeField] private float hearRange = 18f;
    [SerializeField] private Vector2 soundInterval = new Vector2(4f, 9f);
    [SerializeField, Range(0f, 1f)] private float volume = 0.85f;
    [Tooltip("Cao độ tiếng gầm thay thế (khi chưa có file)")]
    [SerializeField] private float fallbackPitch = 1f;
    [Tooltip("Đang đe doạ (ThreatLevel cao) thì kêu dày hơn bấy nhiêu lần")]
    [SerializeField] private float threatSoundBoost = 2f;

    [Header("Đèn")]
    [SerializeField] private float flickerRadius = 6f;
    [SerializeField] private float flickerCheckInterval = 0.6f;
    [Tooltip("Xác suất mỗi đèn trong bán kính chập chờn ở mỗi lần kiểm tra")]
    [SerializeField, Range(0f, 1f)] private float flickerChance = 0.35f;
    [SerializeField] private Vector2 flickerDuration = new Vector2(0.4f, 1.3f);

    private MonsterBase monster;
    private AudioSource source;
    private Transform player;

    // Bóng quái ở client (online): không có MonsterBase, đọc trạng thái từ NetMonsterProxy
    private System.Func<bool> proxyActive;
    private System.Func<float> proxyThreat;

    public void ConfigureProxy(string monsterName, System.Func<bool> active, System.Func<float> threat)
    {
        folder = "Monsters/" + monsterName + "/Presence";
        proxyActive = active;
        proxyThreat = threat;
    }
    private float soundTimer;
    private float flickerTimer;
    private string folder;

    [Tooltip("Chỉ báo hiệu khi quái đang đe doạ (dùng cho Shade: lúc ngủ nó vô hình, không có chỗ đứng thật)")]
    [SerializeField] private bool onlyWhenThreatening;

    public void Setup(float pitch, bool threatOnly)
    {
        fallbackPitch = pitch;
        onlyWhenThreatening = threatOnly;
    }

    private void Awake()
    {
        monster = GetComponent<MonsterBase>();
        folder = "Monsters/" + name.Replace("(Clone)", "").Trim() + "/Presence";
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 1.5f;
        source.maxDistance = hearRange;
        source.dopplerLevel = 0f;
        soundTimer = Random.Range(soundInterval.x, soundInterval.y);
    }

    private void Update()
    {
        if (proxyActive != null) { if (!proxyActive()) return; }
        else if (monster == null || !monster.enabled) return; // đang ngủ / bị đóng băng
        if (player == null)
        {
            PlayerMotor m = FindFirstObjectByType<PlayerMotor>();
            if (m == null) return;
            player = m.transform;
        }

        float dt = Time.deltaTime;
        float dist = Vector3.Distance(player.position, transform.position);
        float threat = proxyThreat != null ? proxyThreat() : monster.ThreatLevel;
        if (onlyWhenThreatening && threat <= 0f) return;

        // Âm thanh
        soundTimer -= dt * (1f + threat * threatSoundBoost);
        if (soundTimer <= 0f)
        {
            soundTimer = Random.Range(soundInterval.x, soundInterval.y);
            if (dist <= hearRange && !source.isPlaying)
            {
                float p = fallbackPitch;
                source.clip = AudioLibrary.Pick(folder, () => ProceduralAudio.Growl(p));
                source.pitch = Random.Range(0.92f, 1.08f);
                source.volume = volume;
                source.Play();
            }
        }

        // Đèn chập chờn quanh quái
        flickerTimer -= dt;
        if (flickerTimer > 0f) return;
        flickerTimer = flickerCheckInterval;
        float r2 = flickerRadius * flickerRadius;
        float chance = flickerChance * (1f + threat);
        for (int i = 0; i < FlickerLight.All.Count; i++)
        {
            FlickerLight f = FlickerLight.All[i];
            if (f == null || (f.transform.position - transform.position).sqrMagnitude > r2) continue;
            if (Random.value < chance) f.Flicker(Random.Range(flickerDuration.x, flickerDuration.y));
        }
    }
}
