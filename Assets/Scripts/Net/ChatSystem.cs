using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// CHAT kiểu R.E.P.O.: [T] mở ô gõ, [Enter] gửi, [Esc] huỷ.
///  - Câu chat hiện thành bong bóng trên đầu người nói (máy người khác), người nói há miệng theo tiếng,
///    giọng đọc + hiệu ứng bộ đàm phát 3D từ đầu họ (ChatSpeaker / ChatVoice).
///  - Nhật ký chat nhỏ góc trái (mờ dần sau vài giây; hiện đủ khi đang gõ).
///  - Online: gửi qua NetPlayerAvatar.ChatRpc tới mọi máy (kể cả mình). Chơi đơn: tự nói với chính mình.
///  - Nói chuyện có tiếng: quái nghe được (host phát NoiseSystem ở chỗ người nói) - đừng tán gẫu cạnh Blind Worker.
/// Gõ chữ qua Keyboard.onTextInput nên bộ gõ tiếng Việt (Unikey / Telex) dùng được.
/// </summary>
public class ChatSystem : MonoBehaviour
{
    public const int MaxChars = 80;
    private const float Cooldown = 0.8f;
    private const float LogShowTime = 8f;
    private const int LogLines = 5;
    private const float TalkNoiseRadius = 7f;

    public static ChatSystem Instance { get; private set; }

    /// <summary>Đang gõ chat: các phím tắt khác (F, Tab, N, Q, Esc...) phải bỏ qua.</summary>
    public static bool Typing => Instance != null && Instance.typing;

    /// <summary>Frame vừa đóng ô chat bằng Esc / Enter (để PauseMenu không mở theo).</summary>
    public static bool JustClosed => Instance != null && Time.frameCount - Instance.closedFrame <= 1;

    private bool typing;
    private int closedFrame = -10, openedFrame;
    private string buffer = "";
    private int pendingBackspace;
    private float lastSend = -99f, backspaceRepeat;
    private InputManager disabledInput;

