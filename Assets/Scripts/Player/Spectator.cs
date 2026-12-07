using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Dead cam (chơi online): mình chết mà đồng đội còn sống thì xem họ chơi tiếp.
///  - Xoay quanh (mặc định): chuột xoay, lăn chuột zoom, camera không xuyên tường.
///  - Góc nhìn người đó: nhìn đúng hướng họ nhìn (ẩn capsule của họ cho khỏi che).
///  - Chuột trái / [E] người kế tiếp, chuột phải / [Q] người trước, [Space] / [C] đổi xoay quanh (V đã là phím mic) <-> góc nhìn người đó.
/// Người đang xem chết thì tự chuyển sang người khác. GameFlow bật / tắt.
/// </summary>
public class Spectator : MonoBehaviour
{
    public static Spectator Active { get; private set; }

    private const float MinDist = 1.2f, MaxDist = 4.5f;

    private Camera cam;
    private Transform camT;
    private NetPlayerAvatar target;
    private bool firstPerson;
    private float yaw, pitch = 18f, dist = 2.6f;
    private Quaternion fpRot;
    private Canvas canvas;
    private TextMeshProUGUI label;
    private int mask;
    private NetPlayerAvatar insideOf;
    // Bị mèo nhào thành bánh: nằm trên sàn nhìn quanh (vẫn nói được) tới khi bị ăn
    private bool biscuitMode;
    private float startTime;
    private float biscuitYaw, biscuitPitch = -50f;
    private TextMeshProUGUI header;

    public static Spectator Begin(Camera camera)
    {
        if (camera == null) return null;
        if (Active != null) return Active;
        var go = new GameObject("DeadCam");
        Spectator s = go.AddComponent<Spectator>();
        s.Init(camera);
        return s;
    }

    public static void End()
    {
        if (Active == null) return;
        Destroy(Active.gameObject);
    }

    private void Init(Camera camera)
    {
        Active = this;
        startTime = Time.time;
        cam = camera;
        camT = cam.transform;
        // Tách camera khỏi xác (PlayerLook / HeadBob không điều khiển nữa)
        PlayerLook look = camT.GetComponentInParent<PlayerLook>();
        if (look != null) look.enabled = false;
        camT.SetParent(null, true);
        foreach (Camera other in camT.GetComponentsInChildren<Camera>(true)) if (other != cam) other.enabled = false;
        mask = ~LayerMask.GetMask("Player", "HeldItem", "Ignore Raycast", "Interactable", "Debris");

        canvas = UIFactory.Canvas("DeadCamUI", 150, false);
        NetPlayerAvatar me = NetPlayerAvatar.Local;
        biscuitMode = me != null && me.IsBiscuit && !me.BiscuitEaten;
        biscuitYaw = camT.eulerAngles.y;
        TextMeshProUGUI head = header = UIFactory.Text(canvas.transform, "Dead", biscuitMode ? "YOU ARE A BISCUIT" : "YOU DIED", 34f, new Color(0.85f, 0.15f, 0.1f),
            new Vector2(0.5f, 1f), new Vector2(0f, -60f), new Vector2(900f, 50f), TextAlignmentOptions.Center);
        head.fontStyle = FontStyles.Bold;
        label = UIFactory.Text(canvas.transform, "Info", "", 24f, new Color(0.92f, 0.9f, 0.85f),
            new Vector2(0.5f, 0f), new Vector2(0f, 90f), new Vector2(1400f, 90f), TextAlignmentOptions.Center);
        CursorLockManager.SetLocked(true);

        Next(1);
        if (target != null)
        {
            yaw = target.transform.eulerAngles.y;
            fpRot = Quaternion.Euler(target.Pitch, yaw, 0f);
        }
    }

    private void OnDestroy()
    {
        SetInside(null);
        if (canvas != null) Destroy(canvas.gameObject);
        if (Active == this) Active = null;
    }

    private static List<NetPlayerAvatar> Alive()
    {
        var list = new List<NetPlayerAvatar>();
        foreach (NetPlayerAvatar a in NetPlayerAvatar.AllAvatars)
            if (a != null && a.IsSpawned && !a.IsOwner && !a.IsDead) list.Add(a);
        list.Sort((x, y) => x.OwnerClientId.CompareTo(y.OwnerClientId));
        return list;
    }

    private void Next(int dir)
    {
        List<NetPlayerAvatar> alive = Alive();
        if (alive.Count == 0) { target = null; SetInside(null); return; }
        int i = target != null ? alive.IndexOf(target) : -1;
        i = i < 0 ? 0 : ((i + dir) % alive.Count + alive.Count) % alive.Count;
        target = alive[i];
        SetInside(firstPerson ? target : null);
    }

