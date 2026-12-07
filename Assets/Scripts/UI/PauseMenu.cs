using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Menu tạm dừng khi đang chơi (phím ESC). Tự dựng UI lúc chạy; CursorLockManager tự gắn component này.
///  - Dừng game: Time.timeScale = 0, tắt âm thanh trong game, khoá điều khiển người chơi.
///  - RESUME / SETTINGS / RESTART HOUSE / MAIN MENU / QUIT GAME (2 nút cuối + restart hỏi xác nhận).
///  - SETTINGS đầy đủ 4 tab: Gameplay, Graphics, Audio, Controls (đổi phím, reset mặc định).
///    Mọi thay đổi lưu ngay (GameSettings); phím mới áp vào người chơi khi đóng menu.
///  - ESC: đang ở Settings / hộp xác nhận -> quay lại; đang ở menu chính -> tiếp tục chơi.
/// Không mở khi đã chết / đã thắng (màn hình kết thúc đang hiện) hoặc đang đổi phím.
/// </summary>
public class PauseMenu : MonoBehaviour
{
    public static PauseMenu Instance { get; private set; }
    public static bool IsOpen => Instance != null && Instance.open;

    private static readonly Color Panel = new Color(0.08f, 0.065f, 0.055f, 0.96f);
    private static readonly Color Accent = new Color(0.85f, 0.62f, 0.2f);
    private static readonly Color Dim = new Color(0.22f, 0.19f, 0.16f);
    private static readonly Color TextCol = new Color(0.92f, 0.86f, 0.76f);
    private static readonly Color Muted = new Color(0.7f, 0.64f, 0.56f);

