using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Phần việc của HOST trong căn nhà online:
///  - Spawn capsule (NetPlayer) cho mỗi người chơi khi máy họ đã tải xong scene level
///    (OnSceneEvent LoadComplete khi cả phòng vào nhà, SynchronizeComplete khi vào muộn). Capsule huỷ theo scene.
///  - Spawn NetMonsterProxy cho mỗi con quái (kể cả đang ngủ) để client thấy quái của host.
/// Nằm trên object NetSession (sống suốt game), chỉ làm việc khi máy này là host và đang ở scene level.
/// </summary>
public class NetWorldHost : MonoBehaviour
{
    private NetworkManager hookedManager;
    private readonly Dictionary<MonsterBase, NetMonsterProxy> proxies = new Dictionary<MonsterBase, NetMonsterProxy>();
    private float scanTimer;

    private bool Active
    {
        get
        {
            NetworkManager nm = NetworkManager.Singleton;
            return nm != null && nm.IsServer && nm.IsListening && NetSession.IsGameScene(SceneManager.GetActiveScene());
        }
    }

    private void Update()
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm != hookedManager) Hook(nm);
        if (!Active)
        {
            if (proxies.Count > 0) proxies.Clear();
            readyClients.Clear();
            return;
        }

        retargetTimer -= Time.deltaTime;
        if (retargetTimer <= 0f)
        {
            retargetTimer = 0.25f;
            RetargetMonsters();
        }

        scanTimer -= Time.unscaledDeltaTime;
        if (scanTimer > 0f) return;
        scanTimer = 0.5f;

        // Lưới an toàn: host + client đã báo tải xong scene mà chưa có capsule thì spawn
        readyClients.Add(nm.LocalClientId);
        readyClients.RemoveWhere(id => !nm.ConnectedClients.ContainsKey(id));
        foreach (ulong id in readyClients) EnsureAvatar(id);
        ScanMonsters();
    }

    private void Hook(NetworkManager nm)
    {
        if (hookedManager != null && hookedManager.SceneManager != null)
            hookedManager.SceneManager.OnSceneEvent -= OnSceneEvent;
        hookedManager = nm;
        if (nm != null && nm.SceneManager != null) nm.SceneManager.OnSceneEvent += OnSceneEvent;
        // SceneManager chỉ có sau khi NetworkManager khởi động: Update sẽ hook lại khi nó xuất hiện
        if (nm != null && nm.SceneManager == null) hookedManager = null;
    }

    private void OnDestroy()
    {
        if (hookedManager != null && hookedManager.SceneManager != null)
            hookedManager.SceneManager.OnSceneEvent -= OnSceneEvent;
    }

    private void OnSceneEvent(SceneEvent e)
    {
        if (!Active) return;
        if (e.SceneEventType == SceneEventType.LoadComplete || e.SceneEventType == SceneEventType.SynchronizeComplete)
        {
            readyClients.Add(e.ClientId);
            EnsureAvatar(e.ClientId);
        }
    }

    private readonly HashSet<ulong> readyClients = new HashSet<ulong>();

    private void EnsureAvatar(ulong clientId)
    {
        NetworkManager nm = NetworkManager.Singleton;
        if (nm == null || !nm.ConnectedClients.TryGetValue(clientId, out NetworkClient client)) return;
        if (client.PlayerObject != null && client.PlayerObject.IsSpawned) return;

        var prefab = Resources.Load<GameObject>("Net/NetPlayer");
        if (prefab == null) return;
        Vector3 pos = Vector3.zero;
        PlayerMotor host = FindFirstObjectByType<PlayerMotor>();
        if (host != null) pos = host.transform.position; // ai cũng xuất phát ở phòng đầu
        GameObject go = Instantiate(prefab, pos, Quaternion.identity);
        go.GetComponent<NetworkObject>().SpawnAsPlayerObject(clientId, destroyWithScene: true);
    }

    private float retargetTimer;
    private readonly List<MonsterBase> monsterBuffer = new List<MonsterBase>();

    /// <summary>
    /// Mỗi quái nhắm người chơi gần nhất (host, người chơi + capsule client). Đang đuổi / tấn công (ThreatLevel >= 0.5)
    /// thì giữ người cũ trừ khi người đó chết / rời phòng. Quái có ưu tiên riêng (cá mập: người chảy máu) thì theo ưu tiên.
    /// </summary>
    private void RetargetMonsters()
    {
        PlayerMotor local = FindFirstObjectByType<PlayerMotor>();
        if (local != null) LocalPlayerTarget.For(local.transform); // host luôn là một mục tiêu

        monsterBuffer.Clear();
        monsterBuffer.AddRange(FindObjectsByType<MonsterBase>(FindObjectsInactive.Exclude, FindObjectsSortMode.None));
        foreach (MonsterBase m in monsterBuffer)
        {
            if (m == null || !m.enabled) continue; // đang ngủ: không cần nhắm ai

            PlayerTarget preferred = m.PreferredTarget();
            if (preferred != null) { m.SetTarget(preferred); continue; }

            PlayerTarget cur = m.Target;
            bool curValid = cur != null && cur.IsAlive && PlayerTarget.All.Contains(cur);
            // Người đang bị săn chui vào tủ mà còn người khác ở ngoài: chuyển sang người ở ngoài
            if (curValid && cur.IsHidden && PlayerTarget.Nearest(m.transform.position, true, true) is PlayerTarget open && !open.IsHidden)
            {
                m.SetTarget(open);
                continue;
            }
            if (curValid && m.ThreatLevel >= 0.5f) continue; // đang săn người này

            PlayerTarget near = PlayerTarget.Nearest(m.transform.position, true, true);
            if (near == null || near == cur) continue;
            if (!curValid)
            {
                m.SetTarget(near);
                continue;
            }
            float dNear = Vector3.Distance(near.Position, m.transform.position);
            float dCur = Vector3.Distance(cur.Position, m.transform.position);
            if (dNear + 3f < dCur) m.SetTarget(near); // chênh đủ xa mới đổi (không giật qua lại)
        }
    }

    private void ScanMonsters()
    {
        // Bỏ proxy của quái đã mất
        var gone = new List<MonsterBase>();
        foreach (KeyValuePair<MonsterBase, NetMonsterProxy> kv in proxies)
            if (kv.Key == null || kv.Value == null || !kv.Value.IsSpawned) gone.Add(kv.Key);
        foreach (MonsterBase m in gone) proxies.Remove(m);

        var prefab = Resources.Load<GameObject>("Net/NetMonsterProxy");
        if (prefab == null) return;
        // Cả quái đang ngủ (component tắt) cũng phải hiện cho client thấy
        foreach (MonsterBase m in FindObjectsByType<MonsterBase>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (m == null || proxies.ContainsKey(m)) continue;
            GameObject go = Instantiate(prefab, m.transform.position, m.transform.rotation);
            var proxy = go.GetComponent<NetMonsterProxy>();
            proxy.Bind(m);
            go.GetComponent<NetworkObject>().Spawn(destroyWithScene: true);
            proxies[m] = proxy;
        }
    }
}
