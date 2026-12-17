using TMPro;
using UnityEngine;

/// <summary>
/// Xe tải công ty (phòng chờ giữa các căn nhà). Người chơi đứng chờ, nghịch đồ, rồi:
///  1. Chọn 1 trong 3 hợp đồng trên bảng (căn nhà theo seed, độ nguy hiểm, tiền công ước tính).
///  2. Kéo cần "LÁI XE" -> vào căn nhà đã chọn.
/// Chơi đơn: chạy ngay. Online: chỉ host chọn / kéo cần; client thấy lựa chọn của host (NetWorld LobbyState)
/// và cả phòng cùng vào nhà (NetSession.StartJob). Xong việc -> GameFlow đưa mọi người về lại xe tải.
/// </summary>
public class LobbyDirector : MonoBehaviour
{
    public const string SceneName = "Lobby";

    public struct Contract
    {
        public int seed;
        public float difficulty;
        /// <summary>Căn nhà cốt truyện (LevelPlan, 1..10); 0 = hợp đồng tự do.</summary>
        public int level;
        public LevelPlan.Recipe Recipe => LevelPlan.Get(level);
        public string House => Recipe?.house ?? GameSession.HouseName(seed);
        public string Danger => difficulty < 0.25f ? "LOW" : difficulty < 0.5f ? "MEDIUM" : "HIGH";
        /// <summary>Ước tính (tiền thật = tổng nhiệm vụ của căn nhà sinh ra).</summary>
        public int EstimatedPay => Recipe != null ? Recipe.pay : Mathf.RoundToInt((110f + difficulty * 420f) / 10f) * 10;
    }

    /// <summary>
    /// Lượt chơi vô hạn: chỉ có MỘT hợp đồng = level kế tiếp (LevelPlan), không chọn độ khó. Các tờ còn lại trên bảng ẩn đi.
    /// Xe tải là trạm nghỉ giữa 2 level: mua đồ ở HauntMart rồi kéo cần lái tiếp.
    /// </summary>
    private void MakeContracts()
    {
        var rng = new System.Random(System.Environment.TickCount ^ (GameSession.JobsDone * 7919));
        LevelPlan.Recipe next = LevelPlan.Get(GameSession.NextLevel);
        for (int i = 0; i < Contracts.Length; i++)
            Contracts[i] = new Contract { seed = rng.Next() & 0x7FFFFFFF, difficulty = next.difficulty, level = next.number };
        Selected = 0;
    }

    /// <summary>Chỉ tờ hợp đồng đầu tiên còn dùng.</summary>
    private const int ActiveCards = 1;

    public static LobbyDirector Instance { get; private set; }

    [SerializeField] private ContractCard[] cards;
    [SerializeField] private TMP_Text whiteboard;
    [SerializeField] private TMP_Text leverSign;

    private static readonly float[] Tiers = { 0.15f, 0.35f, 0.6f };

    public readonly Contract[] Contracts = new Contract[3];
    public int Selected { get; private set; } = 1;
    public Contract Current => Contracts[Mathf.Clamp(Selected, 0, Contracts.Length - 1)];

    private float boardTimer;
    private bool driving;

    private void Awake()
    {
        Instance = this;
        // Xe đang chạy trên đường: cảnh vật ngoài cửa sau trôi lùi theo vòng lặp
        if (GetComponent<TruckDriveLoop>() == null) gameObject.AddComponent<TruckDriveLoop>();
        // Laptop cửa hàng HauntMart trên bàn (giữa radio và máy cà phê)
        ShopComputer.Create(transform, new Vector3(-1.1f, 0.75f, 4.6f), Vector3.right);
        MakeContracts();
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        Time.timeScale = 1f;
        // Xe tải không có nhiệm vụ: ẩn bảng nhiệm vụ của HUD
        QuestHUD hud = FindFirstObjectByType<QuestHUD>();
        if (hud != null) hud.gameObject.SetActive(false);
        if (cards != null)
            for (int i = 0; i < cards.Length; i++)
                if (cards[i] != null) { cards[i].Init(this, i); cards[i].gameObject.SetActive(i < ActiveCards); }
        Refresh();
        if (ScreenOverlay.Instance != null)
            ScreenOverlay.Instance.Toast(NetWorld.IsClient ? $"Welcome aboard! Next job: level {GameSession.NextLevel} - the host pulls the lever."
                                                           : $"Next job: level {GameSession.NextLevel}. Shop on the laptop, then pull the lever to drive", 5f);
    }

    private void Update()
    {
        boardTimer -= Time.unscaledDeltaTime;
        if (boardTimer > 0f) return;
        boardTimer = 1f;
        UpdateWhiteboard();
    }

    // ================================================================ Chọn hợp đồng / lái xe

