using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Level hướng dẫn (scene Tutorial, dựng bằng Tools > Horsing Around > Build Tutorial Scene).
/// Chạy các bước TUẦN TỰ, mỗi bước là 1 nhiệm vụ trên QuestLog; làm trước bước nào cũng được tính.
///   Đi tới hành lang -> nhặt cây lau -> lau vết bẩn ướt (vết khô không lau được) -> bật đèn pin
///   -> đóng ván cửa sổ -> lắp tấm tường + đóng đinh -> đập tường nứt -> đóng đinh ván kêu -> thay bóng đèn cháy
///   -> sơn mảng tường bong -> trốn vào tủ -> mang túi rác về thùng ở sảnh -> ra bằng cửa chính (vào game thật).
/// Không có quái, không mất điện. Biển hướng dẫn (giấy vàng) dán trên tường ở từng khu.
/// </summary>
public class TutorialDirector : MonoBehaviour
{
    public static TutorialDirector Instance { get; private set; }

    [Tooltip("Scene vào chơi sau khi xong hướng dẫn")]
    [SerializeField] private string nextScene = "ProcGenTest";

    [Header("Tham chiếu (TutorialBuilder gán)")]
    [SerializeField] private Collider hallwayZone;
    [SerializeField] private Dirt[] wetStains;
    [SerializeField] private Color[] stainColors;
    [SerializeField] private Repairable window;
    [SerializeField] private WallSlot wallSlot;
    [SerializeField] private BreakableWall breakableWall;
    [SerializeField] private DragDoor door;
    [SerializeField] private Transform roomsRoot;
    [Header("Việc vặt: ván kêu, sơn tường, bóng đèn, rác")]
    [SerializeField] private SqueakyBoard squeakyBoard;
    [SerializeField] private PaintPatch paintPatch;
    [SerializeField] private BulbSocket bulbSocket;
    [SerializeField] private TrashBin trashBin;

    private class Step
    {
        public string id, title, hint;
        public Func<bool> done;
        public int target = 1;
        public Func<int> progress;
        public Transform anchor; // vật NPC hướng dẫn đứng gần + chỉ vào
    }

    private readonly List<Step> steps = new List<Step>();
    private GuideNPC guide;
    private int current = -1;
    private bool windowDone, slotDone, wallDone, hid, leaving;
    private Transform player;
    private PlayerInventory inventory;
    private Flashlight flashlight;
    private bool flashOnce;

    public int CompletedSteps => Mathf.Clamp(current, 0, steps.Count);
    public bool AllDone => current >= steps.Count - 1;

