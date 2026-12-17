using UnityEngine;

/// <summary>
/// Tiếng động do NGƯỜI CHƠI CỦA MÁY NÀY gây ra mà không đi kèm sự kiện mạng nào (nhảy, đáp đất, nhặt / ném đồ,
/// bật đèn pin, công tắc, cầu dao, chui tủ, lau sàn, đinh gỉ...): phát ở máy mình VÀ gửi cho mọi máy khác
/// phát lại đúng chỗ, đúng âm lượng / tầm nghe.
///
/// Quy tắc để không phát đôi:
///  - Chỉ máy của người gây ra tiếng mới gửi. Host đang xử lý yêu cầu của client (NetWorld.HandlingRequest) hoặc
///    máy đang phát lại sự kiện từ host (NetWorld.Replaying) thì im - tiếng đó đã / sẽ tới qua tin Sfx của người gây ra.
///  - Tiếng gắn với sự kiện đã đồng bộ sẵn (đóng đinh, gỡ ván, đập tường, việc vặt ApplyState, cửa, ngăn kéo,
///    quái) giữ nguyên PlayerSfx / AudioLibrary: chúng đã tự phát ở mọi máy.
/// </summary>
public static class NetSfx
{
    /// <summary>Tiếng trong thư viện PlayerSfx (thư mục trống -> âm tổng hợp hợp loại).</summary>
    public static AudioSource Player(string folder, Vector3 position, float volume = 1f, float maxDistance = 16f, float pitchJitter = 0.08f) =>
        Shared(folder, null, position, volume, maxDistance, pitchJitter, 1f);

    /// <summary>Tiếng từ thư mục bất kỳ; 'proc' = tên âm tổng hợp dự phòng (ProceduralAudio: Creak, Knock, Pop, Slam, Drip, Buzz, Crunch, Hiss, Engine).</summary>
    public static AudioSource Shared(string folder, string proc, Vector3 position, float volume = 1f, float maxDistance = 20f,
        float pitchJitter = 0.08f, float spatial = 1f)
    {
        if (NetWorld.Replaying || NetWorld.HandlingRequest) return null;
        AudioSource src = PlayLocal(folder, proc, position, volume, maxDistance, pitchJitter, spatial);
        NetWorld.SendSfx(folder, proc, position, volume, maxDistance, pitchJitter, spatial);
        return src;
    }

    /// <summary>Chỉ gửi cho máy khác (máy mình phát kiểu riêng, vd. tiếng ăn 2D ngay tai mình).</summary>
    public static void Others(string folder, string proc, Vector3 position, float volume = 1f, float maxDistance = 20f, float pitchJitter = 0.08f)
    {
        if (NetWorld.Replaying || NetWorld.HandlingRequest) return;
        NetWorld.SendSfx(folder, proc, position, volume, maxDistance, pitchJitter, 1f);
    }

    /// <summary>Số tiếng nhận từ máy khác + tiếng gần nhất (debug / kiểm thử online).</summary>
    public static int NetReceived { get; private set; }
    public static string LastNetFolder { get; private set; }

    /// <summary>NetWorld gọi khi nhận tin Sfx.</summary>
    public static void FromNet(string folder, string proc, Vector3 position, float volume, float maxDistance, float pitchJitter, float spatial)
    {
        NetReceived++;
        LastNetFolder = folder;
        PlayLocal(folder, proc, position, volume, maxDistance, pitchJitter, spatial);
    }

    /// <summary>Phát ở máy này (cả khi nhận từ mạng).</summary>
    public static AudioSource PlayLocal(string folder, string proc, Vector3 position, float volume, float maxDistance, float pitchJitter, float spatial)
    {
        if (string.IsNullOrEmpty(folder)) return null;
        if (string.IsNullOrEmpty(proc))
        {
            AudioSource s = PlayerSfx.Play(folder, position, volume, maxDistance, pitchJitter);
            if (s != null) s.spatialBlend = spatial;
            return s;
        }
        return AudioLibrary.PlayAt(folder, position, volume, maxDistance, () => Proc(proc), pitchJitter, spatial);
    }

    private static AudioClip Proc(string name) => name switch
    {
        "Creak" => ProceduralAudio.Creak(),
        "Knock" => ProceduralAudio.Knock(),
        "Pop" => ProceduralAudio.Pop(),
        "Slam" => ProceduralAudio.Slam(),
        "Drip" => ProceduralAudio.Drip(),
        "Buzz" => ProceduralAudio.Buzz(),
        "Crunch" => ProceduralAudio.Crunch(),
        "Hiss" => ProceduralAudio.Hiss(),
        "Engine" => ProceduralAudio.Growl(0.45f),
        _ => ProceduralAudio.Knock(),
    };
}
