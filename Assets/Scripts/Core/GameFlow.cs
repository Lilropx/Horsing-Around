using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Luồng một màn chơi. Đặt 1 cái trong scene chơi.
///  - THẮNG: làm đủ việc (tiền >= chỉ tiêu = moneyGoalFraction x tổng giá trị việc) -> về sảnh (phòng an toàn)
///           -> nhấn E vào cửa chính (ExitDoor) -> màn hình thắng
///           (Next House: nhà mới khó hơn một chút / Main Menu).
///  - THUA: chết -> camera ngã xuống sàn -> màn hình thua (Restart: chơi lại đúng căn nhà / Main Menu).
///  - Mọi lần chuyển scene đi qua LoadingScreen.
/// </summary>
public class GameFlow : MonoBehaviour
{
    [SerializeField] private PlayerHealth playerHealth;
    [SerializeField] private LevelGenerator levelGenerator;
    [SerializeField] private string mainMenuScene = "Main Menu";

    [Header("Thắng")]
    [Tooltip("Làm đủ việc rồi phải quay về sảnh và mở CỬA CHÍNH (ExitDoor) mới thắng. Tắt = thắng ngay khi đủ việc.\n" +
             "% việc phải làm: RenovationDirector.moneyGoalFraction (1 = làm hết)")]
    [SerializeField] private bool requireReturnToStart = true;
    [Tooltip("Mỗi căn nhà sau khó hơn bao nhiêu (0..1)")]
    [SerializeField, Range(0f, 0.5f)] private float difficultyStepPerHouse = 0.1f;

    [Header("Thua")]
    [Tooltip("Restart giữ nguyên căn nhà (cùng seed). Tắt = sinh nhà mới")]
    [SerializeField] private bool restartSameHouse = true;
    [Tooltip("Thời gian camera ngã xuống trước khi hiện màn hình thua")]
    [SerializeField] private float deathCamTime = 1.1f;

    [Header("Âm thanh màn hình kết thúc")]
    [SerializeField] private EndScreenAudio endScreenAudio = new EndScreenAudio();

    private const string ReturnQuestId = "return_foyer";

    private bool ended;
    private float levelStartTime;
    private RenovationManager renovation;

    private void Start()
    {
        if (playerHealth == null) playerHealth = FindFirstObjectByType<PlayerHealth>();
        if (levelGenerator == null) levelGenerator = FindFirstObjectByType<LevelGenerator>();

        if (playerHealth != null) playerHealth.onDied.AddListener(OnPlayerDied);
        else Debug.LogWarning("[GameFlow] Không tìm thấy PlayerHealth.", this);

        renovation = RenovationManager.Instance;
        if (renovation != null) renovation.OnGoalReached += OnGoalReached;
        if (levelGenerator != null) levelGenerator.Generated += _ => levelStartTime = Time.time;

        levelStartTime = Time.time;
        _ = ScreenOverlay.Instance; // dựng UI sớm, tránh giật frame
        MonsterBase.LastKiller = null;
        GameSession.LastDeathCause = null;
    }

    private void OnDestroy()
    {
        if (playerHealth != null) playerHealth.onDied.RemoveListener(OnPlayerDied);
        if (renovation != null) renovation.OnGoalReached -= OnGoalReached;
    }

    // ================================================================ THẮNG

    /// <summary>Tỉ lệ công việc đã xong (theo giá trị nhiệm vụ, 0..1).</summary>
    public float JobProgress => renovation != null ? renovation.Progress : 0f;

    /// <summary>Tỉ lệ phải đạt để được về (= chỉ tiêu tiền / tổng giá trị, RenovationDirector đặt theo moneyGoalFraction).</summary>
    public float JobRequired => renovation != null && renovation.TotalValue > 0
        ? Mathf.Clamp01((float)renovation.MoneyGoal / renovation.TotalValue) : 1f;

    /// <summary>Đủ điều kiện rời nhà qua cửa chính (tiến độ có thể tụt lại nếu quái phá việc đã làm).</summary>
    public bool CanLeave => !ended && renovation != null && renovation.Money >= renovation.MoneyGoal;

    private void OnGoalReached()
    {
        if (TutorialDirector.Instance != null) return; // tutorial tự lo bước rời nhà
        OnGoalReachedGame();
    }

    private void OnGoalReachedGame()
    {
        if (ended) return;

        if (!requireReturnToStart)
        {
            Win();
            return;
        }

        QuestLog.Instance?.AddQuest(ReturnQuestId, "[!] Job done - leave through the front door", 1);
        ScreenOverlay.Instance.Toast("Job done! Go back to the foyer and leave through the front door", 4f);
    }

