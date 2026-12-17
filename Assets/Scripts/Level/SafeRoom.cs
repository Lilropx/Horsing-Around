using Unity.AI.Navigation;
using UnityEngine;

/// <summary>
/// Sảnh vào (StartRoom) là PHÒNG AN TOÀN:
///  - Quái không vào được: NavMeshModifierVolume "Not Walkable" phủ trong phòng (quái chỉ tới được ngưỡng cửa).
///  - Quái không giết / bắt được người chơi đang ở trong phòng (MonsterBase.KillPlayer, mèo nhào bột, Shade săn).
///  - Shade không tính đứng trong tối khi ở đây; đang săn mà người chơi chạy vào thì nó tan biến.
///  - Có đèn dầu riêng luôn sáng (không thuộc PowerSystem, không bị phá / vỡ).
///  - Sanity hồi dần khi đứng trong phòng.
/// Đặt 1 cái trong scene (cùng LevelGenerator).
/// </summary>
public class SafeRoom : MonoBehaviour
{
    public static SafeRoom Instance { get; private set; }

    [SerializeField] private LevelGenerator levelGenerator;
    [Tooltip("Thu hẹp vùng an toàn so với tường (m) để quái đứng ở cửa vẫn không tính là trong phòng")]
    [SerializeField] private float inset = 0.3f;
    [SerializeField] private float sanityRegenPerSecond = 2f;

    [Header("Đèn an toàn")]
    [SerializeField] private Color lampColor = new Color(1f, 0.72f, 0.42f);
    [SerializeField] private float lampIntensity = 1.6f;
    [SerializeField] private float lampRange = 9f;

    public RoomModule Room { get; private set; }

    private Bounds bounds;
    private SanitySystem sanity;
    private Transform player;

    /// <summary>Điểm có nằm trong phòng an toàn không.</summary>
    public static bool Contains(Vector3 position)
    {
        SafeRoom s = Instance;
        if (s == null || s.Room == null) return false;
        Vector3 p = position;
        p.y = s.bounds.center.y;
        return s.bounds.Contains(p);
    }

    private void Awake() => Instance = this;

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void OnEnable()
    {
        if (levelGenerator == null) levelGenerator = FindFirstObjectByType<LevelGenerator>();
        if (levelGenerator != null) levelGenerator.Populate += Setup;
    }

    private void OnDisable()
    {
        if (levelGenerator != null) levelGenerator.Populate -= Setup;
    }

    private void Setup(LevelGenerator gen)
    {
        Room = gen.StartRoom;
        if (Room == null) return;

        bounds = Room.GetWorldBounds();
        bounds.Expand(new Vector3(-(RoomGrid.WallThickness + inset) * 2f, 0f, -(RoomGrid.WallThickness + inset) * 2f));

        // Đèn dầu luôn sáng
        var lampGo = new GameObject("SafeLamp");
        lampGo.transform.SetParent(Room.transform, false);
        lampGo.transform.localPosition = new Vector3(0f, 2.3f, 0f);
        var l = lampGo.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = lampColor;
        l.intensity = lampIntensity;
        l.range = lampRange;
        l.shadows = LightShadows.Soft;
        lampGo.AddComponent<SafeLight>().Occluders = 1; // tường chắn: không "chiếu sáng" sang phòng bên
        lamp = l;
        lampSafe = lampGo.GetComponent<SafeLight>();
        IsExtinguished = false;
        flickerUntil = 0f;
    }

    // ================================================================ Hết giờ ca làm (HouseClock): đèn dầu cũng tắt

    private Light lamp;
    private SafeLight lampSafe;
    private float flickerUntil;

    /// <summary>Đèn dầu sảnh đã tắt (hết giờ): sảnh không còn hồi sanity, Shade săn vào được.</summary>
    public bool IsExtinguished { get; private set; }

    public void FlickerLamp(float duration) => flickerUntil = Time.time + duration;

    public void Extinguish()
    {
        IsExtinguished = true;
        flickerUntil = 0f;
        if (lamp != null) lamp.enabled = false;
        if (lampSafe != null) lampSafe.enabled = false;
    }

    private void Update()
    {
        if (Room == null) return;
        if (lamp != null && !IsExtinguished)
            lamp.intensity = Time.time < flickerUntil ? lampIntensity * (Random.value < 0.45f ? 0.05f : Random.Range(0.4f, 1f)) : lampIntensity;
        if (IsExtinguished) return;
        if (player == null)
        {
            PlayerMotor m = FindFirstObjectByType<PlayerMotor>();
            if (m == null) return;
            player = m.transform;
            sanity = m.GetComponent<SanitySystem>();
        }
        if (sanity != null && sanityRegenPerSecond > 0f && Contains(player.position))
            sanity.Restore(sanityRegenPerSecond * Time.deltaTime);
    }

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        if (Room == null) return;
        Gizmos.color = new Color(0.3f, 1f, 0.4f, 0.25f);
        Gizmos.DrawCube(bounds.center, bounds.size);
    }
#endif
}
