using System.Collections.Generic;
using System.Reflection;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// "Bóng" của một con quái do host chạy AI, để client thấy / nghe nó:
///  - Host: bám theo con quái thật (NetworkTransform quyền server), gửi loại quái, đang hiện hay ẩn, độ sâu model
///    (cá mập lặn / trồi), tốc độ + trạng thái Animator, mức đe doạ + đang nhắm ai, âm thanh nó phát (tên clip).
///  - Client: dựng model đúng loại quái từ prefab, GỠ hết AI / va chạm, phát lại âm thanh, chạy MonsterPresence
///    (tiếng gầm + chập đèn khi ở gần người chơi của máy này). Mèo: bấm [E] vuốt -> RPC lên host.
/// </summary>
public class NetMonsterProxy : NetworkBehaviour
{
    [Tooltip("Các prefab quái (tên phải khớp tên prefab mà MonsterDirector sinh ra)")]
    [SerializeField] private GameObject[] monsterPrefabs;

    public static readonly List<NetMonsterProxy> All = new List<NetMonsterProxy>();
    private static readonly Dictionary<MonsterBase, NetMonsterProxy> ByMonster = new Dictionary<MonsterBase, NetMonsterProxy>();

    private readonly NetworkVariable<FixedString64Bytes> kind = new NetworkVariable<FixedString64Bytes>();
    private readonly NetworkVariable<bool> visible = new NetworkVariable<bool>();
    private readonly NetworkVariable<bool> awake = new NetworkVariable<bool>();
    private readonly NetworkVariable<float> modelY = new NetworkVariable<float>();
    private readonly NetworkVariable<float> speed = new NetworkVariable<float>();
    private readonly NetworkVariable<int> animState = new NetworkVariable<int>();
    private readonly NetworkVariable<bool> stunned = new NetworkVariable<bool>(); // bị đồ chống quái làm choáng (vòng sao)
    private StunStars proxyStars;
    private readonly NetworkVariable<float> threat = new NetworkVariable<float>();
    private readonly NetworkVariable<ulong> targetClient = new NetworkVariable<ulong>(ulong.MaxValue);
    private readonly NetworkVariable<FixedString64Bytes> petPrompt = new NetworkVariable<FixedString64Bytes>();

    private static readonly int SpeedHash = Animator.StringToHash("Speed");

    // Host
    private MonsterBase target;
    private Transform targetModel;
    private Renderer[] targetRenderers;
    private NavMeshAgent targetAgent;
    private Animator targetAnimator;

    // Client
    private GameObject visual;
    private Transform visualModel;
    private Animator visualAnimator;
    private bool animatorHasSpeed;
    private RoachRig roachRig;
    private AudioSource voice;
    private readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();

    public MonsterBase Target => target;
    public string Kind => kind.Value.ToString();
    public string PetPrompt => petPrompt.Value.ToString();
    /// <summary>Tư thế / trạng thái quái (NetPose của host khi không có Animator) - cho script hiển thị (IProxyVisual).</summary>
    public int Pose => animState.Value;

    /// <summary>Mức đe doạ đối với người chơi có client id này (ChaseIndicator của client).</summary>
    public float ThreatFor(ulong clientId) => awake.Value && targetClient.Value == clientId ? threat.Value : 0f;

    /// <summary>Host gọi ngay trước Spawn().</summary>
    public void Bind(MonsterBase monster)
    {
        target = monster;
        targetModel = monster.transform.Find("Model");
        targetRenderers = monster.GetComponentsInChildren<Renderer>(true);
        targetAgent = monster.GetComponent<NavMeshAgent>();
        targetAnimator = monster.GetComponentInChildren<Animator>(true);
        transform.SetPositionAndRotation(monster.transform.position, monster.transform.rotation);
        ByMonster[monster] = this;
    }

    public override void OnNetworkSpawn()
    {
        All.Add(this);
        if (IsServer)
        {
            if (target != null) kind.Value = new FixedString64Bytes(PrefabName(target.gameObject.name));
            return;
        }
        kind.OnValueChanged += (_, __) => BuildVisual();
        BuildVisual();
    }

    public override void OnNetworkDespawn()
    {
        All.Remove(this);
        if (target != null) ByMonster.Remove(target);
    }

