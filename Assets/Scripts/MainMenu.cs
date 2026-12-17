using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Điều khiển Main Menu: chuyển giữa các panel (Main -> Settings -> Gameplay...), Esc để quay lại.
/// UI được dựng bởi Tools > Horsing Around > Build Main Menu.
/// </summary>
public class MainMenu : MonoBehaviour
{
    [Header("Scenes")]
    [SerializeField] private string playScene = "LevelTest";
    [Tooltip("Để trống hoặc scene chưa có trong Build Settings thì nút Tutorial bị mờ")]
    [SerializeField] private string tutorialScene = "Tutorial";

    [Header("Panels")]
    [SerializeField] private GameObject mainPanel;
    [SerializeField] private GameObject[] panels; // tất cả panel, kể cả mainPanel

    [Header("Buttons")]
    [SerializeField] private Button tutorialButton;

    private readonly Stack<GameObject> history = new Stack<GameObject>();
    private GameObject current;

    private TruckConsole console;

    private void Start()
    {
        console = gameObject.AddComponent<TruckConsole>();
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;

        if (tutorialButton != null)
            tutorialButton.interactable = CanLoad(tutorialScene);

        // Chơi online (co-op): nút CO-OP + panel dựng lúc chạy
        if (mainPanel != null && GetComponent<MultiplayerMenu>() == null)
            gameObject.AddComponent<MultiplayerMenu>().Init(this, mainPanel);

        if (mainPanel != null) CrewMenuButton.Apply(mainPanel);
        history.Clear();
        Show(mainPanel);
    }

    /// <summary>Thêm panel dựng lúc chạy vào danh sách để Show / Back bật tắt đúng.</summary>
    public void RegisterPanel(GameObject panel)
    {
        var list = new List<GameObject>(panels) { panel };
        panels = list.ToArray();
    }

    private void Update()
    {
        // Esc = Back (trừ khi đang chờ bấm phím mới trong Controls)
        Keyboard kb = Keyboard.current;
        if (console.Visible) { if (kb != null && kb.escapeKey.wasPressedThisFrame && !RebindRow.IsRebinding) console.Back(); return; }
        if (kb != null && kb.escapeKey.wasPressedThisFrame && !RebindRow.IsRebinding && history.Count > 0)
            Back();
    }

    // ---------------- Gọi từ Button.onClick ----------------

    /// <summary>Chơi: lên xe tải công ty trước (chọn hợp đồng), bản cũ không có xe tải thì vào thẳng nhà.</summary>
    public void Play() => Load(CanLoad(LobbyDirector.SceneName) ? LobbyDirector.SceneName : playScene);

    public void Tutorial() => Load(tutorialScene);

    public void OpenPanel(GameObject panel)
    {
        if (panel == null || panel == current) return;
        if (panel.name == "SettingsPanel") { console.OpenSettings(null); return; }
        if (current != null) history.Push(current);
        Show(panel);
    }

    public void Back()
    {
        GameSettings.Save();
        Show(history.Count > 0 ? history.Pop() : mainPanel);
    }

    public void Quit() => console.ConfirmQuit(null, QuitConfirmed);

    private void QuitConfirmed()
    {
        GameSettings.Save();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    // ---------------- Nội bộ ----------------

    private void Show(GameObject panel)
    {
        current = panel;
        for (int i = 0; i < panels.Length; i++)
        {
            if (panels[i] != null) panels[i].SetActive(panels[i] == panel);
        }

        // Chọn nút đầu tiên để điều khiển bằng bàn phím / tay cầm
        if (EventSystem.current != null && panel != null)
        {
            MenuNavigationFocus.Enter(panel);
        }
    }

    private static bool CanLoad(string scene) =>
        !string.IsNullOrEmpty(scene) && Application.CanStreamedLevelBeLoaded(scene);

    private static void Load(string scene)
    {
        if (!CanLoad(scene))
        {
            Debug.LogWarning($"MainMenu: scene \"{scene}\" chưa có trong Build Settings.");
            return;
        }
        GameSettings.Save();
        GameSession.LevelNumber = 1;
        // Vào nhà: xe chạy tới căn nhà, hiện "HOUSE 1"; lên xe tải thì không cần đoạn đó
        LoadingScreen.Load(scene, levelIntro: scene != LobbyDirector.SceneName);
    }
}
