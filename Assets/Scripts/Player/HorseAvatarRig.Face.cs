using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Mặt của model ngựa:
///  - Mắt: tròng + đồng tử tách khỏi lưới da (lúc dựng) thành 2 con mắt riêng gắn vào xương Head -> đảo được.
///  - Liếc: thỉnh thoảng đảo mắt nhìn người chơi khác ở gần (ưu tiên người đang nói), đầu ngoái theo một chút; lúc khác đảo mắt vu vơ.
///  - Chớp: mí mắt (vỏ bán cầu màu lông) sập xuống rồi mở, thỉnh thoảng chớp 2 lần; chết thì nhắm hẳn.
///  - Miệng: hàm dưới mở theo độ to giọng nói thật (Vivox), nhấp nhô theo âm tiết.
/// </summary>
public partial class HorseAvatarRig
{
    /// <summary>Mọi model đang có (để nhìn nhau).</summary>
    private static readonly List<HorseAvatarRig> All = new List<HorseAvatarRig>();
    /// <summary>Điểm nhìn thêm (vd camera ô xem trước ở menu).</summary>
    public static readonly List<Transform> ExtraLookTargets = new List<Transform>();

    /// <summary>Người khác có nên nhìn model này không (còn sống, không trốn). NetPlayerAvatar cập nhật.</summary>
    [System.NonSerialized] public bool Lookable = true;
    /// <summary>Độ to giọng nói 0..1 (NetPlayerAvatar lấy từ Vivox). Talking = true mà Voice = 0 thì nhép giả.</summary>
    [System.NonSerialized] public float Voice;

    private class Eye
    {
        public Transform root, pupil, lid;
        public Quaternion pupilRest;
        public Vector3 forward;  // hướng nhìn thẳng (hệ Head)
    }

    private readonly List<Eye> eyes = new List<Eye>();
    private readonly List<Renderer> faceRenderers = new List<Renderer>();
    private Vector3 headUp = Vector3.up, headRight = Vector3.right;
    private Vector3 lookDir;            // hướng mắt đang nhìn (thế giới), làm mượt
    private Vector3 saccade;            // lệch ngẫu nhiên khi nhìn vu vơ
    private HorseAvatarRig lookAt;
    private Transform lookAtExtra;
    private float lookTimer = 1.5f, headTurn, blinkT = -1f, nextBlink = 2f, mouthPhase, mouthOpen;
    private bool doubleBlink;
    private float lidClosed;            // 0 mở .. 1 nhắm

    private const float LidOpenAngle = -125f; // mí giấu lên trong mí sẵn có của model

    private static readonly Dictionary<Mesh, Mesh> strippedCache = new Dictionary<Mesh, Mesh>();

    private void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    private void OnDisable() => All.Remove(this);

    // ================================================================ Dựng mắt

