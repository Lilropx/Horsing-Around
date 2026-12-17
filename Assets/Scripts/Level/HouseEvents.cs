using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Sự kiện ngẫu nhiên giữa ca làm (host / chơi đơn) - phá thế đứng yên một chỗ, buộc người chơi phản ứng.
/// Lịch: không có trong FirstDelay giây đầu, sau đó cứ mỗi khoảng 'interval' (180 -> 120 giây theo độ khó) bốc thử một sự kiện
/// (xác suất 55% -> 90%). Không chạy khi đồng hồ ca làm đã hết giờ (đèn đang tắt dần / tối hẳn) hoặc trong màn hướng dẫn.
/// Mọi sự kiện báo trước bằng âm thanh / ánh sáng, không hiện chữ.
///
/// Sự kiện hiện có:
///  1. Cầu dao nhảy: cả nhà chập chờn + tiếng điện rè ~2 giây, rồi "cạch" mất điện cả nhà
///     (LightingDirector tự mở nhiệm vụ "Reset the fuse box"; Shade đếm bóng tối trong lúc đó).
/// Thêm sự kiện mới: viết 1 hàm bool TryXxx() (true = đã chạy) và thêm vào danh sách trong Roll().
/// </summary>
public class HouseEvents : MonoBehaviour
{
    public static HouseEvents Instance { get; private set; }

    private const float FirstDelay = 120f;
    private const float TripWarn = 2f;

    private LevelGenerator level;
    private float timer;
    private System.Random rng;

    /// <summary>Sự kiện vừa chạy (debug / kiểm thử).</summary>
    public string LastEvent { get; private set; } = "-";
    public float NextIn => timer;

    private static bool Authority => !NetSession.IsClientOnly;

    public static void Begin(LevelGenerator gen, GameObject host)
    {
        if (gen == null || host == null) return;
        if (Instance == null) Instance = host.AddComponent<HouseEvents>();
        Instance.Setup(gen);
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Setup(LevelGenerator gen)
    {
        level = gen;
        rng = new System.Random(gen.Seed ^ 0x3E7E);
        timer = FirstDelay + (float)rng.NextDouble() * 30f;
        LastEvent = "-";
        StopAllCoroutines();
    }

    private float Difficulty => level != null ? level.Difficulty : 0.3f;

    private void Update()
    {
        if (!Authority || level == null) return;
        HouseClock clock = HouseClock.Instance;
        if (clock == null || !clock.Ticking || clock.Current != HouseClock.Phase.Running) return;
        if (TutorialDirector.Instance != null) return;

        timer -= Time.deltaTime;
        if (timer > 0f) return;

        float d = Difficulty;
        timer = Mathf.Lerp(180f, 120f, d) * Mathf.Lerp(0.8f, 1.2f, (float)rng.NextDouble());
        if (clock.Remaining < 45f) return; // sắp hết giờ: để đồng hồ tự lo
        if (rng.NextDouble() > Mathf.Lerp(0.55f, 0.9f, d)) return;
        Roll();
    }

    /// <summary>Bốc một sự kiện chạy được (thứ tự ngẫu nhiên).</summary>
    public void Roll()
    {
        var events = new List<System.Func<bool>> { TryBreakerTrip };
        for (int i = events.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); (events[i], events[j]) = (events[j], events[i]); }
        foreach (System.Func<bool> e in events) if (e()) return;
    }

    // ================================================================ 1. Cầu dao nhảy

    public bool TryBreakerTrip()
    {
        PowerSystem power = PowerSystem.Instance;
        if (power == null || !power.PowerOn) return false; // đang mất điện sẵn
        StartCoroutine(BreakerTripRoutine());
        return true;
    }

    private IEnumerator BreakerTripRoutine()
    {
        LastEvent = "BreakerTrip";
        Debug.Log("[HouseEvents] Cầu dao sắp nhảy", this);

        // Báo trước: mọi đèn còn sáng chập chờn + tiếng điện rè ở từng phòng (đèn chập chờn tự đồng bộ sang client)
        foreach (FlickerLight f in FlickerLight.All.ToArray())
            if (f != null && f.isActiveAndEnabled && !SafeRoom.Contains(f.transform.position)) f.Flicker(TripWarn * Random.Range(0.8f, 1.1f));
        foreach (RoomModule r in level.Rooms)
            if (r != null && PowerSystem.Instance.IsRoomLit(r))
                NetSfx.Shared("Lights/Buzz", "Buzz", r.GetWorldBounds().center + Vector3.up, 0.5f, 16f, 0.12f);

        yield return new WaitForSeconds(TripWarn);

        PowerSystem power = PowerSystem.Instance;
        HouseClock clock = HouseClock.Instance;
        if (power == null || !power.PowerOn || clock == null || clock.Current != HouseClock.Phase.Running) yield break;

        // "Cạch" ở cầu dao + tiếng máy tắt nghe khắp nhà
        FuseBox fuse = FindFirstObjectByType<FuseBox>();
        Vector3 at = fuse != null ? fuse.transform.position : level.StartRoom.transform.position;
        NetSfx.Shared(PlayerSfx.FuseLever, null, at, 1f, 30f, 0.05f);
        NetSfx.Shared("Lights/Pop", "Pop", at + Vector3.up, 0.8f, 40f, 0.05f, 0.3f);
        NoiseSystem.Emit(at, 12f, NoiseType.Impact, gameObject);
        power.TripBreaker();
        Debug.Log("[HouseEvents] Cầu dao nhảy: mất điện cả nhà", this);
    }
}
