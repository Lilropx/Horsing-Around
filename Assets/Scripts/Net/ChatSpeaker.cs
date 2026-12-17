using TMPro;
using UnityEngine;

/// <summary>
/// "Miệng" chat của một người chơi (ChatSystem tự gắn lên NetPlayerAvatar, hoặc lên người chơi khi chơi đơn):
///  - Bong bóng chữ trên đầu (luôn quay về camera, mờ dần khi hết thời gian, xa quá 25 m thì ẩn).
///  - Giọng đọc: giọng Windows (chữ không dấu) hoặc giọng líu lo (tiếng Việt có dấu / máy không có giọng đọc),
///    phát 3D từ đầu ngựa, qua bộ lọc bộ đàm (VoiceFx) cho ra chất "robot".
///  - Speaking / Level: NetPlayerAvatar dùng để cho model há miệng theo tiếng.
/// </summary>
[DisallowMultipleComponent]
public class ChatSpeaker : MonoBehaviour
{
    private const float BubbleRange = 25f;

    private AudioSource source;
    private VoiceFx fx;
    private TextMeshPro bubble;
    private Transform anchor;       // điểm trên đầu (nhãn tên) - bong bóng nằm trên nó
    private float bubbleUntil, bubbleShownAt;
    private int sayToken;
    private bool own;

    public bool Speaking => source != null && source.isPlaying;
    /// <summary>Độ to tiếng đang nói 0..1 (sau bộ lọc).</summary>
    public float Level => Speaking && fx != null ? Mathf.Max(fx.Level, 0.15f) : 0f;
    public string CurrentText => bubble != null && bubble.gameObject.activeSelf ? bubble.text : null;

    /// <summary>Điểm neo bong bóng (vd. nhãn tên trên đầu). Null = trên gốc 2,2 m.</summary>
    public void SetAnchor(Transform t) => anchor = t;

    private void EnsureParts()
    {
        if (source != null) return;
        var mouth = new GameObject("ChatMouth");
        mouth.transform.SetParent(transform, false);
        mouth.transform.localPosition = Vector3.up * 1.6f;
        source = mouth.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 1f;
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 2f;
        source.maxDistance = 28f;
        source.dopplerLevel = 0f;
        fx = mouth.AddComponent<VoiceFx>(); // sau AudioSource: lọc tiếng đang phát
        fx.mode = 0; // giọng đã xử lý robot sẵn (RobotVoice): VoiceFx chỉ còn cân âm lượng + đo độ to cho miệng

        var go = new GameObject("ChatBubble");
        go.transform.SetParent(transform, false);
        bubble = go.AddComponent<TextMeshPro>();
        bubble.font = ChatSystem.ChatFont; // VT323: chữ terminal, đủ dấu tiếng Việt
        bubble.fontSize = 1.25f; // ngang nhãn tên trên đầu ngựa (1.3)
        bubble.alignment = TextAlignmentOptions.Bottom;
        bubble.textWrappingMode = TextWrappingModes.Normal;
        bubble.rectTransform.sizeDelta = new Vector2(1.9f, 1.2f);
        bubble.rectTransform.pivot = new Vector2(0.5f, 0f);
        bubble.color = ChatSystem.TextColor;
        bubble.outlineWidth = 0.15f;
        bubble.outlineColor = new Color32(0, 0, 0, 255);
        bubble.richText = true;
        go.SetActive(false);
    }

    /// <summary>Nói câu này. ownLocal = người chơi của chính máy này (không hiện bong bóng, nghe giọng mình nhỏ hơn, 2D).</summary>
    public void Say(string text, int seed, bool ownLocal)
    {
        EnsureParts();
        own = ownLocal;

        if (!own)
        {
            bubble.text = "<mark=#000000C8 padding=\"0.12,0.12,0.04,0.04\">" + text + "</mark>";
            bubble.gameObject.SetActive(true);
            bubbleShownAt = Time.time;
            bubbleUntil = Time.time + 2.5f + text.Length * 0.07f;
        }

        source.spatialBlend = own ? 0f : 1f;
        source.volume = own ? 0.55f : 1f;
        int token = ++sayToken;
        ChatVoice.Make(text, seed, clip =>
        {
            if (this == null || token != sayToken || clip == null) return; // đã có câu mới hơn
            source.Stop();
            source.clip = clip;
            source.pitch = RobotVoice.PitchFor(seed);
            source.Play();
            bubbleUntil = Mathf.Max(bubbleUntil, Time.time + clip.length / source.pitch + 1.5f);
        });
    }

    private void LateUpdate()
    {
        if (bubble == null || !bubble.gameObject.activeSelf) return;
        if (Time.time > bubbleUntil) { bubble.gameObject.SetActive(false); return; }

        Vector3 top = anchor != null ? anchor.position + Vector3.up * 0.15f : transform.position + Vector3.up * 2.2f;
        bubble.transform.position = top;
        Camera cam = Camera.main;
        if (cam == null) return;
        Vector3 d = top - cam.transform.position;
        bubble.transform.rotation = Quaternion.LookRotation(d);
        float fadeIn = Mathf.Clamp01((Time.time - bubbleShownAt) / 0.15f);
        float fadeOut = Mathf.Clamp01((bubbleUntil - Time.time) / 0.6f);
        bubble.alpha = d.magnitude > BubbleRange ? 0f : Mathf.Min(fadeIn, fadeOut);
        bubble.transform.localScale = Vector3.one * Mathf.Lerp(0.85f, 1f, fadeIn);
    }

    /// <summary>Ẩn ngay (chết, rời trận).</summary>
    public void Silence()
    {
        sayToken++;
        if (source != null) source.Stop();
        if (bubble != null) bubble.gameObject.SetActive(false);
    }
}

/// <summary>Chọn giọng cho một câu chat (xem ChatSpeaker).</summary>
public static class ChatVoice
{
    /// <summary>Tạo clip cho câu này rồi gọi done (có thể ngay lập tức hoặc sau ~0.3-1 giây với giọng Windows).</summary>
    public static void Make(string text, int seed, System.Action<AudioClip> done)
    {
        if (BabbleVoice.HasVietnamese(text) || !WindowsTts.Available)
        {
            done(RobotVoice.Apply(BabbleVoice.Make(text, seed), seed, 0.6f)); // líu lo: robot nhẹ hơn
            return;
        }
        int s = Mathf.Abs(seed);
        int voice = s % 7;               // tiến trình tự lấy theo số giọng có trên máy
        int rate = s / 7 % 3;            // 0..2: hơi nhanh hơn bình thường
        int pitch = -10 + s / 21 % 31;   // -10%..+20% (AudioSource còn nâng thêm 10-25% khi phát)
        WindowsTts.Speak(text, voice, rate, pitch, 3f, clip => done(clip != null ? RobotVoice.Apply(clip, seed) : RobotVoice.Apply(BabbleVoice.Make(text, seed), seed, 0.6f)));
    }
}