    private void BuildFace()
    {
        if (head == null || skins == null || skins.Length == 0) return;
        SkinnedMeshRenderer smr = skins[0];
        Mesh src = smr.sharedMesh;
        if (src == null || !src.isReadable) return;
        int white = -1, pupil = -1, headMat = -1;
        Material[] mats = smr.sharedMaterials;
        for (int i = 0; i < mats.Length; i++)
        {
            string n = mats[i] != null ? mats[i].name : "";
            if (n == "EyeWhite") white = i;
            else if (n == "EyePupil") pupil = i;
            else if (n == "HorseHead") headMat = i;
        }
        if (white < 0 || pupil < 0 || white >= src.subMeshCount || pupil >= src.subMeshCount) return;
        // Chốt an toàn: FBX xuất lại có thể đổi thứ tự material -> slot "EyeWhite" trỏ nhầm phần khác (vd. bờm)
        // -> mí mắt bán cầu phình thành khối cầu trùm đầu. Cả 2 mắt chỉ ~17% kích thước toàn thân (bờm ~65%).
        float body = src.bounds.size.magnitude;
        if (src.GetSubMesh(white).bounds.size.magnitude > body * 0.3f || src.GetSubMesh(pupil).bounds.size.magnitude > body * 0.3f)
        {
            Debug.LogWarning($"[HorseAvatarRig] Slot material EyeWhite/EyePupil không khớp lưới mắt trên '{name}' (thứ tự material lệch so với FBX). " +
                             "Bỏ qua dựng mắt - gán lại material của prefab theo thứ tự trong FBX.", this);
            return;
        }
        int headIdx = System.Array.IndexOf(smr.bones, head);
        if (headIdx < 0) return;
        Matrix4x4 toHead = src.bindposes[headIdx]; // lưới -> hệ xương Head (lúc bind)

        Vector3[] verts = src.vertices;
        Vector3[] normals = src.normals;
        // Hướng lên / phải của đầu (hệ Head): lấy từ model lúc đang đứng dáng Idle
        headUp = head.InverseTransformDirection(transform.up).normalized;
        headRight = head.InverseTransformDirection(transform.right).normalized;

        foreach (float side in new[] { -1f, 1f })
        {
            Mesh whiteMesh = Extract(src, white, verts, normals, toHead, side, out Bounds wb);
            Mesh pupilMesh = Extract(src, pupil, verts, normals, toHead, side, out Bounds pb);
            if (whiteMesh == null) continue;
            float radius = Mathf.Max(wb.extents.x, wb.extents.y, wb.extents.z);
            var e = new Eye();
            e.root = new GameObject(side < 0f ? "Eye_R" : "Eye_L").transform;
            e.root.SetParent(head, false);
            e.root.localPosition = wb.center;
            e.root.localRotation = Quaternion.identity;
            AddPart(e.root, "White", Recenter(whiteMesh, wb.center), mats[white], smr);
            if (pupilMesh != null)
            {
                e.pupil = new GameObject("PupilPivot").transform;
                e.pupil.SetParent(e.root, false);
                Mesh pm = Recenter(pupilMesh, wb.center);
                AddPart(e.pupil, "Pupil", pm, mats[pupil], smr);
                var pv = new List<Vector3>();
                pm.GetVertices(pv);
                foreach (Vector3 p in pv) radius = Mathf.Max(radius, p.magnitude); // đồng tử lồi ra ngoài nhãn cầu: mí phải trùm cả nó
                e.forward = (pb.center - wb.center).normalized;
            }
            else e.forward = head.InverseTransformDirection(transform.forward).normalized;
            e.pupilRest = Quaternion.identity;
            // Mí: vỏ bán cầu hơi to hơn nhãn cầu, úp về phía trước khi nhắm
            if (headMat >= 0)
            {
                e.lid = new GameObject("Lid").transform;
                e.lid.SetParent(e.root, false);
                var lidPart = AddPart(e.lid, "LidMesh", LidMesh(radius * 1.06f), mats[headMat], smr);
                lidPart.transform.localRotation = Quaternion.LookRotation(e.forward, headUp);
                lidPart.gameObject.AddComponent<FaceTint>().materialName = "HorseHead";
            }
            eyes.Add(e);
        }
        if (eyes.Count == 0) return;

        // Bỏ tròng + đồng tử khỏi lưới da (dùng chung 1 bản đã bỏ cho mọi người chơi)
        if (!strippedCache.TryGetValue(src, out Mesh stripped) || stripped == null)
        {
            stripped = Instantiate(src);
            stripped.name = src.name + "_NoEyes";
            stripped.SetTriangles(new int[0], white);
            stripped.SetTriangles(new int[0], pupil);
            strippedCache[src] = stripped;
        }
        smr.sharedMesh = stripped;
        lookDir = transform.forward;
        SetLids(0f);
    }

