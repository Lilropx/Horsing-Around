using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unity.Netcode;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Phiên chơi nhiều người (co-op qua Internet bằng mã phòng). Sống suốt game (DontDestroyOnLoad).
///  - Host: tạo phòng (Multiplayer Services + Relay), seed / độ khó nhà ghi vào session property,
///    rồi tải scene level qua NGO (client tự theo).
///  - Client: vào phòng bằng mã, đọc seed từ session -> LevelGenerator sinh đúng căn nhà của host.
///  - Rời phòng: ISession.LeaveAsync (KHÔNG gọi NetworkManager.Shutdown - session tự lo), về Main Menu.
/// Netcode (NetworkManager.StartHost / StartClient) do default network handler của session khởi động.
/// Xem Docs/NETWORKING.md.
/// </summary>
public class NetSession : MonoBehaviour
{
    public const int MaxPlayers = 6;
    private const string SeedKey = "seed";
    private const string DiffKey = "diff";
    private const string LevelKey = "lvl";
    private const string LevelScene = "ProcGenTest";
    private const string LobbyScene = LobbyDirector.SceneName;
    private const string MenuScene = "Main Menu";

    public static NetSession Instance { get; private set; }

    /// <summary>Đang ở trong một phòng online (host hoặc client).</summary>
    public static bool InSession => Instance != null && Instance.session != null;
    /// <summary>Máy này là host (giữ AI quái, nhiệm vụ...).</summary>
    public static bool IsHost => InSession && Instance.session.IsHost;
    /// <summary>Máy này chỉ là client: không tự sinh quái, chỉ thấy quái của host.</summary>
    public static bool IsClientOnly => InSession && !Instance.session.IsHost;
    /// <summary>Mã phòng để bạn bè nhập.</summary>
    public static string JoinCode => InSession ? Instance.session.Code : null;
    public static int PlayerCount => InSession ? Instance.session.PlayerCount : 0;
    public static string SessionId => InSession ? Instance.session.Id : null;

    /// <summary>Seed + độ khó căn nhà của phòng (null khi chưa biết).</summary>
    public static int? Seed { get; private set; }
    public static float? Difficulty { get; private set; }

    /// <summary>Thông báo để menu hiện (vd. "Host đã rời phòng").</summary>
    public static string LastMessage;

    /// <summary>Đang tạo / vào phòng (menu khoá nút).</summary>
    public static bool Busy { get; private set; }

    public static event Action<string> StatusChanged;

    private ISession session;
    private bool leaving;
    private static bool servicesReady;

    // ================================================================ Khởi tạo

    public static NetSession Ensure()
    {
        if (Instance != null) return Instance;
        var go = new GameObject("NetSession");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<NetSession>();
        go.AddComponent<NetWorldHost>();
        go.AddComponent<NetWorld>();
        go.AddComponent<ProximityVoice>();
        go.AddComponent<NetHUD>();
        return Instance;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Instance = null;
        Seed = null;
        Difficulty = null;
        LastMessage = null;
        Busy = false;
        servicesReady = false;
        StatusChanged = null;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
        UnhookNetworkManager();
    }

    private static void Status(string s)
    {
        StatusChanged?.Invoke(s);
    }

    /// <summary>Cài đặt > AUDIO > DEVICES: bật dịch vụ + Vivox (không vào phòng) để liệt kê micro / loa. Không có mạng thì thôi.</summary>
    public static async Task PrepareVoiceDevicesAsync()
    {
        try
        {
            NetSession s = Ensure();
            await EnsureServicesAsync();
            ProximityVoice v = s.GetComponent<ProximityVoice>();
            if (v != null) await v.InitDevicesAsync();
        }
        catch (System.Exception e) { Debug.Log("[NetSession] Voice devices unavailable (offline?): " + e.Message); }
    }

    /// <summary>UGS + đăng nhập ẩn danh. Mỗi tiến trình 1 profile riêng để 2 bản game trên cùng máy không trùng tài khoản.</summary>
    private static async Task EnsureServicesAsync()
    {
        if (servicesReady && AuthenticationService.Instance.IsSignedIn) return;
        if (UnityServices.State == ServicesInitializationState.Uninitialized)
        {
            string profile = "p" + System.Diagnostics.Process.GetCurrentProcess().Id;
            await UnityServices.InitializeAsync(new InitializationOptions().SetProfile(profile));
        }
        while (UnityServices.State == ServicesInitializationState.Initializing) await Task.Yield();
        if (!AuthenticationService.Instance.IsSignedIn)
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
        servicesReady = true;
    }