    private static string PrefabName(string instanceName) => instanceName.Replace("(Clone)", "").Trim();

    private void Update()
    {
        if (!IsSpawned) return;
        if (IsServer) ServerUpdate();
        else ClientUpdate();
    }

    // ================================================================ Host

    private void ServerUpdate()
    {
        if (target == null) { NetworkObject.Despawn(); return; }
        transform.SetPositionAndRotation(target.transform.position, target.transform.rotation);

        bool vis = target.gameObject.activeInHierarchy && AnyRendererOn();
        if (vis != visible.Value) visible.Value = vis;
        if (target.enabled != awake.Value) awake.Value = target.enabled;
        if (targetModel != null && Mathf.Abs(targetModel.localPosition.y - modelY.Value) > 0.02f) modelY.Value = targetModel.localPosition.y;
        float sp = targetAgent != null && targetAgent.enabled ? targetAgent.velocity.magnitude : 0f;
        if (Mathf.Abs(sp - speed.Value) > 0.1f) speed.Value = sp;
        if (targetAnimator != null && targetAnimator.isActiveAndEnabled && targetAnimator.runtimeAnimatorController != null)
        {
            int h = targetAnimator.GetCurrentAnimatorStateInfo(0).fullPathHash;
            if (h != animState.Value) animState.Value = h;
        }
        else if (target.NetPose != animState.Value) animState.Value = target.NetPose;
        if (target.IsStunnedByItem != stunned.Value) stunned.Value = target.IsStunnedByItem;
        float th = target.enabled ? target.ThreatLevel : 0f;
        if (Mathf.Abs(th - threat.Value) > 0.02f) threat.Value = th;
        ulong tc = target.Target != null && !target.Target.IsLocal ? target.Target.ClientId
                 : target.Target != null ? NetworkManager.LocalClientId : ulong.MaxValue;
        if (tc != targetClient.Value) targetClient.Value = tc;
        string prompt = target is BakerCat cat ? cat.PetPrompt : target is SheetLurker lurker ? lurker.PullPrompt : null;
        if (prompt != null)
        {
            var p = new FixedString64Bytes(prompt);
            if (!p.Equals(petPrompt.Value)) petPrompt.Value = p;
        }
    }

    private bool AnyRendererOn()
    {
        if (targetRenderers == null) return true;
        foreach (Renderer r in targetRenderers)
            if (r != null && r.enabled && r.gameObject.activeInHierarchy) return true;
        return false;
    }

    /// <summary>(Host) Quái vừa phát một âm thanh: bóng của nó ở client phát lại.</summary>
    public static void ShareSound(MonsterBase monster, AudioClip clip, float volume)
    {
        if (clip == null || monster == null || !NetWorld.IsHost) return;
        if (!ByMonster.TryGetValue(monster, out NetMonsterProxy p) || p == null || !p.IsSpawned) return;
        p.SoundRpc(new FixedString64Bytes(clip.name), volume);
    }

    /// <summary>(Host) Tiếng bốc từ thư mục Monsters/&lt;quái&gt;/&lt;hành động&gt;: client tự bốc 1 file trong cùng thư mục.</summary>
    public static void ShareFolderSound(MonsterBase monster, string folder, float volume)
    {
        if (string.IsNullOrEmpty(folder) || monster == null || !NetWorld.IsHost) return;
        if (!ByMonster.TryGetValue(monster, out NetMonsterProxy p) || p == null || !p.IsSpawned) return;
        p.SoundRpc(new FixedString64Bytes("@" + folder), volume);
    }

    [Rpc(SendTo.NotServer)]
    private void SoundRpc(FixedString64Bytes clipName, float volume)
    {
        if (voice == null) return;
        string key = clipName.ToString();
        AudioClip c = null;
        if (key.StartsWith("@")) c = AudioLibrary.Pick(key.Substring(1));
        else clips.TryGetValue(key, out c);
        if (c != null) voice.PlayOneShot(c, volume);
    }