    /// <summary>Lấy các tam giác của 1 submesh thuộc 1 bên mắt (x &lt; 0 hoặc &gt; 0 trong lưới), đổi sang hệ Head.</summary>
    private static Mesh Extract(Mesh src, int sub, Vector3[] verts, Vector3[] normals, Matrix4x4 toHead, float side, out Bounds bounds)
    {
        int[] tris = src.GetTriangles(sub);
        var map = new Dictionary<int, int>();
        var v = new List<Vector3>();
        var n = new List<Vector3>();
        var t = new List<int>();
        bounds = default;
        for (int i = 0; i < tris.Length; i += 3)
        {
            Vector3 c = (verts[tris[i]] + verts[tris[i + 1]] + verts[tris[i + 2]]) / 3f;
            if (Mathf.Sign(c.x) != side) continue;
            for (int k = 0; k < 3; k++)
            {
                int idx = tris[i + k];
                if (!map.TryGetValue(idx, out int ni))
                {
                    ni = v.Count;
                    map[idx] = ni;
                    Vector3 p = toHead.MultiplyPoint3x4(verts[idx]);
                    v.Add(p);
                    n.Add(normals.Length > idx ? toHead.MultiplyVector(normals[idx]).normalized : Vector3.up);
                    if (ni == 0) bounds = new Bounds(p, Vector3.zero); else bounds.Encapsulate(p);
                }
                t.Add(ni);
            }
        }
        if (t.Count == 0) return null;
        var m = new Mesh { name = "Eye" };
        m.SetVertices(v);
        m.SetNormals(n);
        m.SetTriangles(t, 0);
        return m;
    }

    private static Mesh Recenter(Mesh m, Vector3 center)
    {
        var v = new List<Vector3>();
        m.GetVertices(v);
        for (int i = 0; i < v.Count; i++) v[i] -= center;
        m.SetVertices(v);
        m.RecalculateBounds();
        return m;
    }

    private MeshRenderer AddPart(Transform parent, string n, Mesh mesh, Material mat, SkinnedMeshRenderer like)
    {
        var go = new GameObject(n);
        go.transform.SetParent(parent, false);
        go.layer = like.gameObject.layer;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.enabled = like.enabled;
        faceRenderers.Add(r);
        return r;
    }

    /// <summary>Bán cầu (úp về +Z), mặt ngoài + mặt trong (nhìn từ trong hốc mắt cũng không thủng).</summary>
    private static Mesh LidMesh(float r)
    {
        const int Lat = 8, Lon = 16;
        var v = new List<Vector3>();
        var n = new List<Vector3>();
        var t = new List<int>();
        for (int i = 0; i <= Lat; i++)
        {
            float a = Mathf.PI * 0.5f * i / Lat; // 0 = đỉnh trước, 90 = vành
            for (int j = 0; j <= Lon; j++)
            {
                float b = Mathf.PI * 2f * j / Lon;
                var d = new Vector3(Mathf.Sin(a) * Mathf.Cos(b), Mathf.Sin(a) * Mathf.Sin(b), Mathf.Cos(a));
                v.Add(d * r);
                n.Add(d);
            }
        }
        int row = Lon + 1, count = v.Count;
        for (int i = 0; i < Lat; i++)
            for (int j = 0; j < Lon; j++)
            {
                int a = i * row + j, b = a + row;
                t.AddRange(new[] { a, b, a + 1, a + 1, b, b + 1 });
            }
        // Mặt trong
        for (int i = 0; i < count; i++) { v.Add(v[i] * 0.98f); n.Add(-n[i]); }
        int baseCount = t.Count;
        for (int i = 0; i < baseCount; i += 3) t.AddRange(new[] { t[i] + count, t[i + 2] + count, t[i + 1] + count });
        var m = new Mesh { name = "Lid" };
        m.SetVertices(v);
        m.SetNormals(n);
        m.SetTriangles(t, 0);
        return m;
    }

    private void SetLids(float closed)
    {
        lidClosed = closed;
        foreach (Eye e in eyes)
        {
            if (e.lid == null) continue;
            // Mở: xoay ngược lên (giấu trong mí sẵn có) - Nhắm: úp kín phía trước
            e.lid.localRotation = Quaternion.AngleAxis(Mathf.Lerp(LidOpenAngle, 0f, closed), headRight);
        }
    }

    // ================================================================ Mỗi frame (sau animation)

