using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Đánh quái (búa / đồ ném) kiểu R.E.P.O. Tìm mục tiêu theo KHUNG BAO hình của quái (nhiều quái không có collider),
/// không xuyên tường. Host / chơi đơn: quái thật (MonsterBase). Client: bản sao NetMonsterProxy -> HitRpc nhờ host.
/// </summary>
public static class MonsterHits
{
    private static readonly List<Renderer> rendererBuffer = new List<Renderer>();

    /// <summary>
    /// Tia từ 'origin' theo 'dir' trúng quái nào trong 'range' mét (không bị tường / đồ đạc chắn trước).
    /// 'target' = MonsterBase (host) hoặc NetMonsterProxy (client).
    /// </summary>
    public static bool Find(Vector3 origin, Vector3 dir, float range, out Component target, out Vector3 point)
    {
        target = null;
        point = default;
        var ray = new Ray(origin, dir);
        float best = range;

        if (NetWorld.IsClient)
        {
            foreach (NetMonsterProxy p in Object.FindObjectsByType<NetMonsterProxy>(FindObjectsSortMode.None))
            {
                if (p == null || p.VisualObject == null) continue;
                if (Test(ray, p.VisualObject, ref best)) target = p;
            }
        }
        else
        {
            foreach (MonsterBase m in Hittable())
                if (Test(ray, m.gameObject, ref best)) target = m;
        }
        if (target == null) return false;
        point = ray.GetPoint(best);

        // Tường / đồ đạc chắn trước quái: không trúng
        GameObject owner = target is NetMonsterProxy px ? px.VisualObject : target.gameObject;
        foreach (RaycastHit h in Physics.RaycastAll(origin, dir, best, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            if (h.collider.transform.IsChildOf(owner.transform)) continue;
            if (h.collider.GetComponentInParent<PlayerTarget>() != null) continue; // chính người đánh / đồng đội
            if (h.collider.attachedRigidbody != null && !h.collider.attachedRigidbody.isKinematic && h.distance > best - 0.6f) continue; // đồ lặt vặt sát quái
            target = null;
            return false;
        }
        return true;
    }

    private static readonly List<MonsterBase> hittable = new List<MonsterBase>();

    /// <summary>(Host) Quái đánh được: đang hoạt động, hoặc đang ngủ ở phòng neo (AI tắt nhưng vẫn hiện hình - đánh thì tỉnh).</summary>
    private static List<MonsterBase> Hittable()
    {
        hittable.Clear();
        foreach (MonsterBase m in MonsterBase.All)
            if (m != null && m.isActiveAndEnabled && m.CanBeHit) hittable.Add(m);
        foreach (MonsterAnchor a in Object.FindObjectsByType<MonsterAnchor>(FindObjectsSortMode.None))
        {
            if (a == null || !a.IsDormant || !a.TryGetComponent(out MonsterBase m) || hittable.Contains(m) || !m.CanBeHit) continue;
            hittable.Add(m);
        }
        return hittable;
    }

    private static bool Test(Ray ray, GameObject go, ref float best)
    {
        if (!Bounds(go, out Bounds b)) return false;
        b.Expand(0.15f);
        if (!b.IntersectRay(ray, out float d) || d > best) return false;
        best = Mathf.Max(0f, d);
        return true;
    }

    /// <summary>Khung bao các mesh đang hiện của quái (bỏ hạt bụi / khói).</summary>
    public static bool Bounds(GameObject go, out Bounds b)
    {
        b = default;
        bool has = false;
        go.GetComponentsInChildren(false, rendererBuffer);
        foreach (Renderer r in rendererBuffer)
        {
            if (!r.enabled || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
            if (!has) { b = r.bounds; has = true; }
            else b.Encapsulate(r.bounds);
        }
        rendererBuffer.Clear();
        return has;
    }

    /// <summary>Gây đòn lên mục tiêu (client: gửi host).</summary>
    public static void Hit(Component target, float damage, Vector3 from, float stun)
    {
        if (target is MonsterBase m) m.TakeHit(damage, from, stun);
        else if (target is NetMonsterProxy p && p.IsSpawned) p.HitRpc(damage, from, stun);
    }

    // ================================================================ Đồ ném trúng quái (chỉ host / chơi đơn: host giữ vật lý)

    private const float MinImpactSpeed = 4f;

    /// <summary>
    /// Gọi trong FixedUpdate của đồ cầm được: bay nhanh (≥ 4 m/s) mà lọt vào khung bao một con quái thì gây đòn
    /// (nặng × nhanh, 6..30) + choáng 0,5..1,5 giây, rồi nảy ngược lại. Trả về thời điểm được kiểm tra tiếp.
    /// </summary>
    public static float CheckImpact(Rigidbody rb, float nextAllowed)
    {
        if (rb == null || rb.isKinematic || Time.time < nextAllowed || NetWorld.IsClient) return nextAllowed;
        Vector3 v = rb.linearVelocity;
        float speed = v.magnitude;
        if (speed < MinImpactSpeed) return nextAllowed;
        Vector3 p = rb.worldCenterOfMass;
        foreach (MonsterBase m in Hittable())
        {
            if ((m.transform.position - p).sqrMagnitude > 9f) continue; // cách xa > 3 m: bỏ qua sớm
            if (!Bounds(m.gameObject, out Bounds b) || !b.Contains(p)) continue;
            float dmg = Mathf.Clamp(rb.mass * speed * 3f, 6f, 30f);
            float stun = Mathf.Clamp(speed * 0.15f, 0.5f, 1.5f);
            if (m.TakeHit(dmg, p - v.normalized * 2f, stun))
            {
                NetSfx.Player(PlayerSfx.HammerHit, p, 0.8f, 14f, 0.15f);
                rb.linearVelocity = -v * 0.25f + Vector3.up * 1.5f; // nảy ngược khỏi quái
            }
            return Time.time + 0.6f;
        }
        return nextAllowed;
    }
}