    /// <summary>Kết thúc màn bằng chiến thắng (gọi tay được để test).</summary>
    public void Win()
    {
        if (ended) return;
        ended = true;
        Spectator.End(); // đồng đội rời nhà thành công: người đã chết cũng thắng theo
        GameSession.JobsDone++;
        GameSession.OnJobWon(); // level cốt truyện kế tiếp được mở (LevelPlan)
        if (renovation != null) GameSession.TotalEarned += renovation.Money;

        QuestLog.Instance?.Complete(ReturnQuestId);
        FreezeWorld();

        WinStats stats = BuildSummary();

        StartCoroutine(ShowWinAfter(0.6f, stats));
    }

    private IEnumerator ShowWinAfter(float delay, WinStats stats)
    {
        yield return new WaitForSeconds(delay);
        CursorLockManager.SetLocked(false);
        EndScreen.ShowWin(stats, endScreenAudio, ReturnToTruck, MainMenu);
    }

    /// <summary>Tổng hợp những gì người chơi đã làm ở căn nhà này (cho màn hình thắng / biên bản tai nạn).</summary>
    private WinStats BuildSummary()
    {
        var s = new WinStats
        {
            money = renovation != null ? renovation.Money : 0,
            goal = renovation != null ? renovation.MoneyGoal : 0,
            totalValue = renovation != null ? renovation.TotalValue : 0,
            seconds = Time.time - levelStartTime,
            deaths = GameSession.DeathsThisHouse,
            level = GameSession.LevelNumber,
            house = levelGenerator != null ? GameSession.HouseName(levelGenerator.Seed) : "The Test House",
            tasks = new System.Collections.Generic.List<TaskLine>(),
        };
        CountTasks(out s.tasksDone, out s.tasksTotal);
        if (QuestLog.Instance != null)
        {
            foreach (Quest q in QuestLog.Instance.Quests)
            {
                if (q.id == ReturnQuestId || q.id.StartsWith("t_")) continue;
                s.tasks.Add(new TaskLine { title = q.title.Replace("[!] ", ""), done = q.current, total = q.target });
            }
        }

        // Nơi xảy ra sự việc: loại phòng người chơi đang đứng
        if (levelGenerator != null && playerHealth != null)
        {
            RoomModule room = RoomGraph.RoomAt(levelGenerator.Rooms, playerHealth.transform.position);
            if (room != null) s.location = Pretty(room.Theme.ToString());
        }
        if (string.IsNullOrEmpty(s.location)) s.location = "Unknown";
        return s;
    }