    private void SetInside(NetPlayerAvatar a)
    {
        if (insideOf == a) return;
        if (insideOf != null) insideOf.SetViewedFromInside(false);
        insideOf = a;
        if (insideOf != null) insideOf.SetViewedFromInside(true);
    }

    private void LateUpdate()
    {
        if (PauseMenu.IsOpen) return; // đang mở cài đặt: chuột dùng cho menu, không xoay / đổi người xem
        if (biscuitMode && BiscuitUpdate()) return;
        if (target == null || target.IsDead || !target.IsSpawned) Next(1);
        if (target == null) { UpdateLabel(0); return; }

        Mouse m = Mouse.current;
        Keyboard kb = Keyboard.current;
        if (m != null && m.leftButton.wasPressedThisFrame || kb != null && kb.eKey.wasPressedThisFrame) Next(1);
        if (m != null && m.rightButton.wasPressedThisFrame || kb != null && kb.qKey.wasPressedThisFrame) Next(-1);
        if (kb != null && (kb.cKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
        {
            firstPerson = !firstPerson;
            SetInside(firstPerson ? target : null);
            if (!firstPerson) yaw = target.transform.eulerAngles.y;
        }

        float dt = Time.unscaledDeltaTime;
        if (firstPerson)
        {
            // Nhìn qua mắt người đó (làm mượt vì hướng nhìn gửi qua mạng ~15 lần/giây)
            Quaternion want = Quaternion.Euler(Mathf.Clamp(target.Pitch, -85f, 85f), target.transform.eulerAngles.y, 0f);
            fpRot = Quaternion.Slerp(fpRot, want, 1f - Mathf.Exp(-14f * dt));
            camT.SetPositionAndRotation(target.EyePosition, fpRot);
        }
        else
        {
            if (m != null)
            {
                Vector2 d = m.delta.ReadValue() * 0.12f;
                yaw += d.x;
                pitch = Mathf.Clamp(pitch - d.y, -25f, 70f);
                float scroll = m.scroll.ReadValue().y;
                if (Mathf.Abs(scroll) > 0.01f) dist = Mathf.Clamp(dist - Mathf.Sign(scroll) * 0.3f, MinDist, MaxDist);
            }
            Vector3 pivot = target.transform.position + Vector3.up * 0.75f;
            Quaternion rot = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 back = rot * Vector3.back;
            float d2 = dist;
            if (Physics.SphereCast(pivot, 0.15f, back, out RaycastHit hit, dist, mask, QueryTriggerInteraction.Ignore))
                d2 = Mathf.Max(0.3f, hit.distance - 0.05f); // không xuyên tường
            camT.SetPositionAndRotation(pivot + back * d2, rot);
            fpRot = rot;
        }
        UpdateLabel(Alive().Count);
    }

    /// <summary>Góc nhìn của cái bánh: camera sát mặt bánh, chuột nhìn quanh. true = còn là bánh (bỏ qua dead cam).</summary>
    private bool BiscuitUpdate()
    {
        NetPlayerAvatar me = NetPlayerAvatar.Local;
        Transform crumb = me != null ? me.CorpseTransform : null;
        if (me == null || me.BiscuitEaten || (crumb == null && Time.time > startTime + 3f))
        {
            biscuitMode = false;
            if (header != null) header.text = "YOU WERE EATEN";
            ScreenOverlay.Instance?.Toast("A teammate ate you. Crunchy.", 3f);
            return false;
        }
        if (crumb == null) return true;
        Mouse m = Mouse.current;
        if (m != null)
        {
            Vector2 d = m.delta.ReadValue() * 0.12f;
            biscuitYaw += d.x;
            biscuitPitch = Mathf.Clamp(biscuitPitch - d.y, -88f, 30f);
        }
        camT.SetPositionAndRotation(crumb.position + Vector3.up * 0.18f, Quaternion.Euler(biscuitPitch, biscuitYaw, 0f));
        if (label != null)
            label.text = "You got kneaded into a biscuit. You can still <b>talk</b> - nothing else.\n" +
                         "<size=80%>A teammate can eat you to heal (+40 HP). [Mouse] look around</size>";
        return true;
    }

    private void UpdateLabel(int alive)
    {
        if (label == null) return;
        if (target == null) { label.text = "Everyone is down..."; return; }
        string mode = firstPerson ? "their view" : "orbit";
        string state = target.IsHidden ? "  (hiding)" : "";
        label.text = $"Spectating <b>{target.PlayerName}</b>{state}   -   {alive} still alive   -   {mode}\n" +
                     "<size=80%>[Mouse] look   [LMB / E] next   [RMB / Q] previous   [Space / C] orbit / their view</size>";
    }
}