    private void Awake()
    {
        Instance = this;
        gameObject.AddComponent<TutorialFieldManual>();
        if (roomsRoot != null)
            foreach (Transform note in roomsRoot)
                if (note.name == "TutorialNote" && note.Find("Paper") is Transform paper)
                {
                    paper.gameObject.layer = LayerMask.NameToLayer("Interactable");
                    paper.gameObject.AddComponent<BoxCollider>();
                    paper.gameObject.AddComponent<FieldManualNote>();
                }
        ReconnectDoorways();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>Doorway.ConnectedTo không được lưu trong scene -> nối lại theo vị trí trùng nhau.</summary>
    private void ReconnectDoorways()
    {
        if (roomsRoot == null) return;
        Doorway[] all = roomsRoot.GetComponentsInChildren<Doorway>(true);
        foreach (Doorway a in all)
        {
            if (a.IsConnected) continue;
            foreach (Doorway b in all)
            {
                if (b == a || b.IsConnected || b.Room == a.Room) continue;
                if ((a.transform.position - b.transform.position).sqrMagnitude < 0.05f) { a.Connect(b); break; }
            }
        }
    }

    private IEnumerator Start()
    {
        PlayerMotor m = FindFirstObjectByType<PlayerMotor>();
        if (m != null)
        {
            player = m.transform;
            inventory = m.GetComponent<PlayerInventory>();
            flashlight = m.GetComponent<Flashlight>();
        }

        // Màu vết bẩn (MaterialPropertyBlock không lưu trong scene)
        for (int i = 0; i < wetStains.Length; i++)
        {
            if (wetStains[i] == null) continue;
            Color c = stainColors != null && stainColors.Length > 0 ? stainColors[i % stainColors.Length] : new Color(0.5f, 0.02f, 0.02f);
            RenovationDirector.TintDirt(wetStains[i].gameObject, c);
        }

        if (window != null) window.onRepaired.AddListener(() => windowDone = true);
        if (wallSlot != null) wallSlot.onSecured.AddListener(() => slotDone = true);
        if (breakableWall != null) breakableWall.onBroken.AddListener(() => wallDone = true);

        int stainCount = wetStains.Length;
        steps.Add(new Step { id = "t_move", title = "Walk into the hallway", hint = "WASD to move, Shift to sprint, Ctrl to crouch", done = () => InZone(hallwayZone) });
        steps.Add(new Step { id = "t_mop", title = "Pick up the MOP [E]", hint = "Grab the mop from the tool rack on the wall (look at it, press E)", done = () => Has("brush") });
        steps.Add(new Step { id = "t_clean", title = "Mop the WET stains", hint = "Hold LMB and wipe over the glowing wet stains. Dry dull ones can't be cleaned", target = stainCount,
            progress = () => stainCount - Alive(wetStains), done = () => Alive(wetStains) == 0 });
        steps.Add(new Step { id = "t_flash", title = "Turn on flashlight [F]", hint = "Press F. Watch the battery in the bottom-left", done = () => flashOnce });
        steps.Add(new Step { id = "t_window", title = "Fix the boarded window", hint = "HAMMER the 3 planks off, then hold the GLASS PANE and press E on the window", done = () => windowDone });
        steps.Add(new Step { id = "t_panel", title = "Patch the wall hole", hint = "Hold the DRYWALL panel, aim at the hole, LMB. Then HAMMER the 4 nails", done = () => slotDone });
        steps.Add(new Step { id = "t_wall", title = "Smash the cracked wall", hint = "Use the SLEDGEHAMMER on the wall with the red X", done = () => wallDone });
        if (squeakyBoard != null)
            steps.Add(new Step { id = "t_board", title = "Nail down the SQUEAKY BOARD", hint = "Split board with dust puffing out = it CREAKS when stepped on (monsters hear it). HAMMER it 3 times", done = () => squeakyBoard.IsDone });
        // Bóng đèn trước: phòng ngủ sáng lên rồi mới thấy mảng tường cần sơn
        if (bulbSocket != null)
            steps.Add(new Step { id = "t_bulb", title = "Replace the DEAD BULB", hint = "Dark lamp with sparks = dead bulb. Hold a LIGHT BULB, look up at it and press E", done = () => bulbSocket.IsDone });
        if (paintPatch != null)
            steps.Add(new Step { id = "t_paint", title = "Repaint the PEELING WALL", hint = "Bricks showing, paint flakes falling. Hold the PAINT ROLLER and hold LMB on it until it looks fresh", done = () => paintPatch.IsDone });
        steps.Add(new Step { id = "t_hide", title = "Hide in the wardrobe [E]", hint = "Press E on the wardrobe, E again to climb out", done = () => hid });
        if (trashBin != null)
            steps.Add(new Step { id = "t_trash", title = "Haul the TRASH to the bin", hint = "Follow the flies to the TRASH BAGS, carry them to the green bin in the foyer and drop them in", target = trashBin.Steps,
                progress = () => trashBin.State, done = () => trashBin.IsDone });
        steps.Add(new Step { id = "t_leave", title = "Leave by the FRONT DOOR", hint = "Go back to the foyer and press E on the front door", done = () => leaving });

        // Chỗ NPC hướng dẫn chỉ cho từng bước
        Transform Find<T>() where T : Component { T c = FindFirstObjectByType<T>(); return c != null ? c.transform : null; }
        Transform FindItem(string itemId) { foreach (PickableItem p in FindObjectsByType<PickableItem>(FindObjectsSortMode.InstanceID)) if (p.itemId == itemId) return p.transform; return null; }
        Transform Anchor(string id) => id switch
        {
            "t_move" => hallwayZone != null ? hallwayZone.transform : null,
            "t_mop" => FindItem("brush"),
            "t_clean" => wetStains != null && wetStains.Length > 0 && wetStains[0] != null ? wetStains[0].transform : null,
            "t_window" => window != null ? window.transform : null,
            "t_panel" => wallSlot != null ? wallSlot.transform : null,
            "t_wall" => breakableWall != null ? breakableWall.transform : null,
            "t_board" => squeakyBoard != null ? squeakyBoard.transform : null,
            "t_paint" => paintPatch != null ? paintPatch.transform : null,
            "t_bulb" => bulbSocket != null ? bulbSocket.transform : null,
            "t_trash" => FindItem(TrashBin.BagId),
            "t_hide" => Find<HidingSpot>(),
            "t_leave" => Find<ExitDoor>(),
            _ => null,
        };
        foreach (Step st in steps) st.anchor = Anchor(st.id);
        GameObject guidePrefab = Resources.Load<GameObject>("Characters/GuideNPC");
        if (guidePrefab != null && player != null)
        {
            Vector3 at = player.position + player.forward * 2.2f;
            if (UnityEngine.AI.NavMesh.SamplePosition(at, out UnityEngine.AI.NavMeshHit nh, 2f, UnityEngine.AI.NavMesh.AllAreas)) at = nh.position;
            guide = Instantiate(guidePrefab, at, Quaternion.LookRotation(-player.forward)).GetComponent<GuideNPC>();
        }

        yield return null; // đợi mọi nhiệm vụ RegisterTask xong
        RenovationManager rm = RenovationManager.Instance;
        if (rm != null) rm.SetMoneyGoal(Mathf.Max(1, rm.TotalValue));

        Advance();
        ScreenOverlay.Instance.Toast("Welcome! Your supervisor will show you around.", 4f);
    }

    private void Update()
    {
        if (flashlight != null && flashlight.IsOn) flashOnce = true;

        if (PlayerHiding.PlayerIsHidden) hid = true;

        if (current < 0 || current >= steps.Count) return;
        Step s = steps[current];
        if (s.progress != null && QuestLog.Instance != null)
        {
            Quest q = QuestLog.Instance.Find(s.id);
            int p = Mathf.Clamp(s.progress(), 0, s.target);
            if (q != null && p > q.current) QuestLog.Instance.AddProgress(s.id, p - q.current);
        }
        if (s.done()) Advance();
    }

    private void Advance()
    {
        if (current >= 0 && current < steps.Count)
        {
            Step prev = steps[current];
            QuestLog.Instance?.Complete(prev.id);
            AudioLibrary.PlayAt("UI/StepDone", player != null ? player.position : Vector3.zero, 0.6f, 5f, ProceduralAudio.Drip, 0f, 0f);
        }
        current++;
        // Bỏ qua các bước đã làm trước
        while (current < steps.Count && steps[current].done() && steps[current].id != "t_leave")
        {
            QuestLog.Instance?.AddQuest(steps[current].id, steps[current].title, steps[current].target);
            QuestLog.Instance?.Complete(steps[current].id);
            current++;
        }
        if (current < steps.Count)
        {
            Step s = steps[current];
            QuestLog.Instance?.AddQuest(s.id, s.title, s.target);
            ScreenOverlay.Instance.SetHint(s.hint); // hướng dẫn chi tiết luôn hiện tới khi xong bước
            guide?.SetStep(s.title, s.hint, s.anchor, relocate: current > 0); // bước đầu: đứng trước mặt chỉ đường
            if (current > 0) ScreenOverlay.Instance.Toast("Next: " + s.title, 3f);
        }
    }

    /// <summary>ExitDoor gọi: đủ bước thì vào game thật.</summary>
    public bool TryLeave()
    {
        if (current < steps.Count - 1)
        {
            ScreenOverlay.Instance.Toast("Finish the tutorial steps first", 2.5f);
            return false;
        }
        leaving = true;
        ScreenOverlay.Instance.SetHint(null);
        ScreenOverlay.Instance.Toast("Tutorial complete! Good luck in there...", 3f);
        StartCoroutine(LoadNext());
        return true;
    }

    private IEnumerator LoadNext()
    {
        yield return new WaitForSeconds(1.5f);
        GameSession.PendingSeed = null;
        GameSession.PendingDifficulty = null;
        GameSession.DeathsThisHouse = 0;
        GameSession.LevelNumber = 1;
        // Xong hướng dẫn: lên xe tải công ty nhận hợp đồng đầu tiên
        LoadingScreen.Load(Application.CanStreamedLevelBeLoaded(LobbyDirector.SceneName) ? LobbyDirector.SceneName : nextScene, levelIntro: false);
    }

    private bool InZone(Collider zone) => zone != null && player != null && zone.bounds.Contains(player.position + Vector3.up * 0.5f);

    private bool Has(string itemId)
    {
        if (inventory == null) return false;
        for (int i = 0; i < inventory.Count; i++)
        {
            PlayerInventory.Slot s = inventory[i];
            if (s != null && !s.IsEmpty && s.item != null && s.item.itemId == itemId) return true;
        }
        return false;
    }

    private static int Alive(Dirt[] list)
    {
        int n = 0;
        foreach (Dirt d in list) if (d != null) n++;
        return n;
    }
}