    private static string Pretty(string camel)
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < camel.Length; i++)
        {
            if (i > 0 && char.IsUpper(camel[i])) sb.Append(' ');
            sb.Append(camel[i]);
        }
        return sb.ToString();
    }

    /// <summary>Đếm việc đã làm qua QuestLog (bỏ các nhiệm vụ phụ như điện, quay về sảnh).</summary>
    private static void CountTasks(out int done, out int total)
    {
        done = total = 0;
        if (QuestLog.Instance == null) return;
        foreach (Quest q in QuestLog.Instance.Quests)
        {
            if (q.id == ReturnQuestId || q.id.StartsWith("restore_power")) continue;
            done += q.current;
            total += q.target;
        }
    }

    // ================================================================ THUA

    private bool localDead;

    private void OnPlayerDied()
    {
        if (ended || localDead) return;
        localDead = true;
        GameSession.DeathsThisHouse++;
        // Online: còn đồng đội sống thì chưa kết thúc (xem họ chơi tiếp qua dead cam)
        if (!NetSession.InSession) ended = true;

        // Đồ đang cầm rơi xuống tại chỗ (không biến mất theo xác); người chết không tương tác được gì nữa
        if (playerHealth.TryGetComponent(out PlayerInteract interact))
        {
            interact.DropAll();
            interact.enabled = false;
        }
        if (playerHealth.TryGetComponent(out DoorDragger dragger)) dragger.enabled = false;
        if (playerHealth.TryGetComponent(out InputManager input)) input.enabled = false;
        if (playerHealth.TryGetComponent(out PlayerRestraint restraint)) restraint.ForceRelease();

        StartCoroutine(DeathSequence());
    }

    private IEnumerator DeathSequence()
    {
        // Gom số liệu NGAY lúc chết (trước khi cảnh chết dịch chuyển gì)
        WinStats summary = BuildSummary();
        string cause = GameSession.LastDeathCause;
        summary.cause = string.IsNullOrEmpty(cause) ? "Unknown causes" : cause;
        summary.hint = HintFor(cause);

        NetPlayerAvatar.Local?.SetDeathInfo(summary.cause, summary.location); // đồng đội thấy mình chết vì gì, ở đâu
        MonsterBase killer = MonsterBase.LastKiller;

        // Cảnh chết riêng theo quái
        Camera cam = playerHealth.TryGetComponent(out PlayerLook look) ? look.cam : Camera.main;
        yield return DeathCinematic.Play(playerHealth.transform, cam, killer, deathCamTime);

        // Online: còn người sống -> dead cam, quái tiếp tục săn; biên bản chỉ hiện khi CẢ ĐỘI đã chết
        if (NetSession.InSession && !AllPlayersDead())
        {
            ResumeKiller(killer);
            ClearDeathOverlay();
            Spectator.Begin(cam);
            while (!ended && !AllPlayersDead()) yield return null;
            Spectator.End();
            if (ended) yield break; // đồng đội làm xong việc và rời nhà: cả đội thắng (Win() hiện màn hình thắng)
        }

        // Online: đồng đội có thể đã làm thêm việc sau khi mình chết -> số liệu lấy lúc cả đội gục
        if (NetSession.InSession)
        {
            WinStats final = BuildSummary();
            final.cause = summary.cause;
            final.location = summary.location;
            final.hint = summary.hint;
            summary = final;
        }
        ended = true;
        GameSession.JobsFailed++;
        GameSession.OnRunFailed(); // kiểu "run": cả đội gục = hết lượt, quay lại level 1
        summary.casualties = Casualties(summary);
        FreezeWorld(monstersToo: true);
        CursorLockManager.SetLocked(false);
        EndScreen.ShowLose(summary, endScreenAudio, ReturnToTruck, MainMenu);
    }

    /// <summary>Mình đã chết và (online) mọi đồng đội còn trong phòng cũng đã chết.</summary>
    private bool AllPlayersDead()
    {
        if (!localDead) return false;
        if (!NetSession.InSession) return true;
        foreach (NetPlayerAvatar a in NetPlayerAvatar.AllAvatars)
            if (a != null && a.IsSpawned && !a.IsOwner && !a.IsDead) return false;
        return true;
    }

    /// <summary>Danh sách người chết + lý do + nơi (mình trước, rồi đồng đội theo thứ tự vào phòng).</summary>
    private static System.Collections.Generic.List<Casualty> Casualties(WinStats me)
    {
        var list = new System.Collections.Generic.List<Casualty>();
        NetPlayerAvatar local = NetPlayerAvatar.Local;
        list.Add(new Casualty { name = local != null ? local.PlayerName + " (you)" : "Renovation contractor (you)", cause = me.cause, location = me.location, isLocal = true });
        if (!NetSession.InSession) return list;
        var others = new System.Collections.Generic.List<NetPlayerAvatar>();
        foreach (NetPlayerAvatar a in NetPlayerAvatar.AllAvatars) if (a != null && a.IsSpawned && !a.IsOwner) others.Add(a);
        others.Sort((x, y) => x.OwnerClientId.CompareTo(y.OwnerClientId));
        foreach (NetPlayerAvatar a in others)
        {
            string c = a.DeathCause;
            list.Add(new Casualty { name = a.PlayerName, cause = string.IsNullOrEmpty(c) ? "Unknown causes" : c, location = string.IsNullOrEmpty(a.DeathLocation) ? "Unknown" : a.DeathLocation });
        }
        return list;
    }

    /// <summary>Cảnh chết dừng con quái vừa giết mình - online thì cho nó săn tiếp những người còn lại.</summary>
    private static void ResumeKiller(MonsterBase killer)
    {
        if (killer == null) return;
        killer.enabled = true;
        if (killer.TryGetComponent(out UnityEngine.AI.NavMeshAgent a) && a.isOnNavMesh) a.isStopped = false;
    }

    /// <summary>Bỏ màn đen của cảnh chết + bật lại HUD chữ (để dead cam nhìn được).</summary>
    private static void ClearDeathOverlay()
    {
        GameObject fx = GameObject.Find("DeathFx");
        if (fx != null) Destroy(fx);
        if (ScreenOverlay.Instance != null)
            foreach (Canvas cv in ScreenOverlay.Instance.GetComponentsInChildren<Canvas>(true)) cv.enabled = true;
    }

    private static string HintFor(string cause)
    {
        if (string.IsNullOrEmpty(cause)) return "";
        string c = cause.ToLowerInvariant();
        if (c.Contains("cat") || c.Contains("biscuit")) return "Tip: pet the cat until it purrs, then stop. Mash SPACE if it grabs you.";
        if (c.Contains("dark")) return "Tip: stay in the light, shine your flashlight at it, and reset the fuse box.";
        if (c.Contains("blind") || c.Contains("worker")) return "Tip: crouch to stay quiet, throw things to lure him away, or hide in a wardrobe.";
        if (c.Contains("shark")) return "Tip: when you get hurt you bleed - hide in a wardrobe (there is always one in the entrance room) until it stops. Don't run while bleeding.";
        return "";
    }

    // ================================================================ Chung

    /// <summary>Dừng người chơi và quái (màn hình kết thúc đang hiện).</summary>
    private void FreezeWorld(bool monstersToo = true)
    {
        HouseClock.Instance?.Stop(); // màn kết thúc: đồng hồ ca làm dừng
        if (playerHealth != null)
        {
            if (playerHealth.TryGetComponent(out InputManager input)) input.enabled = false;
            if (playerHealth.TryGetComponent(out PlayerInteract interact)) interact.enabled = false;
        }
        foreach (MonsterBase m in monstersToo ? MonsterBase.All.ToArray() : new MonsterBase[0])
        {
            if (m == null) continue;
            if (m.TryGetComponent(out UnityEngine.AI.NavMeshAgent a) && a.isOnNavMesh) a.isStopped = true;
            m.enabled = false;
        }
        ScreenOverlay.Instance.HideStruggle();
        ScreenOverlay.Instance.SetHint(null);
    }

    /// <summary>
    /// Về lại xe tải công ty (chọn hợp đồng tiếp). Online: host đưa cả phòng về; client chờ host.
    /// Không có scene xe tải (bản cũ) thì như "Next House".
    /// </summary>
    public void ReturnToTruck()
    {
        if (!Application.CanStreamedLevelBeLoaded(LobbyDirector.SceneName)) { NextHouse(); return; }
        GameSession.LastDeathCause = null;
        GameSession.PendingSeed = null;
        GameSession.PendingDifficulty = null;
        if (NetSession.InSession)
        {
            if (NetSession.IsHost) NetSession.ReturnToLobby();
            else ScreenOverlay.Instance?.Toast("Waiting for the host to drive everyone back...", 3f);
            return;
        }
        LoadingScreen.Load(LobbyDirector.SceneName, levelIntro: false);
    }

    public void Restart()
    {
        if (restartSameHouse && levelGenerator != null)
        {
            GameSession.PendingSeed = levelGenerator.Seed;
            GameSession.PendingDifficulty = levelGenerator.Difficulty;
        }
        GameSession.LastDeathCause = null;
        ReloadScene();
    }

    public void NextHouse()
    {
        GameSession.PendingSeed = null; // nhà mới
        if (levelGenerator != null)
            GameSession.PendingDifficulty = Mathf.Clamp01(levelGenerator.Difficulty + difficultyStepPerHouse);
        GameSession.LastDeathCause = null;
        GameSession.DeathsThisHouse = 0;
        GameSession.LevelNumber++; // màn tiếp theo
        if (GameSession.ActiveLevel > 0) // lượt chơi: nhà kế tiếp theo LevelPlan
        {
            GameSession.ActiveLevel = GameSession.NextLevel;
            GameSession.JobLevel = LevelPlan.JobLevelFor(GameSession.ActiveLevel);
            GameSession.PendingDifficulty = LevelPlan.Get(GameSession.ActiveLevel).difficulty;
        }
        ReloadScene();
    }

    public void MainMenu()
    {
        if (NetSession.InSession) { NetSession.LeaveToMenu(); return; } // online: rời phòng rồi về menu
        GameSession.LastDeathCause = null;
        GameSession.DeathsThisHouse = 0;
        GameSession.PendingSeed = null;
        GameSession.PendingDifficulty = null;
        GameSession.EndShift();
        GameSession.LevelNumber = 1;
        LoadingScreen.Load(mainMenuScene, levelIntro: false);
    }

    private static void ReloadScene()
    {
        // Online: chơi lại / nhà mới cùng nhau chưa hỗ trợ (Docs/NETWORKING.md) -> rời phòng về menu
        if (NetSession.InSession) { NetSession.LeaveToMenu(); return; }
        Scene s = SceneManager.GetActiveScene();
        if (s.buildIndex >= 0) LoadingScreen.Load(s.buildIndex, levelIntro: true);
        else LoadingScreen.Load(s.path, levelIntro: true); // scene phải nằm trong Build Settings
    }
}
