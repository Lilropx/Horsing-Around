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
    private static readonly Color Dim = new Color32(42,61,49,255);
    private static readonly Color TextCol = new Color(0.92f, 0.86f, 0.76f);
    private static readonly Color Muted = new Color(0.7f, 0.64f, 0.56f);

    private bool open;
    private bool escapeHeld;
    private float prevTimeScale = 1f;
    private bool pausedTime;
    private Canvas canvas;
    private CanvasGroup group;
    private RectTransform mainPanel, confirmPanel;
    private TextMeshProUGUI confirmText;
    private Action confirmAction;
    private TruckConsole console;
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

        if (canvas != null) Destroy(canvas.gameObject);
    }

    private void Update()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null) return;
        bool pressed = !escapeHeld && (kb.escapeKey.isPressed || kb.escapeKey.wasPressedThisFrame);
        escapeHeld = kb.escapeKey.isPressed;
        if (!pressed || RebindRow.IsRebinding || ChatSystem.Typing || ChatSystem.JustClosed) return; // Esc đang dùng để đóng ô chat

        if (TutorialFieldManual.IsOpen) { TutorialFieldManual.Active.Close(); return; }
        if (!open)
        {
            if (CanOpen()) Open();
            return;
        }

        if (confirmPanel != null && confirmPanel.gameObject.activeSelf) confirmPanel.gameObject.SetActive(false);
        else if (console != null && console.Visible) console.Back();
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

        confirmPanel.gameObject.SetActive(false);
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
        console = gameObject.AddComponent<TruckConsole>();
        BuildConfirm(root);
        canvas.gameObject.SetActive(false);
    }

    private void BuildMain(Transform root)
    {
        mainPanel = UIFactory.Rect(root, "Main", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(620f, 760f));
        Image card = UIFactory.Image(mainPanel, "Card", ProceduralSprites.RoundRect, Panel, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(card.rectTransform);
        card.sprite = Resources.Load<Sprite>("TruckUI/Steel");
        card.color = Color.white;
        card.type = Image.Type.Simple;

        TextMeshProUGUI title = UIFactory.Text(mainPanel, "Title", "PAUSED", 84f, Accent, new Vector2(0.5f, 1f), new Vector2(0f, -90f), new Vector2(600f, 110f));
        title.fontStyle = FontStyles.Bold;
        UIFactory.Text(mainPanel, "Sub", SubTitle(), 26f, Muted, new Vector2(0.5f, 1f), new Vector2(0f, -160f), new Vector2(580f, 40f));

        string[] labels = { "RESUME", "SETTINGS", "RESTART HOUSE", "MAIN MENU", "QUIT GAME" };
        Action[] actions =
        {
            Close,
            () => console.OpenSettings(ShowMain),
            () => Ask("Restart this house?\nAll progress here will be lost.", () => Leave(RestartCurrentScene)),
            () => Ask("Go back to the main menu?\nProgress in this house will be lost.", () => Leave(GoToMainMenu)),
            () => console.ConfirmQuit(ShowMain,Quit),
        };
        for (int i = 0; i < labels.Length; i++)
        {
            bool primary = i == 0;
            UIFactory.Button(mainPanel, labels[i], labels[i], new Vector2(0.5f, 1f), new Vector2(0f, -260f - i * 96f), new Vector2(460f, 78f),
                primary ? Accent : new Color32(225,207,161,255), Dim, actions[i]);
        }
        UIFactory.Text(mainPanel, "Hint", "ESC to resume", 22f, Muted, new Vector2(0.5f, 0f), new Vector2(0f, 34f), new Vector2(500f, 30f));
    }

    private static string SubTitle()
    {
        LevelGenerator gen = FindFirstObjectByType<LevelGenerator>();
        if (FindFirstObjectByType<TutorialDirector>() != null) return "Tutorial";
        return gen != null ? $"House #{GameSession.LevelNumber}  ·  {GameSession.HouseName(gen.Seed)}" : "";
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

    private static void RestartCurrentScene()
    {
        var flow = Flow();
        if (flow != null) { flow.Restart(); return; }
        if (NetSession.InSession) { NetSession.LeaveToMenu(); return; }
        LoadingScreen.Load(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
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