    public void Select(int index)
    {
        if (index < 0 || index >= Contracts.Length || driving) return;
        Vector3 clickAt = cards != null && index < cards.Length && cards[index] != null ? cards[index].transform.position : transform.position;
        if (NetWorld.IsClient)
        {
            NetSfx.Player(PlayerSfx.LightSwitch, clickAt, 0.6f, 8f);
            NetWorld.RequestLobbySelect(index);
            return;
        }
        Selected = index;
        NetSfx.Player(PlayerSfx.LightSwitch, clickAt, 0.6f, 8f);
        Refresh();
        NetWorld.BroadcastLobbyState(); // host: client thấy cùng lựa chọn
    }

    public bool CanDrive => !NetWorld.IsClient && !driving;

    public void Drive()
    {
        if (driving) return;
        if (NetWorld.IsClient)
        {
            if (ScreenOverlay.Instance != null) ScreenOverlay.Instance.Toast("Only the host can drive the truck", 2f);
            return;
        }
        driving = true;
        Contract c = Current;
        TruckDriveLoop.Instance?.Accelerate();
        GameSession.LevelNumber = GameSession.JobsDone + GameSession.JobsFailed + 1;
        GameSession.ActiveLevel = c.level;
        // Loại việc: căn nhà cốt truyện tự quyết (LevelPlan); việc tự do theo số căn cốt truyện đã xong
        GameSession.JobLevel = LevelPlan.JobLevelFor(Mathf.Max(1, c.level));
        GameSession.DeathsThisHouse = 0;
        if (NetSession.InSession)
        {
            NetSession.StartJob(c.seed, c.difficulty, GameSession.NetLevelPacked);
            return;
        }
        GameSession.PendingSeed = c.seed;
        GameSession.PendingDifficulty = c.difficulty;
        DriveCutscene.PlayAndLoad(NetSession.LevelSceneName, c.seed, c.difficulty); // phim xe tải chạy tới căn nhà
    }

    // ================================================================ Hiển thị

    private void Refresh()
    {
        if (cards != null)
            for (int i = 0; i < cards.Length && i < Contracts.Length; i++)
                if (cards[i] != null) cards[i].Show(Contracts[i], i == Selected);
        if (leverSign != null)
            leverSign.text = $"DRIVE TO\n<b>{Current.House.ToUpperInvariant()}</b>";
        UpdateWhiteboard();
    }

    private void UpdateWhiteboard()
    {
        if (whiteboard == null) return;
        string crew = "You";
        if (NetSession.InSession)
        {
            crew = "";
            foreach (NetPlayerAvatar a in NetPlayerAvatar.AllAvatars)
                if (a != null) crew += (crew.Length > 0 ? ", " : "") + a.PlayerName;
            if (crew.Length == 0) crew = "...";
            crew += $"   ({NetSession.PlayerCount}/{NetSession.MaxPlayers})";
            if (!string.IsNullOrEmpty(NetSession.JoinCode)) crew += $"\nRoom code: <b>{NetSession.JoinCode}</b>";
        }
        whiteboard.text =
            "<b>HAUNTSTEAD RENOVATION CO.</b>\n" +
            $"Jobs done: {GameSession.JobsDone}    Accidents: {GameSession.JobsFailed}\n" +
            $"Earned this shift: ${GameSession.TotalEarned}    Crew funds: <b>${CrewStore.Wallet}</b>\n" +
            StoryLine() +
            $"Crew: {crew}\n\n" +
            "1. Buy gear on the HauntMart laptop\n2. Pull the red lever to drive to the next job";
    }

    private static string StoryLine()
    {
        LevelPlan.Recipe next = LevelPlan.Get(GameSession.NextLevel);
        string name = next.house ?? "a random house";
        return $"Run: next job <b>level {next.number}</b>  -  {name} ({next.stage})\n" +
               (next.unlocks != "-" ? $"<size=80%>Reward: unlocks {next.unlocks}</size>\n\n" : "\n");
    }

    // ================================================================ Online (NetWorld gọi)

    public void WriteNet(Unity.Netcode.FastBufferWriter w)
    {
        w.WriteValueSafe(Selected);
        foreach (Contract c in Contracts)
        {
            w.WriteValueSafe(c.seed);
            w.WriteValueSafe(c.difficulty + c.level * 10f); // level cốt truyện gói vào phần nguyên (độ khó luôn < 1)
        }
        // Ví + kho của đội (cửa hàng HauntMart) - client cần trước khi vào nhà để thùng hàng giống host
        w.WriteValueSafe(CrewStore.Wallet);
        w.WriteValueSafe(CrewStore.Counts.Length);
        foreach (int n in CrewStore.Counts) w.WriteValueSafe(n);
        w.WriteValueSafe(ShopService.LastPurchaseNet ?? "");
    }

    public void ReadNet(int selected, int[] seeds, float[] diffs)
    {
        Selected = selected;
        for (int i = 0; i < Contracts.Length && i < seeds.Length; i++)
        {
            int lv = Mathf.FloorToInt(diffs[i] / 10f);
            Contracts[i] = new Contract { seed = seeds[i], difficulty = diffs[i] - lv * 10f, level = lv };
        }
        Refresh();
    }
}