    /// <summary>NetworkManager (+ UnityTransport) dựng từ prefab Resources/Net/NetworkManager, đăng ký prefab mạng.</summary>
    private void EnsureNetworkManager()
    {
        if (NetworkManager.Singleton == null)
        {
            var prefab = Resources.Load<GameObject>("Net/NetworkManager");
            if (prefab == null) throw new Exception("Thiếu Resources/Net/NetworkManager (chạy Tools > Horsing Around > Build Net Prefabs)");
            GameObject nmGo = Instantiate(prefab);
            nmGo.name = "NetworkManager";
            DontDestroyOnLoad(nmGo);
        }

        NetworkManager nm = NetworkManager.Singleton;
        if (!nm.IsListening)
        {
            // Khác code mạng (khác bản build) -> NGO từ chối ngay lúc kết nối, không vào được rồi đọc lệch dữ liệu
            nm.NetworkConfig.ProtocolVersion = NetProtocol.Version;
            foreach (string p in new[] { "Net/NetPlayer", "Net/NetMonsterProxy" })
            {
                var prefab = Resources.Load<GameObject>(p);
                if (prefab != null && !HasPrefab(nm, prefab)) nm.AddNetworkPrefab(prefab);
            }
        }
        HookNetworkManager();
    }

    private static bool HasPrefab(NetworkManager nm, GameObject prefab)
    {
        foreach (NetworkPrefab np in nm.NetworkConfig.Prefabs.Prefabs)
            if (np.Prefab == prefab) return true;
        return false;
    }

    private bool hooked;

    private void HookNetworkManager()
    {
        if (hooked || NetworkManager.Singleton == null) return;
        NetworkManager.Singleton.OnClientDisconnectCallback += OnClientDisconnect;
        NetworkManager.Singleton.OnClientConnectedCallback += OnClientConnected;
        hooked = true;
    }

    private void UnhookNetworkManager()
    {
        if (!hooked || NetworkManager.Singleton == null) return;
        NetworkManager.Singleton.OnClientDisconnectCallback -= OnClientDisconnect;
        NetworkManager.Singleton.OnClientConnectedCallback -= OnClientConnected;
        hooked = false;
    }

    // ================================================================ Host / Join

    /// <summary>Tạo phòng và đưa cả phòng vào căn nhà mới. Lỗi thì trả về thông báo (null = thành công).</summary>
    public async Task<string> HostAsync()
    {
        if (Busy || InSession) return "Already in a room";
        Busy = true;
        LastMessage = null;
        try
        {
            Status("Signing in...");
            await EnsureServicesAsync();
            EnsureNetworkManager();

            int seed = Environment.TickCount & 0x7FFFFFFF;
            float diff = 0.3f;
            var options = new SessionOptions
            {
                MaxPlayers = MaxPlayers,
                IsPrivate = true, // chỉ vào bằng mã
                SessionProperties = new Dictionary<string, SessionProperty>
                {
                    { SeedKey, new SessionProperty(seed.ToString()) },
                    { DiffKey, new SessionProperty(diff.ToString(System.Globalization.CultureInfo.InvariantCulture)) },
                },
            }.WithRelayNetwork();

            Status("Creating room...");
            session = await MultiplayerService.Instance.CreateSessionAsync(options);
            HookSession();
            ApplyHouse(seed, diff);
            Status("Room " + session.Code);

            StartVoice();
            // Cả phòng lên xe tải công ty chờ nhau (client đang / sẽ kết nối tự tải theo); host chọn hợp đồng rồi lái tới nhà
            NetworkManager.Singleton.SceneManager.LoadScene(Application.CanStreamedLevelBeLoaded(LobbyScene) ? LobbyScene : LevelScene, LoadSceneMode.Single);
            return null;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[NetSession] Host failed: " + e);
            await SafeLeave();
            return Friendly(e);
        }
        finally { Busy = false; }
    }

    /// <summary>Vào phòng bằng mã. Scene do host đồng bộ sang. Lỗi thì trả về thông báo.</summary>
    public async Task<string> JoinAsync(string code)
    {
        if (Busy || InSession) return "Already in a room";
        everConnected = false;
        code = (code ?? "").Trim().ToUpperInvariant();
        if (code.Length == 0) return "Enter a room code";
        Busy = true;
        LastMessage = null;
        try
        {
            Status("Signing in...");
            await EnsureServicesAsync();
            EnsureNetworkManager();
            // Seed chưa biết: LevelGenerator ở client chờ tới khi có (xem WaitingForSeed)
            Seed = null;
            Difficulty = null;

            Status("Joining " + code + "...");
            session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
            HookSession();
            ReadHouseFromSession();
            Status("Joined " + code);
            StartVoice();
            return null;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[NetSession] Join failed: " + e);
            await SafeLeave();
            return Friendly(e);
        }
        finally { Busy = false; }
    }