    /// <summary>(Client) Đánh trúng quái bằng búa / đồ ném - host trừ máu + choáng.</summary>
    [Rpc(SendTo.Server)]
    public void HitRpc(float damage, Vector3 from, float stun, RpcParams rpcParams = default)
    {
        PlayerTarget who = PlayerTarget.ForClient(rpcParams.Receive.SenderClientId);
        if (who == null || !who.IsAlive || target == null) return;
        if ((who.Position - target.transform.position).sqrMagnitude > 6f * 6f) return; // chặn gói tin bất thường (đánh từ xa)
        target.TakeHit(Mathf.Min(damage, 40f), from, Mathf.Min(stun, 2.5f));
    }

    /// <summary>Hình quái ở máy này (client) - để búa tìm mục tiêu theo khung bao.</summary>
    public GameObject VisualObject => visual;

    /// <summary>(Client) Vuốt mèo.</summary>
    [Rpc(SendTo.Server)]
    public void PetRpc(RpcParams rpcParams = default)
    {
        PlayerTarget who = PlayerTarget.ForClient(rpcParams.Receive.SenderClientId);
        if (who == null || !who.IsAlive) return;
        if (target is GiantRoach roach) { roach.Provoke(who); return; }
        if (target is SheetLurker lurker) { lurker.PullFree(who); return; } // kéo đồng đội ra khỏi tấm phủ
        if (!(target is BakerCat cat) || cat.IsKneading) return; // đang nhào người khác: không đổi người
        cat.SetTarget(who); // mèo quay sang người vừa vuốt
        cat.Pet();
    }

    // ================================================================ Client

    private void BuildVisual()
    {
        if (visual != null || monsterPrefabs == null) return;
        string k = kind.Value.ToString();
        if (string.IsNullOrEmpty(k)) return;
        GameObject prefab = null;
        foreach (GameObject p in monsterPrefabs)
            if (p != null && p.name == k) { prefab = p; break; }
        if (prefab == null) { Debug.LogWarning("[NetMonsterProxy] Không có prefab quái: " + k); return; }

        // Dựng dưới object đang tắt -> Awake / OnEnable của AI không chạy; gỡ hết rồi mới bật
        var holder = new GameObject("ProxyHolder");
        holder.SetActive(false);
        visual = Instantiate(prefab, holder.transform);
        CollectClips(visual);
        Strip(visual);
        visual.transform.SetParent(transform, false);
        visual.transform.localPosition = Vector3.zero;
        visual.transform.localRotation = Quaternion.identity;
        Destroy(holder);
        visual.name = k + "_Visual";

        visualModel = visual.transform.Find("Model");
        visualAnimator = visual.GetComponentInChildren<Animator>(true);
        if (visualAnimator != null)
            foreach (AnimatorControllerParameter p in visualAnimator.parameters)
                if (p.nameHash == SpeedHash && p.type == AnimatorControllerParameterType.Float) animatorHasSpeed = true;

        voice = gameObject.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.spatialBlend = 1f;
        voice.rolloffMode = AudioRolloffMode.Linear;
        voice.minDistance = 1.5f;
        voice.maxDistance = 25f;
        voice.dopplerLevel = 0f;

        // Tiếng gầm + chập đèn khi ở gần người chơi của máy này
        var presence = gameObject.AddComponent<MonsterPresence>();
        presence.ConfigureProxy(k, () => awake.Value && visible.Value, () => threat.Value);
        presence.Setup(1f, k == "Shade");

        if (k == "BakerCat" || k == "GiantRoach" || k == "SheetLurker") AddPetTarget();
        if (k == "GiantRoach")
        {
            Transform m = visual.transform.Find("Model");
            roachRig = (m != null ? m.gameObject : visual).AddComponent<RoachRig>();
        }
    }