    private Canvas canvas;
    private Image barBg;
    private TextMeshProUGUI barText, logText;
    private readonly List<(string line, float at)> log = new List<(string, float)>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (Instance != null) return;
        var go = new GameObject("ChatSystem");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<ChatSystem>();
    }

    private void OnEnable()
    {
        if (Keyboard.current != null) Keyboard.current.onTextInput += OnText;
    }

    private void OnDisable()
    {
        if (Keyboard.current != null) Keyboard.current.onTextInput -= OnText;
    }

    // ================================================================ Gõ chữ

    private void Update()
    {
        WindowsTts.Pump();
        Keyboard kb = Keyboard.current;
        if (kb == null) return;

        if (!typing)
        {
            if (kb.tKey.wasPressedThisFrame && CanOpen()) Open();
            UpdateLog();
            return;
        }

        if (!CanStayOpen()) { Close(); return; }
        if (kb.escapeKey.wasPressedThisFrame) { Close(); return; }
        if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame) { Send(); Close(); return; }

        // Xoá: ký tự '\b' từ bộ gõ (Unikey xoá rồi gõ lại chữ có dấu) + giữ phím Backspace để xoá liên tục
        if (pendingBackspace == 0 && kb.backspaceKey.wasPressedThisFrame) pendingBackspace = 1;
        if (kb.backspaceKey.isPressed)
        {
            backspaceRepeat += Time.unscaledDeltaTime;
            if (backspaceRepeat > 0.45f) { pendingBackspace++; backspaceRepeat = 0.4f; }
        }
        else backspaceRepeat = 0f;
        while (pendingBackspace > 0 && buffer.Length > 0) { buffer = buffer.Substring(0, buffer.Length - 1); pendingBackspace--; }
        pendingBackspace = 0;

        bool caret = Mathf.Repeat(Time.unscaledTime, 1f) < 0.55f;
        barText.text = "<color=#E8C77A>Say:</color> " + Escape(buffer) + (caret ? "<color=#E8C77A>|</color>" : " ");
        UpdateLog();
    }

    private void OnText(char c)
    {
        if (!typing || Time.frameCount <= openedFrame) return; // chữ 't' vừa dùng để mở
        if (c == '\b') { pendingBackspace++; return; }
        if (c < 32 || c == 127) return;
        if (buffer.Length >= MaxChars) return;
        buffer += c;
    }

    private static bool CanOpen() =>
        LocalPlayer() != null && CursorLockManager.IsLocked && !PauseMenu.IsOpen && !ShopUI.IsOpen && !TutorialFieldManual.IsOpen
        && !RebindRow.IsRebinding && !LocalDead();

    private static bool CanStayOpen() => LocalPlayer() != null && !PauseMenu.IsOpen && !LocalDead();

    private static PlayerMotor LocalPlayer() => FindAnyObjectByType<PlayerMotor>();

    private static bool LocalDead()
    {
        PlayerMotor p = LocalPlayer();
        return p != null && p.TryGetComponent(out PlayerHealth h) && h.IsDead;
    }

    private void Open()
    {
        EnsureUi();
        typing = true;
        openedFrame = Time.frameCount;
        buffer = "";
        pendingBackspace = 0;
        barBg.gameObject.SetActive(true);
        PlayerMotor p = LocalPlayer();
        if (p != null && p.TryGetComponent(out InputManager input) && input.enabled)
        {
            input.enabled = false; // đứng yên khi gõ (WASD là chữ)
            disabledInput = input;
        }
    }

    private void Close()
    {
        typing = false;
        closedFrame = Time.frameCount;
        if (barBg != null) barBg.gameObject.SetActive(false);
        if (disabledInput != null) disabledInput.enabled = true;
        disabledInput = null;
    }

    private void Send()
    {
        string text = Clean(buffer);
        buffer = "";
        if (text.Length == 0 || Time.unscaledTime - lastSend < Cooldown) return;
        lastSend = Time.unscaledTime;

        NetPlayerAvatar me = NetPlayerAvatar.Local;
        if (me != null) me.SendChat(text);
        else Deliver(null, text); // chơi đơn
    }

    /// <summary>Bỏ ký tự điều khiển, thẻ định dạng TMP (&lt; &gt;), khoảng trắng thừa; tối đa 80 ký tự / 480 byte UTF-8.</summary>
    public static string Clean(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (char c in s)
        {
            if (c < 32 || c == 127) continue;
            sb.Append(c == '<' ? '‹' : c == '>' ? '›' : c);
        }
        string t = System.Text.RegularExpressions.Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
        if (t.Length > MaxChars) t = t.Substring(0, MaxChars);
        while (System.Text.Encoding.UTF8.GetByteCount(t) > 480) t = t.Substring(0, t.Length - 1);
        return t;
    }

    private static string Escape(string s) => s.Replace("<", "‹").Replace(">", "›");

    // ================================================================ Nhận câu chat (mọi máy)

    /// <summary>Một người vừa nói (from = null: chơi đơn, chính mình).</summary>
    public static void Deliver(NetPlayerAvatar from, string raw)
    {
        string text = Clean(raw);
        if (text.Length == 0) return;
        if (Instance == null) Boot();

        bool own = from == null || from.IsOwner;
        string name = from != null ? from.PlayerName : PlayerProfile.Name;
        Instance.AddLog(name, text, own);

        GameObject host = from != null ? from.gameObject : LocalPlayer()?.gameObject;
        if (host == null) return;
        if (from != null && from.IsDead) return; // xác chết không nói
        ChatSpeaker sp = host.GetComponent<ChatSpeaker>() ?? host.AddComponent<ChatSpeaker>();
        if (from != null) sp.SetAnchor(from.NameTagTransform);
        sp.Say(text, VoiceSeed(from != null ? from.AuthId + from.OwnerClientId : name), own);

        // Quái nghe tiếng nói chuyện (host / chơi đơn chạy AI)
        if (!NetSession.IsClientOnly)
            NoiseSystem.Emit(host.transform.position + Vector3.up, TalkNoiseRadius, NoiseType.Footstep, host);
    }

    /// <summary>Giọng cố định cho mỗi người (giống nhau trên mọi máy).</summary>
    public static int VoiceSeed(string id)
    {
        unchecked
        {
            int h = 23;
            foreach (char c in id ?? "") h = h * 31 + c;
            return h & 0x7fffffff;
        }
    }

    // ================================================================ Giao diện

    private void AddLog(string name, string text, bool own)
    {
        EnsureUi();
        string col = own ? "#E8C77A" : "#9FD6FF";
        log.Add(($"<color={col}>{Escape(name)}:</color> {text}", Time.unscaledTime));
        while (log.Count > 12) log.RemoveAt(0);
    }

    private void UpdateLog()
    {
        if (logText == null) return;
        var sb = new System.Text.StringBuilder();
        int start = Mathf.Max(0, log.Count - LogLines);
        float newest = 0f;
        for (int i = start; i < log.Count; i++)
        {
            if (!typing && Time.unscaledTime - log[i].at > LogShowTime) continue;
            sb.AppendLine(log[i].line);
            newest = Mathf.Max(newest, log[i].at);
        }
        logText.text = sb.ToString();
        float a = typing ? 1f : Mathf.Clamp01((LogShowTime - (Time.unscaledTime - newest)) / 1.5f);
        logText.alpha = a;
        canvas.enabled = typing || a > 0.01f;
    }

    private void EnsureUi()
    {
        if (canvas != null) return;
        var go = new GameObject("ChatUI");
        go.transform.SetParent(transform, false);
        canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 60;
        var scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // Nhật ký: góc trái, phía trên thanh đèn pin
        logText = MakeText(go.transform, "ChatLog", new Vector2(50f, 176f), new Vector2(660f, 200f), 32f);
        logText.alignment = TextAlignmentOptions.BottomLeft;

        // Ô gõ
        var bar = new GameObject("ChatBar", typeof(RectTransform), typeof(Image));
        bar.transform.SetParent(go.transform, false);
        var rt = (RectTransform)bar.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;
        rt.anchoredPosition = new Vector2(46f, 122f);
        rt.sizeDelta = new Vector2(680f, 46f);
        barBg = bar.GetComponent<Image>();
        barBg.sprite = ProceduralSprites.RoundRect;
        barBg.type = Image.Type.Sliced;
        barBg.color = new Color(0.05f, 0.04f, 0.03f, 0.82f);
        barText = MakeText(bar.transform, "Text", new Vector2(14f, 0f), new Vector2(652f, 46f), 32f);
        barText.alignment = TextAlignmentOptions.MidlineLeft;
        barText.textWrappingMode = TextWrappingModes.NoWrap;
        barText.overflowMode = TextOverflowModes.Ellipsis;
        bar.SetActive(false);
        canvas.enabled = false;
    }

    private static TMP_FontAsset chatFont;

    /// <summary>Font chat: VT323 (chữ terminal, hợp giọng robot + hiệu ứng VHS; có đủ dấu tiếng Việt). Thiếu thì dùng font mặc định.</summary>
    public static TMP_FontAsset ChatFont => chatFont != null ? chatFont
        : chatFont = Resources.Load<TMP_FontAsset>("Fonts/VT323 SDF") ?? TMP_Settings.defaultFontAsset;

    /// <summary>Màu chữ chat: trắng ngà.</summary>
    public static readonly Color TextColor = new Color(0.95f, 0.93f, 0.86f);

    private static TextMeshProUGUI MakeText(Transform parent, string name, Vector2 pos, Vector2 size, float fontSize)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = Vector2.zero;
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var t = go.GetComponent<TextMeshProUGUI>();
        t.font = ChatFont;
        t.fontSize = fontSize;
        t.color = TextColor;
        t.outlineWidth = 0.18f;
        t.outlineColor = new Color32(0, 0, 0, 255);
        t.raycastTarget = false;
        t.richText = true;
        return t;
    }
}