    private bool open;
    private bool refreshing; // đang dựng / làm mới UI: bỏ qua sự kiện của thanh trượt
    private float prevTimeScale = 1f;
    private bool pausedTime;
    private Canvas canvas;
    private CanvasGroup group;
    private RectTransform mainPanel, settingsPanel, confirmPanel;
    private TextMeshProUGUI confirmText;
    private Action confirmAction;
    private readonly Dictionary<string, RectTransform> tabs = new Dictionary<string, RectTransform>();
    private readonly Dictionary<string, Image> tabButtons = new Dictionary<string, Image>();
    private readonly List<Action> refreshers = new List<Action>();
    private PlayerInputs menuInputs;
    private readonly List<RebindRow> rebindRows = new List<RebindRow>();
    private readonly List<(Behaviour b, bool was)> disabled = new List<(Behaviour, bool)>();

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(this); return; }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            if (open) Time.timeScale = 1f;
            AudioListener.pause = false;
            Instance = null;
        }
        menuInputs?.Dispose();
        if (canvas != null) Destroy(canvas.gameObject);
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null || !kb.escapeKey.wasPressedThisFrame || RebindRow.IsRebinding) return;

        if (!open)
        {
            if (CanOpen()) Open();
            return;
        }

        if (confirmPanel != null && confirmPanel.gameObject.activeSelf) confirmPanel.gameObject.SetActive(false);
        else if (settingsPanel != null && settingsPanel.gameObject.activeSelf) ShowMain();
        else Close();
    }

    private static bool CanOpen()
    {
        if (ShopUI.IsOpen) return false; // ESC đóng cửa hàng trước
        if (FindFirstObjectByType<EndScreen>() != null) return false; // biên bản / màn thắng đang hiện
        if (Spectator.Active != null) return true;    // đã chết, đang xem đồng đội: vẫn mở được cài đặt
        PlayerHealth h = FindFirstObjectByType<PlayerHealth>();
        return h == null || !h.IsDead;
    }

    // ================================================================ Mở / đóng

    public void Open()
    {
        if (open) return;
        if (canvas == null) Build();
        open = true;

        // Chơi online: không dừng được thế giới (người khác vẫn đang chơi) - chỉ mở menu và khoá điều khiển
        pausedTime = !NetSession.InSession;
        if (pausedTime)
        {
            prevTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
            Time.timeScale = 0f;
            AudioListener.pause = true;
        }

        // Khoá điều khiển người chơi (nhớ trạng thái để trả lại)
        disabled.Clear();
        PlayerMotor motor = FindFirstObjectByType<PlayerMotor>();
        if (motor != null)
        {
            foreach (Behaviour b in new Behaviour[]
                     { motor.GetComponent<InputManager>(), motor.GetComponent<PlayerInteract>(), motor.GetComponent<DoorDragger>() })
            {
                if (b == null) continue;
                disabled.Add((b, b.enabled));
                b.enabled = false;
            }
        }

        CursorLockManager.SetLocked(false);
        canvas.gameObject.SetActive(true);
        ShowMain();
        StartCoroutine(UIAnim.Fade(group, 0f, 1f, 0.15f));
    }

    public void Close()
    {
        if (!open) return;
        open = false;
        canvas.gameObject.SetActive(false);

        if (pausedTime) Time.timeScale = prevTimeScale;
        AudioListener.pause = false;
        foreach (var (b, was) in disabled) if (b != null) b.enabled = was;
        disabled.Clear();

        // Phím vừa đổi áp vào người chơi
        PlayerMotor motor = FindFirstObjectByType<PlayerMotor>();
        if (motor != null && motor.TryGetComponent(out InputManager input)) input.ReloadBindings();

        GameSettings.Save();
        CursorLockManager.SetLocked(true);
    }

    /// <summary>Thoát hẳn khỏi màn chơi (restart / menu): trả thời gian + âm thanh trước khi chuyển scene.</summary>
    private void Leave(Action action)
    {
        open = false;
        Time.timeScale = 1f;
        AudioListener.pause = false;
        GameSettings.Save();
        if (canvas != null) canvas.gameObject.SetActive(false);
        action?.Invoke();
    }

    private void ShowMain()
    {
        mainPanel.gameObject.SetActive(true);
        settingsPanel.gameObject.SetActive(false);
        confirmPanel.gameObject.SetActive(false);
    }

    private void ShowSettings(string tab)
    {
        refreshing = true; // bật tab cũng có thể làm thanh trượt bắn sự kiện
        mainPanel.gameObject.SetActive(false);
        settingsPanel.gameObject.SetActive(true);
        foreach (var kv in tabs) kv.Value.gameObject.SetActive(kv.Key == tab);
        if (tab == "VOICE") BuildPlayerVolumes();
        foreach (var kv in tabButtons) kv.Value.color = kv.Key == tab ? Accent : Dim;
        foreach (Action r in refreshers) r();
        refreshing = false;
        foreach (RebindRow row in rebindRows) row.Refresh();
    }

    private RectTransform playersRoot;

    /// <summary>Thanh âm lượng riêng cho từng người chơi khác trong phòng (dựng lại mỗi lần mở tab - người vào / ra liên tục).</summary>
    private void BuildPlayerVolumes()
    {
        if (playersRoot == null) return;
        for (int i = playersRoot.childCount - 1; i >= 0; i--) Destroy(playersRoot.GetChild(i).gameObject);

        var others = new List<NetPlayerAvatar>();
        foreach (NetPlayerAvatar a in NetPlayerAvatar.AllAvatars)
            if (a != null && a.IsSpawned && !a.IsOwner) others.Add(a);
        others.Sort((x, y) => x.OwnerClientId.CompareTo(y.OwnerClientId));

        string head = others.Count > 0 ? "PLAYERS" : (NetSession.InSession ? "PLAYERS  -  nobody else here yet" : "PLAYERS  -  only in online co-op");
        UIFactory.Text(playersRoot, "Header", head, 26f, Muted, new Vector2(0f, 1f), new Vector2(250f, -18f), new Vector2(500f, 36f), TextAlignmentOptions.Left);
        for (int i = 0; i < others.Count && i < 5; i++)
        {
            NetPlayerAvatar a = others[i];
            string id = a.AuthId;
            float y = -56f - i * 46f;
            RectTransform row = UIFactory.Rect(playersRoot, "P_" + a.PlayerName, new Vector2(0.5f, 1f), new Vector2(0f, y), new Vector2(1000f, 44f));
            Image dot = UIFactory.Image(row, "Color", ProceduralSprites.Circle, a.BodyColor, new Vector2(0f, 0.5f), new Vector2(30f, 0f), new Vector2(26f, 26f));
            dot.raycastTarget = false;
            UIFactory.Text(row, "Name", a.PlayerName, 28f, TextCol, new Vector2(0f, 0.5f), new Vector2(250f, 0f), new Vector2(380f, 48f), TextAlignmentOptions.Left);
            TextMeshProUGUI value = UIFactory.Text(row, "Value", "", 28f, Accent, new Vector2(1f, 0.5f), new Vector2(-90f, 0f), new Vector2(160f, 48f));
            Slider s = MakeSlider(row, new Vector2(620f, 0f));
            s.minValue = 0f;
            s.maxValue = 2f;
            float cur = ProximityVoice.GetPlayerVolume(id);
            s.SetValueWithoutNotify(cur);
            value.text = GameSettings.Format(SettingId.VoiceVolume, cur);
            bool inVoice = ProximityVoice.HasParticipant(id);
            if (!inVoice) value.text += "<size=60%> (no mic)</size>";
            s.onValueChanged.AddListener(v =>
            {
                ProximityVoice.SetPlayerVolume(id, v);
                value.text = GameSettings.Format(SettingId.VoiceVolume, v);
            });
        }
    }

    private void Ask(string question, Action yes)
    {
        confirmText.text = question;
        confirmAction = yes;
        confirmPanel.gameObject.SetActive(true);
    }

    // ================================================================ Dựng UI

    private void Build()
    {
        UIFactory.EnsureEventSystem();
        canvas = UIFactory.Canvas("PauseMenu", 300, false);
        group = canvas.GetComponent<CanvasGroup>();
        Transform root = canvas.transform;

        var bg = UIFactory.Image(root, "Dim", null, new Color(0.02f, 0.015f, 0.01f, 0.78f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(bg.rectTransform);
        bg.raycastTarget = true; // chặn click xuyên xuống game
        var vig = UIFactory.Image(root, "Vignette", ProceduralSprites.Vignette, new Color(0f, 0f, 0f, 0.8f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(vig.rectTransform);

        BuildMain(root);
        BuildSettings(root);
        BuildConfirm(root);
        canvas.gameObject.SetActive(false);
    }

    private void BuildMain(Transform root)
    {
        mainPanel = UIFactory.Rect(root, "Main", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(620f, 760f));
        Image card = UIFactory.Image(mainPanel, "Card", ProceduralSprites.RoundRect, Panel, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(card.rectTransform);
        card.type = Image.Type.Sliced;

        TextMeshProUGUI title = UIFactory.Text(mainPanel, "Title", "PAUSED", 84f, Accent, new Vector2(0.5f, 1f), new Vector2(0f, -90f), new Vector2(600f, 110f));
        title.fontStyle = FontStyles.Bold;
        UIFactory.Text(mainPanel, "Sub", SubTitle(), 26f, Muted, new Vector2(0.5f, 1f), new Vector2(0f, -160f), new Vector2(580f, 40f));

        string[] labels = { "RESUME", "SETTINGS", "RESTART HOUSE", "MAIN MENU", "QUIT GAME" };
        Action[] actions =
        {
            Close,
            () => ShowSettings("GAMEPLAY"),
            () => Ask("Restart this house?\nAll progress here will be lost.", () => Leave(() => Flow()?.Restart())),
            () => Ask("Go back to the main menu?\nProgress in this house will be lost.", () => Leave(GoToMainMenu)),
            () => Ask("Quit the game?", Quit),
        };
        for (int i = 0; i < labels.Length; i++)
        {
            bool primary = i == 0;
            UIFactory.Button(mainPanel, labels[i], labels[i], new Vector2(0.5f, 1f), new Vector2(0f, -260f - i * 96f), new Vector2(460f, 78f),
                primary ? Accent : Dim, primary ? new Color(0.1f, 0.06f, 0.02f) : Color.white, actions[i]);
        }
        UIFactory.Text(mainPanel, "Hint", "ESC to resume", 22f, Muted, new Vector2(0.5f, 0f), new Vector2(0f, 34f), new Vector2(500f, 30f));
    }

    private static string SubTitle()
    {
        LevelGenerator gen = FindFirstObjectByType<LevelGenerator>();
        if (FindFirstObjectByType<TutorialDirector>() != null) return "Tutorial";
        return gen != null ? $"House #{GameSession.LevelNumber}  ·  {GameSession.HouseName(gen.Seed)}" : "";
    }

    private void BuildSettings(Transform root)
    {
        settingsPanel = UIFactory.Rect(root, "Settings", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1200f, 860f));
        Image card = UIFactory.Image(settingsPanel, "Card", ProceduralSprites.RoundRect, Panel, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(card.rectTransform);
        card.type = Image.Type.Sliced;

        TextMeshProUGUI title = UIFactory.Text(settingsPanel, "Title", "SETTINGS", 60f, Accent, new Vector2(0.5f, 1f), new Vector2(0f, -60f), new Vector2(1000f, 80f));
        title.fontStyle = FontStyles.Bold;

        string[] tabNames = { "GAMEPLAY", "GRAPHICS", "AUDIO", "VOICE", "CONTROLS" };
        for (int i = 0; i < tabNames.Length; i++)
        {
            string tab = tabNames[i];
            Button b = UIFactory.Button(settingsPanel, "Tab_" + tab, tab, new Vector2(0.5f, 1f), new Vector2(-440f + i * 220f, -140f), new Vector2(205f, 60f), Dim, Color.white, () => ShowSettings(tab));
            tabButtons[tab] = b.GetComponent<Image>();
            RectTransform content = UIFactory.Rect(settingsPanel, "Content_" + tab, new Vector2(0.5f, 1f), new Vector2(0f, -200f), new Vector2(1100f, 540f));
            content.pivot = new Vector2(0.5f, 1f);
            tabs[tab] = content;
        }

        // Gameplay
        Row(tabs["GAMEPLAY"], 0, "MOUSE SENSITIVITY", SettingId.MouseSensitivity);
        Row(tabs["GAMEPLAY"], 1, "INVERT Y", SettingId.InvertY);
        Row(tabs["GAMEPLAY"], 2, "HEAD BOB", SettingId.HeadBob);
        Row(tabs["GAMEPLAY"], 3, "FIELD OF VIEW", SettingId.FieldOfView);
        // Graphics
        Row(tabs["GRAPHICS"], 0, "QUALITY", SettingId.Quality);
        Row(tabs["GRAPHICS"], 1, "RESOLUTION", SettingId.Resolution);
        Row(tabs["GRAPHICS"], 2, "FULLSCREEN", SettingId.Fullscreen);
        Row(tabs["GRAPHICS"], 3, "V-SYNC", SettingId.VSync);
        // Audio
        Row(tabs["AUDIO"], 0, "MASTER VOLUME", SettingId.MasterVolume);
        // Voice chat: giọng người khác, mic của mình, từng người chơi
        Row(tabs["VOICE"], 0, "VOICE CHAT VOLUME", SettingId.VoiceVolume);
        Row(tabs["VOICE"], 1, "MY MIC VOLUME", SettingId.MicVolume);
        Row(tabs["VOICE"], 2, "VOICE EFFECT", SettingId.VoiceEffect);
        playersRoot = UIFactory.Rect(tabs["VOICE"], "Players", new Vector2(0.5f, 1f), new Vector2(0f, -284f), new Vector2(1000f, 280f));
        playersRoot.pivot = new Vector2(0.5f, 1f);
        // Controls
        BuildControls(tabs["CONTROLS"]);

        UIFactory.Button(settingsPanel, "Back", "BACK", new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(360f, 72f), Accent, new Color(0.1f, 0.06f, 0.02f), ShowMain);
    }

    /// <summary>Một dòng cài đặt: thanh trượt (giá trị liên tục) hoặc ◄ lựa chọn ► (bật/tắt, danh sách).</summary>
    private void Row(RectTransform parent, int index, string label, SettingId id)
    {
        RectTransform row = UIFactory.Rect(parent, "Row_" + label, new Vector2(0.5f, 1f), new Vector2(0f, -40f - index * 92f), new Vector2(1000f, 76f));
        UIFactory.Image(row, "Line", null, new Color(1f, 1f, 1f, 0.06f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(1000f, 2f));
        UIFactory.Text(row, "Label", label, 32f, TextCol, new Vector2(0f, 0.5f), new Vector2(230f, 0f), new Vector2(440f, 60f), TextAlignmentOptions.Left);
        TextMeshProUGUI value = UIFactory.Text(row, "Value", "", 32f, Accent, new Vector2(1f, 0.5f), new Vector2(-90f, 0f), new Vector2(160f, 60f));
        value.fontStyle = FontStyles.Bold;

        string[] options = GameSettings.GetOptions(id);
        if (options == null)
        {
            Slider slider = MakeSlider(row, new Vector2(620f, 0f));
            Vector2 range = GameSettings.GetRange(id);
            slider.minValue = range.x;
            slider.maxValue = range.y;
            slider.onValueChanged.AddListener(v =>
            {
                if (!open || refreshing) return; // chỉ nhận thay đổi do người chơi kéo
                GameSettings.Set(id, v);
                value.text = GameSettings.Format(id, GameSettings.Get(id));
            });
            refreshers.Add(() =>
            {
                slider.SetValueWithoutNotify(GameSettings.Get(id));
                value.text = GameSettings.Format(id, GameSettings.Get(id));
            });
        }
        else
        {
            TextMeshProUGUI choice = UIFactory.Text(row, "Choice", "", 30f, TextCol, new Vector2(0.5f, 0.5f), new Vector2(120f, 0f), new Vector2(380f, 60f));
            void Show()
            {
                string[] opts = GameSettings.GetOptions(id);
                int i = Mathf.Clamp(Mathf.RoundToInt(GameSettings.Get(id)), 0, Mathf.Max(0, opts.Length - 1));
                choice.text = opts.Length > 0 ? opts[i] : "-";
                value.text = "";
            }
            void Step(int dir)
            {
                string[] opts = GameSettings.GetOptions(id);
                if (opts.Length == 0) return;
                int i = (Mathf.RoundToInt(GameSettings.Get(id)) + dir + opts.Length) % opts.Length;
                GameSettings.Set(id, i);
                Show();
            }
            UIFactory.Button(row, "Prev", "<", new Vector2(0.5f, 0.5f), new Vector2(-110f, 0f), new Vector2(64f, 56f), Dim, Color.white, () => Step(-1));
            UIFactory.Button(row, "Next", ">", new Vector2(0.5f, 0.5f), new Vector2(350f, 0f), new Vector2(64f, 56f), Dim, Color.white, () => Step(1));
            refreshers.Add(Show);
        }
    }

    private static Slider MakeSlider(Transform parent, Vector2 pos)
    {
        RectTransform rt = UIFactory.Rect(parent, "Slider", new Vector2(0.5f, 0.5f), pos - new Vector2(500f, 0f), new Vector2(420f, 24f));
        rt.anchoredPosition = new Vector2(120f, 0f);
        Image track = UIFactory.Image(rt, "Track", ProceduralSprites.RoundRect, new Color(0.2f, 0.17f, 0.14f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(track.rectTransform);
        track.type = Image.Type.Sliced;

        RectTransform fillArea = UIFactory.Rect(rt, "FillArea", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(fillArea);
        Image fill = UIFactory.Image(fillArea, "Fill", ProceduralSprites.RoundRect, Accent, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero);
        fill.type = Image.Type.Sliced;
        fill.rectTransform.anchorMin = new Vector2(0f, 0f);
        fill.rectTransform.anchorMax = new Vector2(0f, 1f);
        fill.rectTransform.sizeDelta = Vector2.zero;

        RectTransform handleArea = UIFactory.Rect(rt, "HandleArea", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(handleArea);
        Image handle = UIFactory.Image(handleArea, "Handle", ProceduralSprites.Circle, new Color(1f, 0.92f, 0.75f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(40f, 40f));
        handle.raycastTarget = true;

        Slider s = rt.gameObject.AddComponent<Slider>();
        s.fillRect = fill.rectTransform;
        s.handleRect = handle.rectTransform;
        s.targetGraphic = handle;
        s.direction = Slider.Direction.LeftToRight;
        track.raycastTarget = true;
        return s;
    }

    private void BuildControls(RectTransform parent)
    {
        menuInputs = new PlayerInputs(); // bản riêng, không bật (đổi phím yêu cầu action đang tắt)
        GameSettings.ApplyBindingOverrides(menuInputs.asset);

        int i = 0;
        foreach (InputAction action in menuInputs.OnFoot.Get().actions)
        {
            if (action.name == "Look") continue;
            for (int b = 0; b < action.bindings.Count; b++)
            {
                InputBinding binding = action.bindings[b];
                if (binding.isComposite || string.IsNullOrEmpty(binding.effectivePath)) continue;
                if (!binding.effectivePath.StartsWith("<Keyboard>") && !binding.effectivePath.StartsWith("<Mouse>")) continue;

                string label = action.name.ToUpperInvariant();
                if (binding.isPartOfComposite) label += " " + binding.name.ToUpperInvariant();

                // 2 cột để vừa khung
                int col = i % 2, line = i / 2;
                RectTransform row = UIFactory.Rect(parent, "Bind_" + label, new Vector2(0.5f, 1f),
                    new Vector2(col == 0 ? -270f : 270f, -30f - line * 62f), new Vector2(520f, 54f));
                TextMeshProUGUI a = UIFactory.Text(row, "Action", label, 24f, TextCol, new Vector2(0f, 0.5f), new Vector2(150f, 0f), new Vector2(290f, 50f), TextAlignmentOptions.Left);
                Button btn = UIFactory.Button(row, "Key", "", new Vector2(1f, 0.5f), new Vector2(-110f, 0f), new Vector2(210f, 48f), Dim, Accent, null);
                TextMeshProUGUI keyText = btn.GetComponentInChildren<TextMeshProUGUI>();
                keyText.fontSize = 22f;

                RebindRow rr = row.gameObject.AddComponent<RebindRow>();
                rr.Init(a, keyText, btn);
                rr.Setup(action, b, label, () => GameSettings.SaveBindingOverrides(menuInputs.asset));
                rebindRows.Add(rr);
                i++;
            }
        }

        UIFactory.Button(parent, "ResetKeys", "RESET DEFAULTS", new Vector2(0.5f, 0f), new Vector2(0f, 10f), new Vector2(320f, 56f), Dim, Color.white, () =>
        {
            menuInputs.asset.RemoveAllBindingOverrides();
            GameSettings.SaveBindingOverrides(menuInputs.asset);
            foreach (RebindRow r in rebindRows) r.Refresh();
        });
        UIFactory.Text(parent, "KeyHint", "Click a key, then press the new key (ESC cancels)", 22f, Muted,
            new Vector2(0.5f, 0f), new Vector2(0f, 70f), new Vector2(900f, 30f));
    }

    private void BuildConfirm(Transform root)
    {
        confirmPanel = UIFactory.Rect(root, "Confirm", new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(confirmPanel);
        var shade = UIFactory.Image(confirmPanel, "Shade", null, new Color(0f, 0f, 0f, 0.6f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(shade.rectTransform);
        shade.raycastTarget = true;
        RectTransform box = UIFactory.Rect(confirmPanel, "Box", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760f, 340f));
        Image card = UIFactory.Image(box, "Card", ProceduralSprites.RoundRect, Panel, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(card.rectTransform);
        card.type = Image.Type.Sliced;
        confirmText = UIFactory.Text(box, "Question", "", 34f, TextCol, new Vector2(0.5f, 0.5f), new Vector2(0f, 50f), new Vector2(680f, 140f));
        UIFactory.Button(box, "Yes", "YES", new Vector2(0.5f, 0.5f), new Vector2(-150f, -100f), new Vector2(250f, 70f), new Color(0.62f, 0.1f, 0.07f), Color.white,
            () => { confirmPanel.gameObject.SetActive(false); confirmAction?.Invoke(); });
        UIFactory.Button(box, "No", "NO", new Vector2(0.5f, 0.5f), new Vector2(150f, -100f), new Vector2(250f, 70f), Dim, Color.white,
            () => confirmPanel.gameObject.SetActive(false));
        confirmPanel.gameObject.SetActive(false);
    }

    private static GameFlow Flow() => FindFirstObjectByType<GameFlow>();

    /// <summary>Về Main Menu (trong xe tải không có GameFlow: rời phòng online / tải thẳng menu).</summary>
    private static void GoToMainMenu()
    {
        GameFlow f = Flow();
        if (f != null) { f.MainMenu(); return; }
        GameSession.EndShift();
        if (NetSession.InSession) NetSession.LeaveToMenu();
        else LoadingScreen.Load("Main Menu", levelIntro: false);
    }

    private void Quit()
    {
        Leave(null);
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }
}
