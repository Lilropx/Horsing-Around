using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// HÀNG XÓM TÒ MÒ (cấp DỄ) - con ma nhà bên, chỉ ló mặt ở CỬA SỔ (đứng ngoài nhà, không vào trong). Phạt việc đứng không:
///  Away     Biến mất 35..60 giây.
///  Peek     Hiện mặt áp vào một cửa sổ của phòng đang có người chơi (hơi thở mờ trên kính), nhìn tối đa 16 giây.
///           Người chơi trong phòng, trong tầm nhìn của hắn, ĐỨNG YÊN (đi chưa tới 0,8 m) 5 giây -> gõ nhẹ cảnh báo;
///           8 giây -> GÕ KÍNH RẦM RẦM: tiếng ồn 14 m + gợi ý quái đang thức trong 25 m tới phòng đó, rồi bỏ đi.
///  Người chơi cứ làm việc / đi lại, hoặc rời khỏi tầm nhìn cửa sổ thì không sao.
/// Không có NavMesh (đứng ngoài tường): tự đặt vị trí, NavMeshAgent tắt.
/// </summary>
public class NosyNeighbor : MonsterBase
{
    private enum State { Away, Peek }

    private const float IdleWarn = 5f, IdleKnock = 8f, IdleMoveTolerance = 0.8f;
    private const float PeekTime = 16f, ViewRange = 10f, ViewAngle = 75f;

    [SerializeField] private Transform model;
    [SerializeField] private AudioSource voice;

    public override MonsterTier Tier => MonsterTier.Easy;
    public override float ThreatLevel => 0f;
    /// <summary>Chỉ ló ở cửa sổ: không nhận gợi ý đi tuần.</summary>
    public override bool AcceptsNudge => false;

    /// <summary>Đứng ngoài nhà sau lớp kính: không đánh tới.</summary>
    public override bool CanBeHit => false;
    public override int NetPose => state == State.Peek ? (warned ? 2 : 1) : 0;

    private State state = State.Away;
    private float timer;
    private bool warned;
    private Vector3 windowInside;
    private readonly Dictionary<PlayerTarget, (Vector3 anchor, float since)> idle = new Dictionary<PlayerTarget, (Vector3, float)>();

    protected override void Awake()
    {
        base.Awake();
        if (model == null) model = transform.Find("Model");
        if (voice == null)
        {
            voice = gameObject.AddComponent<AudioSource>();
            voice.spatialBlend = 1f;
            voice.rolloffMode = AudioRolloffMode.Linear;
            voice.maxDistance = 30f;
            voice.playOnAwake = false;
        }
    }

    protected override void Start()
    {
        base.Start();
        if (agent != null) agent.enabled = false;
        EnterAway(Random.Range(15f, 30f));
    }

    /// <summary>Không đi bằng NavMesh nên không dịch chỗ / không nhận gợi ý của đạo diễn.</summary>
    protected override void OnRelocated(Vector3 floorPoint) { }

    public override void OnDormant() => SetVisible(false);

    private void Update()
    {
        if (TickRepelSafe()) return;
        float dt = Time.deltaTime;
        timer -= dt;
        if (state == State.Away)
        {
            if (timer <= 0f && !TryPeek()) timer = 5f;
            return;
        }
        UpdatePeek(dt);
    }

    /// <summary>Bị đồ chống quái xua (thánh giá qua cửa sổ, ánh chớp): biến mất ngay.</summary>
    private bool TickRepelSafe()
    {
        if (!IsRepelled) return false;
        if (state == State.Peek) EnterAway(Random.Range(40f, 60f));
        return true;
    }

    private void EnterAway(float time)
    {
        state = State.Away;
        SetStateName("Away");
        timer = time;
        warned = false;
        idle.Clear();
        SetVisible(false);
    }

