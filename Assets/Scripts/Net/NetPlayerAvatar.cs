using TMPro;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Hình đại diện (capsule) của một người chơi trên mạng. Mỗi máy vẫn điều khiển nhân vật góc nhìn thứ nhất
/// trong scene như chơi đơn; capsule này chỉ là "bóng" của nhân vật đó cho người khác thấy:
///  - Owner: mỗi frame chép vị trí chân, hướng quay, góc ngẩng đầu, đèn pin, trốn / chết từ nhân vật thật;
///    NetworkTransform (AuthorityMode = Owner) gửi đi. Owner không hiện capsule của chính mình.
///  - Máy khác: hiện capsule màu theo người chơi, mặt nạ ngẩng / cúi, đèn pin, tên, chấm sáng khi đang nói (Vivox).
/// </summary>
public class NetPlayerAvatar : NetworkBehaviour
{
    [SerializeField] private Transform body;     // capsule
    [SerializeField] private Transform head;     // khớp ngẩng / cúi (mặt nạ + đèn)
    [SerializeField] private Light flashlight;
    [SerializeField] private TextMeshPro nameTag;
    [SerializeField] private Renderer voiceDot;
    [SerializeField] private Renderer[] tinted;


    // Màu capsule người chơi tự chọn (Main Menu > CO-OP)
    private readonly NetworkVariable<Color> bodyColor =
        new NetworkVariable<Color>(Color.clear, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    private readonly NetworkVariable<FixedString32Bytes> playerName =
        new NetworkVariable<FixedString32Bytes>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    private readonly NetworkVariable<FixedString64Bytes> authId =
        new NetworkVariable<FixedString64Bytes>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    private readonly NetworkVariable<float> pitch =
        new NetworkVariable<float>(0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    private readonly NetworkVariable<bool> flashOn =
        new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    private readonly NetworkVariable<bool> hidden =
        new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    private readonly NetworkVariable<bool> dead =
        new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    // Cho quái (host) biết: trốn ở tủ nào, chảy máu, sanity; cho mọi người biết: món đang cầm trên tay
    private readonly NetworkVariable<int> hideSpotId =
        new NetworkVariable<int>(-1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    private readonly NetworkVariable<bool> bleeding =
        new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    private readonly NetworkVariable<float> sanity01 =
        new NetworkVariable<float>(1f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    private readonly NetworkVariable<int> heldItemId =
        new NetworkVariable<int>(-1, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    private readonly NetworkVariable<bool> stunned =
        new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    // Chết vì gì, ở đâu ("nguyên nhân|nơi") - biên bản tai nạn liệt kê từng người
    private readonly NetworkVariable<FixedString128Bytes> deathInfo =
        new NetworkVariable<FixedString128Bytes>(default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    // Chết thành bánh quy (Baker Cat): đã bị đồng đội ăn chưa
    private readonly NetworkVariable<bool> biscuitEaten =
        new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    // Model ngựa: màu lông + quần (PlayerProfile.PackLook), tư thế (bit 0 ngồi, 1 đang trên không, 2 đang lau)
    private readonly NetworkVariable<int> look =
        new NetworkVariable<int>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
    private readonly NetworkVariable<byte> poseFlags =
        new NetworkVariable<byte>(0, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    private readonly NetworkVariable<bool> mothsOn =
        new NetworkVariable<bool>(false, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);

    private HorseAvatarRig rig;

    // ================================================================ Bướm Đèn bám mặt (LampMoth / MothCover)

    /// <summary>Đang bị bướm bám mặt (đồng đội thấy để gỡ giùm).</summary>
    public bool MothsOn => mothsOn.Value;

    /// <summary>(Owner) Ghi trạng thái bướm bám (MothCover gọi).</summary>
    public void SetMothsFlag(bool on) { if (IsOwner && mothsOn.Value != on) mothsOn.Value = on; }

    /// <summary>(Host -> người bị bám) Bật / tắt lớp bướm che màn hình ở máy người đó.</summary>
    [Rpc(SendTo.Owner)]
    public void MothRpc(bool on)
    {
        PlayerMotor me = FindFirstObjectByType<PlayerMotor>();
        if (me != null) MothCover.Set(me.gameObject, on);
    }

    /// <summary>(Bất kỳ ai -> host) Bướm trên mặt người này vừa bị phủi đi (tự phủi hoặc đồng đội gỡ giùm).</summary>
    [Rpc(SendTo.Server, RequireOwnership = false)]
    public void BrushMothsRpc() => LampMoth.BrushOff(OwnerClientId);
    private bool insideView;
    private Color shownColor = Color.clear;
    private Vector3 lastPos, velS;
    private bool velInit;
    private float airTime;
    private PlayerMotor localMotorRef;

    public static readonly System.Collections.Generic.List<NetPlayerAvatar> AllAvatars = new System.Collections.Generic.List<NetPlayerAvatar>();

    public string PlayerName => playerName.Value.ToString();
    public string AuthId => authId.Value.ToString();
    public bool IsDead => dead.Value;
    /// <summary>Đang ngồi (bit 0 của poseFlags, owner gửi).</summary>
    public bool IsCrouching => (poseFlags.Value & 1) != 0;
    public bool IsHidden => hidden.Value;
    public int HideSpotId => hideSpotId.Value;
    public bool IsBleeding => bleeding.Value;
    public float Sanity01 => sanity01.Value;
    public bool FlashOn => flashOn.Value;
    public float Pitch => pitch.Value;
    /// <summary>ID (WorldRegistry) món đang cầm ở ô đang chọn, -1 = tay không.</summary>
    public int HeldItemId => heldItemId.Value;

    public string DeathCause { get { string s = deathInfo.Value.ToString(); int i = s.IndexOf('|'); return i >= 0 ? s.Substring(0, i) : s; } }
    public string DeathLocation { get { string s = deathInfo.Value.ToString(); int i = s.IndexOf('|'); return i >= 0 ? s.Substring(i + 1) : ""; } }

    /// <summary>Chết vì bị mèo nhào thành bánh quy (xác là cái bánh ăn được).</summary>
    public bool IsBiscuit => dead.Value && DeathCause.ToLowerInvariant().Contains("biscuit");
    public bool BiscuitEaten => biscuitEaten.Value;
    /// <summary>Xác / cái bánh đang nằm trên sàn (null nếu chưa có hoặc đã bị ăn).</summary>
    public Transform CorpseTransform => corpse != null ? corpse.transform : null;

    // ================================================================ Chat (ChatSystem)

    /// <summary>Nhãn tên trên đầu (bong bóng chat nằm ngay trên nó).</summary>
    public Transform NameTagTransform => nameTag != null ? nameTag.transform : null;

    private ChatSpeaker chat;
    private ChatSpeaker Chat => chat != null ? chat : chat = GetComponent<ChatSpeaker>();

    /// <summary>(Owner) Gửi câu chat tới mọi máy, kể cả máy mình.</summary>
    public void SendChat(string text)
    {
        if (!IsOwner || !IsSpawned) return;
        ChatRpc(new FixedString512Bytes(text));
    }

    [Rpc(SendTo.Everyone)]
    private void ChatRpc(FixedString512Bytes text) => ChatSystem.Deliver(this, text.ToString());

    /// <summary>Đang nói (giọng Vivox hoặc đang đọc câu chat) + độ to để model há miệng.</summary>
    private bool TalkingNow => ProximityVoice.IsSpeaking(AuthId) || (Chat != null && Chat.Speaking);
    private float VoiceNow => Mathf.Max(ProximityVoice.IsSpeaking(AuthId) ? ProximityVoice.Level(AuthId) : 0f, Chat != null ? Chat.Level : 0f);

    /// <summary>(Đồng đội) Vừa ăn cái bánh của người này.</summary>
    [Rpc(SendTo.Owner)]
    public void EatBiscuitRpc()
    {
        if (!biscuitEaten.Value) biscuitEaten.Value = true;
    }

    /// <summary>Capsule của chính máy này (null khi chơi đơn).</summary>
    public static NetPlayerAvatar Local
    {
        get
        {
            foreach (NetPlayerAvatar a in AllAvatars) if (a != null && a.IsSpawned && a.IsOwner) return a;
            return null;
        }
    }

    /// <summary>(Owner) Ghi lý do + nơi chết để mọi người thấy trong biên bản.</summary>
    public void SetDeathInfo(string cause, string location)
    {
        if (!IsOwner) return;
        string s = (cause ?? "Unknown causes") + "|" + (location ?? "");
        if (s.Length > 120) s = s.Substring(0, 120);
        deathInfo.Value = new FixedString128Bytes(s);
    }

    /// <summary>Ẩn capsule khi người xem (đã chết) nhìn qua mắt người này.</summary>
    public void SetViewedFromInside(bool inside)
    {
        insideView = inside;
        if (rig != null) { rig.SetVisible(!inside && !hidden.Value && !hiddenForCorpse); if (nameTag != null) nameTag.GetComponent<Renderer>().enabled = !inside; return; }
        if (body != null) foreach (Renderer r in body.GetComponentsInChildren<Renderer>(true)) r.enabled = !inside;
        if (head != null) foreach (Renderer r in head.GetComponentsInChildren<Renderer>(true)) if (hand == null || !r.transform.IsChildOf(hand)) r.enabled = !inside;
        if (nameTag != null) nameTag.GetComponent<Renderer>().enabled = !inside;
    }

    /// <summary>Mắt của capsule (để quái kiểm tra đèn pin / tầm nhìn của người chơi từ xa).</summary>
    public Vector3 EyePosition => transform.position + Vector3.up * 0.8f;
    public Vector3 ViewForward => Quaternion.Euler(pitch.Value, transform.eulerAngles.y, 0f) * Vector3.forward;

    /// <summary>Chỗ gắn đồ đang cầm (máy khác thấy món đồ trên tay capsule).</summary>
    public Transform Hand
    {
        get
        {
            if (hand == null && head != null)
            {
                hand = new GameObject("Hand").transform;
                hand.SetParent(head, false);
                hand.localPosition = new Vector3(0.22f, -0.22f, 0.3f);
            }
            return hand;
        }
    }
    private Transform hand;

    /// <summary>Gắn món đồ người này đang cầm vào tay model (đúng kiểu cầm theo loại đồ).</summary>
    public void AttachHeld(PickableItem item)
    {
        if (item == null) return;
        if (rig != null) { rig.Attach(item); return; }
        item.transform.SetParent(Hand, false);
        item.transform.localPosition = Vector3.zero;
        item.transform.localRotation = Quaternion.Euler(item.holdEuler);
    }

    public bool IsHolding(Transform item) => item != null && (rig != null ? rig.Holds(item) : item.parent == Hand);

    /// <summary>Thay capsule bằng model thợ đầu ngựa (Resources/Characters/HorsePlayer). Không có prefab thì giữ capsule.</summary>
    private void SpawnRig()
    {
        GameObject prefab = Resources.Load<GameObject>("Characters/HorsePlayer");
        if (prefab == null) return;
        GameObject go = Instantiate(prefab, transform);
        go.name = "Horse";
        go.transform.localPosition = Vector3.zero;
        go.transform.localRotation = Quaternion.identity;
        rig = go.GetComponentInChildren<HorseAvatarRig>();
        if (rig == null) { Destroy(go); return; }
        // Capsule + mặt nạ cũ: tắt hẳn (giữ object cho đèn pin / sao choáng)
        if (body != null) foreach (Renderer r in body.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
        if (voiceDot != null) voiceDot.transform.localPosition = new Vector3(0f, 1.32f, 0f);
    }

    private void ApplyLook()
    {
        if (rig == null) return;
        Color c = shownColor.a > 0f ? shownColor : PlayerProfile.Palette[(int)(OwnerClientId % (ulong)PlayerProfile.Palette.Length)];
        rig.ApplyLook(c, PlayerProfile.CoatOf(look.Value), PlayerProfile.PantsOf(look.Value));
    }

    private void OnLocalAction(AvatarAction a, float impactDelay, float duration)
    {
        if (!IsSpawned || !IsOwner || dead.Value) return;
        ActionRpc((byte)a, (byte)Mathf.Clamp(Mathf.RoundToInt(impactDelay * 100f), 0, 255), (byte)Mathf.Clamp(Mathf.RoundToInt(duration * 100f), 0, 255));
        if (a == AvatarAction.Emote) Neigh();
    }

    /// <summary>Máy khác: chạy animation hành động của người này (đóng búa, nhặt, ném, hí...).</summary>
    [Rpc(SendTo.NotOwner)]
    private void ActionRpc(byte action, byte impactCs, byte durationCs)
    {
        var a = (AvatarAction)action;
        if (rig != null && !hidden.Value) rig.PlayAction(a, impactCs * 0.01f, durationCs * 0.01f);
        if (a == AvatarAction.Hammer && !hidden.Value) PlayerSfx.Play(PlayerSfx.HammerSwing, transform.position + Vector3.up * 0.6f + transform.forward * 0.3f, 0.35f, 8f, 0.12f); // vụt gió
        if (a == AvatarAction.Emote) Neigh();
    }

    private void Neigh() => AudioLibrary.PlayAt("Player/Neigh", transform.position + Vector3.up * 0.8f, 0.9f, 18f, null, 0.1f);

    public static NetPlayerAvatar ForClient(ulong clientId)
    {
        foreach (NetPlayerAvatar a in AllAvatars) if (a != null && a.OwnerClientId == clientId) return a;
        return null;
    }

    private PlayerHiding localHiding;
    private BloodTrail localBlood;
    private SanitySystem localSanity;
    private PlayerInteract localInteract;
    private PlayerStun localStun;
    private StunStars headStars;

    // Nhân vật thật trong máy owner
    private Transform localPlayer;
    private CharacterController localCc;
    private Flashlight localFlash;
    private PlayerHealth localHealth;
    private Camera cam;
    private float shownPitch;
    private float deadTilt;
    private Material dotMat;

    public override void OnNetworkSpawn()
    {
        AllAvatars.Add(this);
        if (!IsOwner) MothBrushTarget.Ensure(this); // gỡ Bướm Đèn giùm người này (nhìn vào họ, bấm E)
        // Host: capsule của client là một mục tiêu cho quái
        if (IsServer && !IsOwner && !TryGetComponent(out RemotePlayerTarget _)) gameObject.AddComponent<RemotePlayerTarget>();

        SpawnRig();
        bodyColor.OnValueChanged += (_, c) => ApplyColor(c);
        look.OnValueChanged += (_, __) => ApplyLook();
        ApplyColor(bodyColor.Value.a > 0f ? bodyColor.Value : PlayerProfile.Palette[(int)(OwnerClientId % (ulong)PlayerProfile.Palette.Length)]);
        if (voiceDot != null) dotMat = voiceDot.material;

        if (IsOwner)
        {
            playerName.Value = new FixedString32Bytes(PlayerProfile.NameFor(OwnerClientId));
            bodyColor.Value = PlayerProfile.ColorFor(OwnerClientId);
            look.Value = PlayerProfile.PackLook();
            PlayerAnimEvents.Fired += OnLocalAction;
            if (rig != null) rig.SetVisible(false);
            if (Unity.Services.Authentication.AuthenticationService.Instance.IsSignedIn)
                authId.Value = new FixedString64Bytes(Unity.Services.Authentication.AuthenticationService.Instance.PlayerId);
            // Không thấy capsule của chính mình (nhưng vẫn giữ object để gửi vị trí)
            foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            if (flashlight != null) flashlight.enabled = false;
            FindLocalPlayer();
        }
    }

    /// <summary>Tô màu capsule (+ xác / bánh sinh sau đó chép màu này).</summary>
    private void ApplyColor(Color c)
    {
        if (c.a <= 0f) return;
        shownColor = c;
        ApplyLook();
        foreach (Renderer r in tinted)
        {
            if (r == null) continue;
            var mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", c);
            r.SetPropertyBlock(mpb);
        }
    }

    public Color BodyColor => bodyColor.Value;

    private void FindLocalPlayer()
    {
        PlayerMotor motor = FindFirstObjectByType<PlayerMotor>();
        if (motor == null) return;
        localPlayer = motor.transform;
        localCc = motor.GetComponent<CharacterController>();
        localFlash = motor.GetComponentInChildren<Flashlight>(true);
        if (localFlash == null) localFlash = FindFirstObjectByType<Flashlight>();
        localHealth = motor.GetComponent<PlayerHealth>();
        localHiding = motor.GetComponent<PlayerHiding>();
        localBlood = motor.GetComponent<BloodTrail>();
        localSanity = motor.GetComponent<SanitySystem>();
        localInteract = motor.GetComponent<PlayerInteract>();
        localStun = motor.GetComponent<PlayerStun>();
    }

    public override void OnNetworkDespawn()
    {
        PlayerAnimEvents.Fired -= OnLocalAction;
        if (corpse != null) Destroy(corpse.gameObject);
        AllAvatars.Remove(this);
        NetWorld.OnAvatarGone(OwnerClientId);
    }

    // ================================================================ RPC: quái (host) tác động lên người chơi từ xa

    [Rpc(SendTo.Owner)]
    public void DamageRpc(float amount, FixedString128Bytes cause, bool kill)
    {
        LocalPlayerTarget t = LocalTarget();
        if (t == null) return;
        if (kill) t.Kill(cause.ToString(), null);
        else t.Damage(amount, cause.ToString(), null);
    }

    [Rpc(SendTo.Owner)]
    public void RestrainRpc(FixedString128Bytes message, float time, int presses, float dps, int token)
    {
        LocalPlayerTarget t = LocalTarget();
        bool ok = t != null && t.Restrain(message.ToString(), time, presses, dps,
            () => RestrainResultRpc(token, true), () => RestrainResultRpc(token, false));
        if (!ok) RestrainResultRpc(token, true); // không đè được (đang bị đè / đã chết): coi như thoát
    }

    [Rpc(SendTo.Server)]
    private void RestrainResultRpc(int token, bool escaped)
    {
        if (TryGetComponent(out RemotePlayerTarget r)) r.OnRestrainResult(token, escaped);
    }

    [Rpc(SendTo.Owner)]
    public void RescueRpc() => LocalTarget()?.FreeFromRestraint();

    [Rpc(SendTo.Owner)]
    public void StunRpc(float duration) => LocalTarget()?.Stun(duration);

    [Rpc(SendTo.Owner)]
    public void DrainFlashlightRpc(float amount) => LocalTarget()?.DrainFlashlight(amount);

    [Rpc(SendTo.Owner)]
    public void SanityRpc(float amount) => LocalTarget()?.DamageSanity(amount);

    [Rpc(SendTo.Owner)]
    public void ToastRpc(FixedString128Bytes message, float duration) => LocalTarget()?.Toast(message.ToString(), duration);

    private LocalPlayerTarget LocalTarget()
    {
        if (localPlayer == null) FindLocalPlayer();
        return localPlayer != null ? LocalPlayerTarget.For(localPlayer) : null;
    }

    private void Update()
    {
        if (!IsSpawned) return;
        if (cam == null) cam = Camera.main;
        if (IsOwner) OwnerUpdate();
        else RemoteUpdate();
        UpdatePhysicalBody();
    }

    // ================================================================ Owner: chép từ nhân vật thật

    private void OwnerUpdate()
    {
        if (localPlayer == null) { FindLocalPlayer(); if (localPlayer == null) return; }

        // Gốc capsule = chân nhân vật
        Vector3 feet = localPlayer.position;
        if (localCc != null && localCc.enabled) feet.y = localCc.bounds.min.y; // nhân vật có scale -> dùng bounds thật
        else if (localCc != null)
            feet.y = localPlayer.TransformPoint(localCc.center).y - localCc.height * 0.5f * localPlayer.lossyScale.y;
        float yaw = localPlayer.eulerAngles.y;
        if (cam != null)
        {
            Vector3 f = cam.transform.forward;
            f.y = 0f;
            if (f.sqrMagnitude > 0.001f) yaw = Quaternion.LookRotation(f).eulerAngles.y;
        }
        transform.SetPositionAndRotation(feet, Quaternion.Euler(0f, yaw, 0f));

        float p = 0f;
        if (cam != null)
        {
            p = cam.transform.eulerAngles.x;
            if (p > 180f) p -= 360f;
        }
        if (Mathf.Abs(p - pitch.Value) > 1.5f) pitch.Value = p;

        bool fl = localFlash != null && localFlash.IsOn;
        if (fl != flashOn.Value) flashOn.Value = fl;
        bool hid = PlayerHiding.PlayerIsHidden;
        if (hid != hidden.Value) hidden.Value = hid;
        int spot = hid && localHiding != null && localHiding.Spot != null ? WorldRegistry.IdOf(localHiding.Spot) : -1;
        if (spot != hideSpotId.Value) hideSpotId.Value = spot;
        bool bl = localBlood != null && localBlood.IsBleeding;
        if (bl != bleeding.Value) bleeding.Value = bl;
        float s = localSanity != null ? localSanity.Normalized : 1f;
        if (Mathf.Abs(s - sanity01.Value) > 0.02f) sanity01.Value = s;
        int held = localInteract != null ? NetWorld.ItemId(localInteract.HeldObject) : -1;
        if (held != heldItemId.Value) heldItemId.Value = held;
        bool st = localStun != null && localStun.IsStunned;
        if (st != stunned.Value) stunned.Value = st;
        bool d = localHealth != null && localHealth.IsDead;
        if (d != dead.Value) dead.Value = d;
        if (!d && deathInfo.Value.Length > 0) deathInfo.Value = default; // nhà mới: sống lại
        if (!d && biscuitEaten.Value) biscuitEaten.Value = false;

        // Tư thế cho model ngựa ở máy khác
        if (localMotorRef == null) localMotorRef = localPlayer.GetComponent<PlayerMotor>();
        byte flags = 0;
        if (localMotorRef != null && localMotorRef.IsCrouching) flags |= 1;
        if (localCc != null && localCc.enabled && !localCc.isGrounded) flags |= 2;
        if (Time.time - PlayerAnimEvents.LastScrubTime < 0.25f) flags |= 4;
        if (flags != poseFlags.Value) poseFlags.Value = flags;
        if (rig != null) rig.Dead = d; // máy mình không thấy model nhưng vẫn chạy animation chết để đúc xác
        if (rig != null) { rig.Lookable = !d && !hid; rig.Talking = !d && TalkingNow; } // người khác liếc nhìn mình, ưu tiên khi mình đang nói

        // [N] hí (emote)
        var kb = UnityEngine.InputSystem.Keyboard.current;
        if (kb != null && kb.nKey.wasPressedThisFrame && !d && !PauseMenu.IsOpen && !PlayerHiding.PlayerIsHidden && !ChatSystem.Typing)
            PlayerAnimEvents.Fire(AvatarAction.Emote);
    }

    // ================================================================ Máy khác: hiển thị

    private void RemoteUpdate()
    {
        float dt = Time.deltaTime;
        bool visible = !hidden.Value;
        RemoteFootsteps(dt, visible);
        RemoteStun(visible);
        if (body != null && body.gameObject.activeSelf != visible) body.gameObject.SetActive(visible);
        if (head != null && head.gameObject.activeSelf != visible) head.gameObject.SetActive(visible);

        shownPitch = Mathf.Lerp(shownPitch, Mathf.Clamp(pitch.Value, -80f, 80f), dt * 12f);
        if (head != null) head.localRotation = Quaternion.Euler(shownPitch, 0f, 0f);
        if (flashlight != null) flashlight.enabled = visible && flashOn.Value && !dead.Value;

        // Chết: capsule đổ gục xuống sàn
        deadTilt = Mathf.MoveTowards(deadTilt, dead.Value ? 1f : 0f, dt * 2.5f);
        if (body != null) body.localRotation = Quaternion.Euler(rig != null ? 0f : deadTilt * 85f, 0f, stunSway);

        if (nameTag != null)
        {
            string n = PlayerName;
            if (nameTag.text != n) nameTag.text = n;
            nameTag.gameObject.SetActive(visible && !dead.Value);
            if (cam != null) nameTag.transform.rotation = Quaternion.LookRotation(nameTag.transform.position - cam.transform.position);
        }

        if (voiceDot != null)
        {
            bool talking = visible && TalkingNow;
            voiceDot.enabled = talking;
            if (talking && dotMat != null)
            {
                float k = 0.6f + 0.4f * Mathf.Sin(Time.time * 14f);
                dotMat.SetColor("_BaseColor", Color.Lerp(new Color(0.15f, 0.6f, 0.2f), new Color(0.6f, 1f, 0.6f), k));
            }
        }
        RemoteRig(dt, visible);
    }

    /// <summary>Máy khác: cho model ngựa biết người này đang đi / chạy / ngồi / nhảy, nhìn đâu, nói không, cầm gì.</summary>
    private void RemoteRig(float dt, bool visible)
    {
        if (rig == null) return;
        Vector3 pos = transform.position;
        if (!velInit) { lastPos = pos; velInit = true; }
        Vector3 v = dt > 0f ? (pos - lastPos) / dt : Vector3.zero;
        lastPos = pos;
        if (v.sqrMagnitude > 400f) v = Vector3.zero; // dịch chuyển tức thời
        velS = Vector3.Lerp(velS, v, 1f - Mathf.Exp(-10f * dt));

        byte f = poseFlags.Value;
        if ((f & 2) != 0) airTime += dt;
        else
        {
            if (airTime > 0.35f && visible && !dead.Value) rig.PlayAction(AvatarAction.Land);
            airTime = 0f;
        }
        rig.Velocity = velS;
        rig.Crouch = (f & 1) != 0;
        rig.Airborne = airTime > 0.12f;
        rig.Scrubbing = (f & 4) != 0;
        rig.Pitch = pitch.Value;
        rig.Dead = dead.Value;
        rig.Talking = visible && !dead.Value && TalkingNow;
        rig.Voice = rig.Talking ? VoiceNow : 0f;
        rig.Lookable = visible && !dead.Value;
        PickableItem held = heldItemId.Value >= 0 ? WorldRegistry.Get<PickableItem>(WorldRegistry.Kind.Item, heldItemId.Value) : null;
        rig.Style = held != null && held.gameObject.activeSelf && rig.Holds(held.transform) ? HorseAvatarRig.StyleFor(held) : HoldStyle.None;
        rig.SetVisible(visible && !insideView && !hiddenForCorpse);
    }

    // ================================================================ Thân vật lý: chặn nhau, xác ngã đẩy được

    private CapsuleCollider bodyCollider;
    private Rigidbody corpse;
    private float deadSince = -1f;
    private bool hiddenForCorpse;

    /// <summary>
    /// Máy khác: capsule có collider (layer Player) -> người chơi chặn nhau, đứng chắn cửa được, đồ ném trúng người.
    /// Chết: tắt collider đứng, sinh XÁC vật lý (rigidbody) đổ xuống từ tư thế lúc chết - đẩy / đá được (mỗi máy tự mô phỏng).
    /// Máy của chính người đó cũng sinh xác (để lúc xem dead cam thấy xác mình).
    /// </summary>
    private void UpdatePhysicalBody()
    {
        if (!IsOwner && bodyCollider == null)
        {
            bodyCollider = gameObject.AddComponent<CapsuleCollider>();
            bodyCollider.direction = 1;
            bodyCollider.radius = 0.21f;
            bodyCollider.height = 1f;
            bodyCollider.center = new Vector3(0f, 0.5f, 0f);
            gameObject.layer = LayerMask.NameToLayer("Player");
            var rb = gameObject.AddComponent<Rigidbody>();
            rb.isKinematic = true; // collider di chuyển theo NetworkTransform (không bị đẩy)
            rb.useGravity = false;
        }
        if (bodyCollider != null) bodyCollider.enabled = !dead.Value && !hidden.Value && Time.timeSinceLevelLoad > 2f && !OverlapsLocalPlayer();
        SeparateFromLocalPlayer();

        if (dead.Value && deadSince < 0f) deadSince = Time.time;
        if (!dead.Value) deadSince = -1f;
        bool eaten = IsBiscuit && biscuitEaten.Value;
        // Chờ lý do chết tới (biết là bánh hay xác) tối đa 0.6 s
        if (dead.Value && corpse == null && !eaten && body != null && (deathInfo.Value.Length > 0 || Time.time - deadSince > 0.6f)) SpawnCorpse();
        else if ((!dead.Value || eaten) && corpse != null)
        {
            if (eaten && !IsOwner) PlayerSfx.Play(PlayerSfx.Pickup, corpse.position, 0.5f, 8f);
            Destroy(corpse.gameObject);
            corpse = null;
        }
        // Capsule gốc ẩn khi đã có xác (máy khác); máy chủ nhân vốn không vẽ capsule của mình
        bool hide = dead.Value && (corpse != null || (IsBiscuit && biscuitEaten.Value) || (rig == null && Time.time - deadSince > 0.6f));
        if (!IsOwner && hide != hiddenForCorpse)
        {
            hiddenForCorpse = hide;
            if (rig != null) return; // model ngựa: RemoteRig ẩn / hiện
            if (body != null) foreach (Renderer r in body.GetComponentsInChildren<Renderer>(true)) r.enabled = !hide;
            if (head != null) foreach (Renderer r in head.GetComponentsInChildren<Renderer>(true)) if (hand == null || !r.transform.IsChildOf(hand)) r.enabled = !hide;
        }
    }

    private CharacterController ignoredCc;

    /// <summary>
    /// Thân người khác KHÔNG va chạm vật lý với CharacterController của mình (bị ép giữa thân họ và tường thì PhysX đẩy
    /// mình xuyên tường ra ngoài bản đồ - vd. đứng lau sát người khác). Thay vào đó: đẩy mềm tách nhau qua PlayerMotor
    /// (đi cùng bước di chuyển, tường luôn chặn). Va chạm với đồ vật, quái, cửa (kiểm tra chồng lấn) giữ nguyên.
    /// </summary>
    private void SeparateFromLocalPlayer()
    {
        if (IsOwner || bodyCollider == null) return;
        if (localMotor == null) localMotor = FindFirstObjectByType<PlayerMotor>();
        if (localMotor == null) return;
        if (localMotor.TryGetComponent(out CharacterController cc) && cc != ignoredCc)
        {
            Physics.IgnoreCollision(bodyCollider, cc, true);
            ignoredCc = cc;
        }
        if (dead.Value || hidden.Value || Time.timeSinceLevelLoad < 2f) return; // (va chạm tắt lúc chồng lên nhau, nhưng vẫn cần tách ra)
        Vector3 d = localMotor.transform.position - transform.position;
        float dy = d.y;
        d.y = 0f;
        float dist = d.magnitude;
        const float MinDist = 0.5f;
        if (dist >= MinDist || dy < -0.3f || dy > 1.3f) return;
        Vector3 dir = dist > 0.02f ? d / dist : transform.right; // trùng hẳn: tách sang ngang
        localMotor.AddSeparation(dir * ((MinDist - dist) / MinDist * 7f));
    }

    /// <summary>Bánh quy gừng nằm ngửa ở chỗ chết, có vật lý (đẩy được), đồng đội nhìn vào [E] để ăn.</summary>
    private void SpawnBiscuit()
    {
        GameObject prefab = Resources.Load<GameObject>("Death/Biscuit");
        if (prefab == null) return;
        GameObject b = Instantiate(prefab, transform.position + Vector3.up * 0.08f, Quaternion.Euler(90f, transform.eulerAngles.y + 180f, 0f));
        b.name = PlayerName + " (biscuit)";
        b.transform.localScale = Vector3.one * 1.4f; // bánh to cỡ người (người chơi cao ~1 m)
        b.AddComponent<BiscuitPickup>().Init(this);
        corpse = b.AddComponent<Rigidbody>();
        corpse.mass = 2f;
        corpse.linearDamping = 0.8f;
        corpse.angularDamping = 2f;
        corpse.interpolation = RigidbodyInterpolation.Interpolate;
        corpse.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        if (IsOwner && localCc != null)
            foreach (Collider c in b.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(c, localCc);
        AudioLibrary.PlayAt("Monsters/BakerCat/Purr", b.transform.position, 0.5f, 8f, null, 0.05f);
    }

    private static PlayerMotor localMotor;

    /// <summary>
    /// Capsule đồng đội đang chồng lên người chơi máy này (vừa vào scene, cùng điểm spawn, dịch chuyển...):
    /// tắt va chạm tới khi tách ra -> không bao giờ bị đẩy văng (ra ngoài xe tải, xuyên tường).
    /// </summary>
    private bool OverlapsLocalPlayer()
    {
        if (localMotor == null) localMotor = FindFirstObjectByType<PlayerMotor>();
        if (localMotor == null) return false;
        Vector3 d = localMotor.transform.position - transform.position;
        float dy = d.y;
        d.y = 0f;
        return d.magnitude < 0.4f && Mathf.Abs(dy) < 1.2f; // chỉ khi THẬT SỰ chồng lên (đứng chặn nhau vẫn va chạm ở ~0.5 m)
    }

    private void SpawnCorpse()
    {
        if (IsBiscuit) { SpawnBiscuit(); return; }
        if (rig != null)
        {
            // Model ngựa: diễn xong animation ngã rồi mới đúc thành xác vật lý (nằm đúng dáng chết)
            if (!rig.DeathDone) return;
            GameObject baked = rig.BakeCorpse(PlayerName + " (body)");
            if (IsOwner && localCc != null)
                foreach (Collider c in baked.GetComponentsInChildren<Collider>()) Physics.IgnoreCollision(c, localCc);
            corpse = baked.AddComponent<Rigidbody>();
            corpse.mass = 8f;
            corpse.linearDamping = 0.6f;
            corpse.angularDamping = 1.2f;
            corpse.interpolation = RigidbodyInterpolation.Interpolate;
            corpse.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            rig.SetVisible(false);
            return;
        }
        var root = new GameObject(PlayerName + " (body)");
        root.transform.SetPositionAndRotation(transform.position, transform.rotation);
        // Bản sao hình capsule + mặt nạ (giữ màu người chơi)
        foreach (Transform part in new[] { body, head })
        {
            if (part == null) continue;
            foreach (Renderer src in part.GetComponentsInChildren<Renderer>(true))
            {
                if (src == null || src == voiceDot || (nameTag != null && src.transform.IsChildOf(nameTag.transform))) continue;
                if (hand != null && src.transform.IsChildOf(hand)) continue;
                if (!src.TryGetComponent(out MeshFilter mf)) continue;
                var go = new GameObject(src.name);
                go.transform.SetParent(root.transform, false);
                go.transform.SetPositionAndRotation(src.transform.position, src.transform.rotation);
                go.transform.localScale = src.transform.lossyScale;
                go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
                var mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterials = src.sharedMaterials;
                var mpb = new MaterialPropertyBlock();
                src.GetPropertyBlock(mpb);
                mr.SetPropertyBlock(mpb);
            }
        }
        var col = root.AddComponent<CapsuleCollider>();
        col.direction = 1;
        col.radius = 0.21f;
        col.height = 1f;
        col.center = new Vector3(0f, 0.5f, 0f);
        if (IsOwner && localCc != null) Physics.IgnoreCollision(col, localCc); // thân người chơi thật (đã chết, vô hình) không hất xác ra
        corpse = root.AddComponent<Rigidbody>();
        corpse.mass = 8f;              // nặng: đẩy được nhưng chậm
        corpse.linearDamping = 0.6f;
        corpse.angularDamping = 1.2f;
        corpse.interpolation = RigidbodyInterpolation.Interpolate;
        corpse.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        // Đổ gục về phía trước
        corpse.AddForceAtPosition(transform.forward * 1.2f, transform.position + Vector3.up * 0.9f, ForceMode.VelocityChange);
    }

    // Choáng: vòng sao xoay trên đầu capsule + lảo đảo nhẹ
    private float stunSway;

    private void RemoteStun(bool visible)
    {
        bool on = stunned.Value && visible && !dead.Value;
        if (on && headStars == null && body != null)
        {
            var go = new GameObject("StunStars");
            go.transform.SetParent(body, false);
            go.transform.localPosition = new Vector3(0f, 1.12f, 0f);
            headStars = go.AddComponent<StunStars>();
        }
        if (headStars != null) headStars.Showing = on;
        float want = on ? Mathf.Sin(Time.time * Mathf.PI * 1.8f) * 6f : 0f;
        stunSway = Mathf.Lerp(stunSway, want, Time.deltaTime * 8f);
    }

    // Tiếng bước chân của người chơi ở máy khác: suy ra từ quãng đường capsule đi (không tốn băng thông)
    private Vector3 lastStepPos;
    private float stepAccum;
    private bool stepInit;

    private void RemoteFootsteps(float dt, bool visible)
    {
        Vector3 p = transform.position;
        if (!stepInit) { lastStepPos = p; stepInit = true; return; }
        Vector3 d = p - lastStepPos;
        d.y = 0f;
        lastStepPos = p;
        float moved = d.magnitude;
        if (moved > 2f || dt <= 0f) return; // dịch chuyển tức thời
        float speed = moved / dt;
        if (speed < 0.4f || !visible || dead.Value) { stepAccum = Mathf.Min(stepAccum, 1f); return; }

        stepAccum += moved;
        if (stepAccum < 2f) return; // ~2 m mỗi bước (khớp nhịp HeadBob của người chơi)
        stepAccum = 0f;
        // Ngồi đi chậm 2.5 m/s, đi bộ 5, chạy 8
        if (speed > 6.5f) PlayerSfx.Play(PlayerSfx.Run, p, 0.75f, 16f, 0.1f);
        else if (speed < 3.5f) PlayerSfx.Play(PlayerSfx.Crouch, p, 0.2f, 6f, 0.1f);
        else PlayerSfx.Play(PlayerSfx.Walk, p, 0.45f, 10f, 0.1f);
    }

    public override void OnDestroy()
    {
        if (corpse != null) Destroy(corpse.gameObject);
        if (dotMat != null) Destroy(dotMat);
        base.OnDestroy();
    }
}