    /// <summary>Client đã kết nối nhưng chưa đọc được seed: LevelGenerator phải chờ.</summary>
    public static bool WaitingForSeed => Instance != null && !Seed.HasValue &&
                                          (Busy || InSession) && NetworkManager.Singleton != null &&
                                          NetworkManager.Singleton.IsClient && !NetworkManager.Singleton.IsHost;

    private void ReadHouseFromSession()
    {
        if (session?.Properties == null) return;
        if (session.Properties.TryGetValue(SeedKey, out SessionProperty sp) && int.TryParse(sp.Value, out int s))
        {
            float d = 0.3f;
            if (session.Properties.TryGetValue(DiffKey, out SessionProperty dp))
                float.TryParse(dp.Value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out d);
            if (session.Properties.TryGetValue(LevelKey, out SessionProperty lp) && int.TryParse(lp.Value, out int lv)) GameSession.ApplyNetLevel(lv);
            ApplyHouse(s, d);
        }
    }

    private static void ApplyHouse(int seed, float diff)
    {
        Seed = seed;
        Difficulty = diff;
    }

    private void HookSession()
    {
        if (session == null) return;
        session.RemovedFromSession += OnRemoved;
        session.Deleted += OnRemoved;
    }

    private void UnhookSession()
    {
        if (session == null) return;
        session.RemovedFromSession -= OnRemoved;
        session.Deleted -= OnRemoved;
    }

    private void OnRemoved()
    {
        if (leaving) return;
        LostConnection("The room was closed");
    }

    private void OnClientDisconnect(ulong clientId)
    {
        if (leaving || session == null || NetworkManager.Singleton == null) return;
        // Client: mất kết nối tới host (host thoát, rớt mạng)
        if (!session.IsHost && clientId == NetworkManager.Singleton.LocalClientId)
        {
            // Bị đá ra ngay khi đang vào (chưa từng kết nối xong): gần như chắc chắn khác phiên bản game
            LostConnection(everConnected
                ? "Lost connection to the host"
                : "Couldn't join: the host is running a different version of the game. Make sure everyone has the same build.");
        }
    }

    private bool everConnected;

    private void OnClientConnected(ulong clientId)
    {
        if (NetworkManager.Singleton != null && clientId == NetworkManager.Singleton.LocalClientId) everConnected = true;
    }

    private void LostConnection(string why)
    {
        LastMessage = why;
        LeaveToMenu();
    }

    // ================================================================ Rời phòng

    /// <summary>Rời phòng (nếu đang ở) rồi về Main Menu.</summary>
    public static void LeaveToMenu()
    {
        if (Instance == null) { LoadMenu(); return; }
        _ = Instance.LeaveToMenuAsync();
    }

    private async Task LeaveToMenuAsync()
    {
        if (leaving) return;
        leaving = true;
        try { await SafeLeave(); }
        finally
        {
            leaving = false;
            LoadMenu();
        }
    }

    private static void LoadMenu()
    {
        Time.timeScale = 1f;
        AudioListener.pause = false;
        GameSession.PendingSeed = null;
        GameSession.PendingDifficulty = null;
        GameSession.EndShift();
        GameSession.LevelNumber = 1;
        LoadingScreen.Load(MenuScene, levelIntro: false);
    }

    private async Task SafeLeave()
    {
        ProximityVoice voice = GetComponent<ProximityVoice>();
        if (voice != null) await voice.StopAsync();

        ISession s = session;
        UnhookSession();
        session = null;
        Seed = null;
        Difficulty = null;
        if (s != null)
        {
            try { await s.LeaveAsync(); }
            catch (Exception e) { Debug.LogWarning("[NetSession] Leave: " + e.Message); }
        }
        Status(null);
    }

    private void OnApplicationQuit()
    {
        leaving = true;
        if (session != null)
        {
            try { session.LeaveAsync(); } catch { }
        }
    }

    private void StartVoice()
    {
        ProximityVoice voice = GetComponent<ProximityVoice>();
        if (voice != null && session != null) _ = voice.StartAsync("horsing_" + session.Id.Replace("-", ""));
    }

    private static string Friendly(Exception e)
    {
        string m = e.Message ?? "";
        if (e is SessionException se)
        {
            if (m.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0 || se.Error == SessionError.SessionNotFound)
                return "Room not found - check the code";
            if (m.IndexOf("full", StringComparison.OrdinalIgnoreCase) >= 0) return "The room is full";
        }
        if (m.IndexOf("project", StringComparison.OrdinalIgnoreCase) >= 0 &&
            m.IndexOf("not", StringComparison.OrdinalIgnoreCase) >= 0)
            return "Online services are not enabled for this project (see Docs/NETWORKING.md)";
        return "Connection failed: " + (m.Length > 120 ? m.Substring(0, 120) + "..." : m);
    }