    private void UpdateFace(float dt, Vector3 right)
    {
        UpdateMouth(dt, right);
        if (eyes.Count == 0) return;
        UpdateBlink(dt);
        UpdateGaze(dt);
    }

    private void UpdateMouth(float dt, Vector3 right)
    {
        float want = 0f;
        if (!Dead && Talking)
        {
            // Âm tiết: nhịp ~6 Hz lên xuống, biên độ theo độ to thật
            mouthPhase += dt * Mathf.Lerp(9f, 15f, Mathf.PerlinNoise(Time.time * 0.7f, 0.3f));
            float syll = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(mouthPhase));
            float loud = Voice > 0.01f ? Mathf.Clamp01(Voice * 1.6f) : 0.6f;
            want = Mathf.Clamp01(0.12f + loud * syll);
        }
        // Mở nhanh, khép nhanh hơn chút (bật âm)
        mouthOpen = Mathf.Lerp(mouthOpen, want, 1f - Mathf.Exp((want > mouthOpen ? -28f : -18f) * dt));
        if (jaw != null && mouthOpen > 0.001f) jaw.rotation = Quaternion.AngleAxis(mouthOpen * 17f, right) * jaw.rotation;
    }

    private void UpdateBlink(float dt)
    {
        if (Dead) { SetLids(Mathf.MoveTowards(lidClosed, 1f, dt * 4f)); return; }
        if (blinkT < 0f)
        {
            nextBlink -= dt;
            if (nextBlink <= 0f) { blinkT = 0f; doubleBlink = Random.value < 0.18f; }
            else if (lidClosed > 0f) SetLids(Mathf.MoveTowards(lidClosed, 0f, dt * 6f)); // sống lại / vừa chết xong
            return;
        }
        // Sập 0.07 s, giữ 0.04 s, mở 0.12 s
        blinkT += dt;
        float c;
        if (blinkT < 0.07f) c = blinkT / 0.07f;
        else if (blinkT < 0.11f) c = 1f;
        else if (blinkT < 0.23f) c = 1f - (blinkT - 0.11f) / 0.12f;
        else
        {
            c = 0f;
            blinkT = -1f;
            if (doubleBlink) { doubleBlink = false; nextBlink = 0.12f; }
            else nextBlink = Random.Range(2.2f, 6f);
        }
        SetLids(c);
    }

    private void UpdateGaze(float dt)
    {
        Vector3 eyePos = head.position;
        lookTimer -= dt;
        if (lookTimer <= 0f) PickLookTarget(eyePos);
        if (lookAt != null && (!lookAt.isActiveAndEnabled || !lookAt.Lookable)) lookAt = null;

        Vector3 fwd = transform.forward;
        Vector3 want = fwd + saccade;
        bool atSomeone = false;
        if (!Dead)
        {
            Vector3? target = lookAt != null ? lookAt.head != null ? lookAt.head.position : lookAt.transform.position : lookAtExtra != null ? lookAtExtra.position : (Vector3?)null;
            if (target.HasValue)
            {
                Vector3 d = target.Value - eyePos;
                if (d.sqrMagnitude > 0.01f && Vector3.Dot(d.normalized, fwd) > -0.1f) { want = d.normalized; atSomeone = true; }
            }
        }
        else want = fwd;
        // Mắt đảo nhanh (giật như mắt thật)
        lookDir = Vector3.Slerp(lookDir.sqrMagnitude > 0.1f ? lookDir : fwd, want.normalized, 1f - Mathf.Exp(-22f * dt));

        // Đầu ngoái theo 1 phần (tối đa ~18 độ ngang)
        float yaw = Vector3.SignedAngle(Vector3.ProjectOnPlane(fwd, transform.up), Vector3.ProjectOnPlane(lookDir, transform.up), transform.up);
        float wantTurn = atSomeone ? Mathf.Clamp(yaw * 0.35f, -18f, 18f) : 0f;
        headTurn = Mathf.Lerp(headTurn, wantTurn, 1f - Mathf.Exp(-5f * dt));
        if (Mathf.Abs(headTurn) > 0.05f)
        {
            if (neck != null) neck.rotation = Quaternion.AngleAxis(headTurn * 0.4f, transform.up) * neck.rotation;
            head.rotation = Quaternion.AngleAxis(headTurn * 0.6f, transform.up) * head.rotation;
        }

        foreach (Eye e in eyes)
        {
            if (e.pupil == null) continue;
            Vector3 local = head.InverseTransformDirection(lookDir);
            Quaternion q = Quaternion.FromToRotation(e.forward, local);
            // Giới hạn đảo mắt ~28 độ (đồng tử không lọt ra sau nhãn cầu)
            q.ToAngleAxis(out float ang, out Vector3 axis);
            if (ang > 180f) ang -= 360f;
            e.pupil.localRotation = Quaternion.AngleAxis(Mathf.Clamp(ang, -28f, 28f), axis);
        }
    }

    private void PickLookTarget(Vector3 eyePos)
    {
        lookAt = null;
        lookAtExtra = null;
        saccade = Vector3.zero;
        float r = Random.value;
        if (r < 0.62f)
        {
            // Ai ở gần, phía trước: người đang nói được ưu tiên
            HorseAvatarRig best = null;
            float bestScore = 0f;
            foreach (HorseAvatarRig o in All)
            {
                if (o == null || o == this || !o.Lookable || o.Dead) continue;
                Vector3 d = (o.head != null ? o.head.position : o.transform.position) - eyePos;
                float dist = d.magnitude;
                if (dist > 7f || dist < 0.2f) continue;
                float front = Vector3.Dot(d / dist, transform.forward);
                if (front < 0.05f) continue;
                float score = front * (1f - dist / 8f) * (o.Talking ? 2.5f : 1f) * Random.Range(0.7f, 1.3f);
                if (score > bestScore) { bestScore = score; best = o; }
            }
            lookAt = best;
            if (best == null)
                foreach (Transform t in ExtraLookTargets)
                    if (t != null && t.gameObject.activeInHierarchy && Vector3.Distance(t.position, eyePos) < 8f) { lookAtExtra = t; break; }
        }
        if (lookAt == null && lookAtExtra == null && r < 0.85f)
            saccade = transform.right * Random.Range(-0.45f, 0.45f) + transform.up * Random.Range(-0.2f, 0.25f); // đảo mắt vu vơ
        lookTimer = lookAt != null || lookAtExtra != null ? Random.Range(0.9f, 2.6f) : Random.Range(1.2f, 3.5f);
    }

    // ================================================================ Liên quan hiển thị / màu / xác

    private void SetFaceVisible(bool on)
    {
        foreach (Renderer r in faceRenderers) if (r != null) r.enabled = on;
    }

    private void TintFace(Color headColor)
    {
        foreach (Renderer r in faceRenderers)
        {
            if (r == null || !r.TryGetComponent(out FaceTint ft) || ft.materialName != "HorseHead") continue;
            var mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb);
            mpb.SetColor("_BaseColor", headColor);
            mpb.SetColor("_Color", headColor);
            r.SetPropertyBlock(mpb);
        }
    }

    /// <summary>Chép mắt + mí (vật thể riêng, không nằm trong lưới da) vào xác.</summary>
    private void CopyFaceTo(Transform corpseRoot)
    {
        foreach (Renderer r in faceRenderers)
        {
            if (r == null || !r.TryGetComponent(out MeshFilter mf)) continue;
            var go = new GameObject(r.name);
            go.transform.SetParent(corpseRoot, false);
            go.transform.SetPositionAndRotation(r.transform.position, r.transform.rotation);
            go.transform.localScale = r.transform.lossyScale;
            go.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = r.sharedMaterial;
            var mpb = new MaterialPropertyBlock();
            r.GetPropertyBlock(mpb);
            mr.SetPropertyBlock(mpb);
        }
    }
}

/// <summary>Đánh dấu phần mặt nhận màu theo vật liệu nào (mí mắt = màu lông đầu).</summary>
public class FaceTint : MonoBehaviour { public string materialName; }