    /// <summary>Chọn một cửa sổ trong phòng có người chơi (ngoài phòng an toàn), đứng sát mặt ngoài.</summary>
    private bool TryPeek()
    {
        if (level == null) return false;
        var players = new List<PlayerTarget>();
        foreach (PlayerTarget t in PlayerTarget.All) if (t != null && t.IsAlive && !t.IsHidden && !t.InSafeRoom) players.Add(t);
        if (players.Count == 0) return false;
        PlayerTarget who = players[Random.Range(0, players.Count)];
        RoomModule room = RoomGraph.RoomAt(level.Rooms, who.Position);
        if (room == null) return false;

        var windows = new List<Transform>();
        foreach (Repairable r in room.GetComponentsInChildren<Repairable>()) windows.Add(r.transform);
        foreach (Transform t in room.GetComponentsInChildren<Transform>())
            if (t.name.StartsWith("Window") && !t.name.StartsWith("WindowBoard") && !windows.Contains(t)) windows.Add(t);
        if (windows.Count == 0) return false;

        // Chỉ ló mặt ở cửa sổ người trong phòng NHÌN THẤY ĐƯỢC (không bị tủ / kệ che ngay trước khung kính)
        float floorY = room.transform.position.y;
        Transform w = null;
        Vector3 outward = Vector3.zero;
        for (int tries = windows.Count; tries > 0 && w == null; tries--)
        {
            Transform cand = windows[Random.Range(0, windows.Count)];
            windows.Remove(cand);
            if (WindowOutward(cand, out Vector3 o) && WindowViewClear(cand, o, floorY)) { w = cand; outward = o; }
        }
        if (w == null) return false;
        Vector3 pos = new Vector3(w.position.x, floorY, w.position.z) + outward * 0.45f;
        transform.SetPositionAndRotation(pos, Quaternion.LookRotation(-outward, Vector3.up));
        windowInside = new Vector3(w.position.x, floorY, w.position.z) - outward * 0.8f;

        state = State.Peek;
        SetStateName("Peek");
        timer = PeekTime;
        warned = false;
        idle.Clear();
        SetVisible(true);
        PlayAction(voice, "Breath", ProceduralAudio.Whisper(), 0.35f);
        return true;
    }

    /// <summary>Cửa sổ đặt với +Z hướng VÀO tường -> ra ngoài nhà = forward, làm tròn theo trục ngang gần nhất (tường thẳng hàng trục).</summary>
    private static bool WindowOutward(Transform w, out Vector3 outward)
    {
        outward = Vector3.ProjectOnPlane(w.forward, Vector3.up);
        if (outward.sqrMagnitude < 0.01f) return false;
        outward = Mathf.Abs(outward.x) > Mathf.Abs(outward.z) ? new Vector3(Mathf.Sign(outward.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(outward.z));
        return true;
    }

    /// <summary>Trước khung kính (phía trong nhà, 1,2 m) không có đồ đạc che ngang tầm mặt hắn.</summary>
    private static bool WindowViewClear(Transform w, Vector3 outward, float floorY)
    {
        Vector3 glass = new Vector3(w.position.x, floorY + 1.35f, w.position.z) - outward * 0.35f;
        foreach (RaycastHit h in Physics.SphereCastAll(glass, 0.22f, -outward, 1.2f, ~0, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(w)) continue;
            if (h.collider.attachedRigidbody != null && !h.collider.attachedRigidbody.isKinematic) continue; // đồ cầm được: không tính
            if (h.collider is CharacterController || h.collider.GetComponentInParent<PlayerTarget>() != null
                || h.collider.GetComponentInParent<MonsterBase>() != null) continue; // người / quái đứng trước kính
            return false;
        }
        return true;
    }

    private void UpdatePeek(float dt)
    {
        if (timer <= 0f) { EnterAway(Random.Range(35f, 60f)); return; }

        Vector3 eye = transform.position + Vector3.up * 1.55f;
        foreach (PlayerTarget t in PlayerTarget.All)
        {
            if (t == null || !t.IsAlive || t.IsHidden) { idle.Remove(t); continue; }
            Vector3 to = t.EyePosition - eye;
            bool inView = to.magnitude <= ViewRange && Vector3.Angle(transform.forward, to) <= ViewAngle * 0.5f
                          && !Physics.Linecast(windowInside + Vector3.up * 1.4f, t.EyePosition, occlusionMask, QueryTriggerInteraction.Ignore);
            if (!inView) { idle.Remove(t); continue; }

            if (!idle.TryGetValue(t, out var rec) || (t.Position - rec.anchor).magnitude > IdleMoveTolerance)
            {
                idle[t] = (t.Position, Time.time); // đang đi lại / làm việc: tính lại
                continue;
            }
            float still = Time.time - rec.since;
            if (still >= IdleWarn && !warned)
            {
                warned = true;
                PlayAction(voice, "Tap", ProceduralAudio.Knock(), 0.35f); // gõ nhẹ: "này..."
            }
            if (still >= IdleKnock) { Knock(); return; }
        }
    }

    private void Knock()
    {
        PlayAction(voice, "Knock", ProceduralAudio.Knock(), 1f);
        NoiseSystem.Emit(windowInside + Vector3.up, 14f, NoiseType.Impact, gameObject);
        foreach (MonsterBase m in All.ToArray())
            if (m != null && m != this && m.enabled && !(m is ShadeMonster) && m.AcceptsNudge && m.ThreatLevel < 0.5f
                && (m.transform.position - windowInside).sqrMagnitude <= 25f * 25f)
                m.Nudge(windowInside);
        Debug.Log("[NosyNeighbor] gõ kính: người chơi đứng không quá lâu", this);
        EnterAway(Random.Range(35f, 60f));
    }

    private void SetVisible(bool v)
    {
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) r.enabled = v;
    }
}