    // ================================================================ Tiện ích cho gameplay

    /// <summary>Gọi từ LevelGenerator: online thì dùng seed của phòng.</summary>
    public static bool TryGetHouse(out int seed, out float difficulty)
    {
        seed = Seed ?? 0;
        difficulty = Difficulty ?? 0.3f;
        return InSession && Seed.HasValue;
    }

    /// <summary>Client vừa vào: thử đọc lại seed (session property có thể đến sau khi NGO đã tải scene).</summary>
    public static void RefreshHouse()
    {
        if (Instance != null && Instance.session != null && !Seed.HasValue) Instance.ReadHouseFromSession();
    }

    public static bool IsLevelScene(Scene s) => s.name == LevelScene;
    public static bool IsLobbyScene(Scene s) => s.name == LobbyScene;
    /// <summary>Scene có người chơi đi lại (nhà hoặc xe tải): spawn capsule, đồng bộ đồ vật.</summary>
    public static bool IsGameScene(Scene s) => IsLevelScene(s) || IsLobbyScene(s);
    public static string LevelSceneName => LevelScene;

    // ================================================================ Xe tải <-> căn nhà (online)

    /// <summary>Host: nhận hợp đồng -> báo căn nhà cho mọi người (+ lưu vào phòng cho người vào sau) -> cả phòng vào nhà.</summary>
    public static void StartJob(int seed, float difficulty, int level = 1)
    {
        if (!IsHost || NetworkManager.Singleton == null) return;
        ApplyHouse(seed, difficulty);
        GameSession.ApplyNetLevel(Mathf.Max(1, level)); // JobLevel + level cốt truyện (LevelPlan)
        Instance.SaveHouseProperties(seed, difficulty);
        NetWorld.BroadcastContract(seed, difficulty, GameSession.NetLevelPacked);
        DriveCutscene.Begin(seed, difficulty, LevelScene); // client bắt đầu chiếu khi nhận hợp đồng
        Ensure().StartCoroutine(LoadLevelSoon());
    }

    /// <summary>Cho phim chuyển cảnh chạy được một nhịp rồi mới nạp nhà (nạp scene làm khựng hình).</summary>
    private static System.Collections.IEnumerator LoadLevelSoon()
    {
        yield return new WaitForSecondsRealtime(1.1f);
        if (IsHost && NetworkManager.Singleton != null) NetworkManager.Singleton.SceneManager.LoadScene(LevelScene, LoadSceneMode.Single);
    }

    /// <summary>Host: cả phòng về lại xe tải (xong việc / cả đội gục).</summary>
    public static void ReturnToLobby()
    {
        if (!IsHost || NetworkManager.Singleton == null) return;
        Ensure().StartCoroutine(LoadLobbyRetrying());
    }

    /// <summary>NGO từ chối nạp scene khi đang có sự kiện scene khác (vd client vừa đồng bộ xong) -> thử lại vài lần.</summary>
    private static System.Collections.IEnumerator LoadLobbyRetrying()
    {
        for (int i = 0; i < 20; i++)
        {
            if (!IsHost || NetworkManager.Singleton == null || NetworkManager.Singleton.SceneManager == null) yield break;
            SceneEventProgressStatus st = NetworkManager.Singleton.SceneManager.LoadScene(LobbyScene, LoadSceneMode.Single);
            if (st == SceneEventProgressStatus.Started) yield break;
            Debug.Log($"[NetSession] Về xe tải: {st}, thử lại...");
            yield return new WaitForSecondsRealtime(0.5f);
        }
    }

    /// <summary>Client: host vừa nhận hợp đồng (trước khi chuyển scene).</summary>
    public static void ApplyHouseFromHost(int seed, float difficulty) => ApplyHouse(seed, difficulty);

    private async void SaveHouseProperties(int seed, float difficulty)
    {
        try
        {
            IHostSession h = session?.AsHost();
            if (h == null) return;
            h.SetProperty(SeedKey, new SessionProperty(seed.ToString()));
            h.SetProperty(DiffKey, new SessionProperty(difficulty.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            h.SetProperty(LevelKey, new SessionProperty(GameSession.NetLevelPacked.ToString()));
            await h.SavePropertiesAsync();
        }
        catch (Exception e) { Debug.LogWarning("[NetSession] Lưu nhà vào phòng: " + e.Message); }
    }
}