    /// <summary>Lấy mọi AudioClip mà script của quái tham chiếu (để phát lại theo tên).</summary>
    private void CollectClips(GameObject go)
    {
        foreach (MonoBehaviour mb in go.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (mb == null) continue;
            for (System.Type t = mb.GetType(); t != null && t != typeof(MonoBehaviour); t = t.BaseType)
            {
                foreach (FieldInfo f in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                {
                    if (f.FieldType == typeof(AudioClip))
                    {
                        if (f.GetValue(mb) is AudioClip c && c != null) clips[c.name] = c;
                    }
                    else if (f.FieldType == typeof(AudioClip[]) && f.GetValue(mb) is AudioClip[] arr)
                    {
                        foreach (AudioClip c in arr) if (c != null) clips[c.name] = c;
                    }
                }
            }
        }
    }

    private void AddPetTarget()
    {
        Bounds b = new Bounds(transform.position, Vector3.zero);
        bool has = false;
        foreach (Renderer r in visual.GetComponentsInChildren<Renderer>(true))
        {
            if (!has) { b = r.bounds; has = true; }
            else b.Encapsulate(r.bounds);
        }
        var col = visual.AddComponent<BoxCollider>();
        col.isTrigger = true;
        col.center = visual.transform.InverseTransformPoint(b.center);
        col.size = has ? b.size + new Vector3(0.1f, 0f, 0.1f) : new Vector3(0.6f, 0.6f, 0.9f);
        int layer = LayerMask.NameToLayer("Interactable");
        if (layer >= 0) visual.layer = layer;
        visual.AddComponent<ProxyPetInteractable>().proxy = this;
    }

    /// <summary>Gỡ mọi thứ không phải hình ảnh: script AI, NavMeshAgent, va chạm, vật lý, âm thanh.</summary>
    private static void Strip(GameObject go)
    {
        // Xoá theo thứ tự phụ thuộc: component nào còn bị component khác [RequireComponent] thì để vòng sau
        for (int pass = 0; pass < 8; pass++)
        {
            Component[] all = go.GetComponentsInChildren<Component>(true);
            bool removed = false;
            foreach (Component c in all)
            {
                if (c == null || !ShouldStrip(c) || IsRequiredByOther(c, all)) continue;
                DestroyImmediate(c);
                removed = true;
            }
            if (!removed) break;
        }
        foreach (Light l in go.GetComponentsInChildren<Light>(true)) l.enabled = false;
    }

    private static bool ShouldStrip(Component c) =>
        (c is MonoBehaviour && !(c is IProxyVisual)) || c is NavMeshAgent || c is NavMeshObstacle || c is Rigidbody ||
        c is Collider || c is AudioSource || c is Joint;

    private static bool IsRequiredByOther(Component c, Component[] all)
    {
        foreach (Component o in all)
        {
            if (o == null || o == c || o.gameObject != c.gameObject) continue;
            foreach (RequireComponent rc in o.GetType().GetCustomAttributes(typeof(RequireComponent), true))
                if (Needs(rc.m_Type0, c) || Needs(rc.m_Type1, c) || Needs(rc.m_Type2, c)) return true;
        }
        return false;
    }

    private static bool Needs(System.Type t, Component c) => t != null && t.IsInstanceOfType(c);

    private void ClientUpdate()
    {
        if (visual == null) { BuildVisual(); if (visual == null) return; }
        if (stunned.Value && proxyStars == null)
        {
            float top = 0.6f;
            foreach (Renderer rr in visual.GetComponentsInChildren<Renderer>()) top = Mathf.Max(top, rr.bounds.max.y - transform.position.y);
            var sg = new GameObject("RepelStars");
            sg.transform.SetParent(transform, false);
            sg.transform.position = transform.position + Vector3.up * Mathf.Clamp(top + 0.15f, 0.6f, 3f);
            proxyStars = sg.AddComponent<StunStars>();
            proxyStars.radius = 0.4f;
            proxyStars.starSize = 0.13f;
        }
        if (proxyStars != null) proxyStars.Showing = stunned.Value && visible.Value;
        if (visual.activeSelf != visible.Value) visual.SetActive(visible.Value);
        if (roachRig != null) roachRig.Pose = animState.Value;
        if (visualModel != null)
        {
            Vector3 p = visualModel.localPosition;
            p.y = Mathf.Lerp(p.y, modelY.Value, Time.deltaTime * 10f);
            visualModel.localPosition = p;
        }
        if (visualAnimator != null && visualAnimator.isActiveAndEnabled && visualAnimator.runtimeAnimatorController != null)
        {
            if (animatorHasSpeed) visualAnimator.SetFloat(SpeedHash, speed.Value, 0.15f, Time.deltaTime);
            int want = animState.Value;
            if (want != 0 && visualAnimator.GetCurrentAnimatorStateInfo(0).fullPathHash != want &&
                !visualAnimator.IsInTransition(0) && visualAnimator.HasState(0, want))
                visualAnimator.CrossFadeInFixedTime(want, 0.15f, 0);
        }
    }
}
