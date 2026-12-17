using UnityEngine;

/// <summary>
/// Tia nhắm tương tác KHÔNG xuyên tường. Trước đây PlayerInteract chỉ dò layer Interactable nên tia đi xuyên tường
/// (chui tủ, bấm công tắc, nhặt đồ... ở phòng bên cạnh). Giờ dò cả vật rắn: gặp tường / đồ đạc trước thì bị chặn.
///  - Collider thuộc 'targetMask' gặp đầu tiên -> chọn.
///  - Collider rắn khác: nếu thuộc một Interactable (vd. thân tủ ở layer Default) -> chọn luôn; không thì CHẶN.
///  - Trigger không thuộc targetMask (vùng phòng, đinh gỉ, cảm biến...) -> bỏ qua, không chặn.
///  - Bỏ qua thân người chơi, đồ đang cầm, mảnh vụn.
/// </summary>
public static class InteractRay
{
    private static readonly RaycastHit[] Buffer = new RaycastHit[32];
    private static int blockMask = -1;

    /// <summary>Lớp vật rắn chắn tia tương tác.</summary>
    public static int BlockMask
    {
        get
        {
            if (blockMask == -1)
                blockMask = ~LayerMask.GetMask("Player", "HeldItem", "Debris", "Ignore Raycast", "UI", "TransparentFX");
            return blockMask;
        }
    }

    public static bool Cast(Vector3 origin, Vector3 dir, float distance, int targetMask, Transform ignoreRoot, out RaycastHit result,
        bool solidInteractableCounts = true)
    {
        result = default;
        int n = Physics.RaycastNonAlloc(origin, dir, Buffer, distance, targetMask | BlockMask, QueryTriggerInteraction.Collide);
        if (n == 0) return false;
        System.Array.Sort(Buffer, 0, n, HitComparer.Instance);
        for (int i = 0; i < n; i++)
        {
            RaycastHit h = Buffer[i];
            Collider c = h.collider;
            if (c == null) continue;
            if (ignoreRoot != null && c.transform.IsChildOf(ignoreRoot)) continue;
            if (((1 << c.gameObject.layer) & targetMask) != 0) { result = h; return true; }
            if (c.isTrigger) continue;
            if (solidInteractableCounts && c.GetComponentInParent<Interactable>() != null) { result = h; return true; }
            // Mặt ngăn kéo / cánh tủ nằm sát (trùng mặt phẳng) thân tủ: vật tương tác ngay sau trong 3 cm vẫn được chọn
            for (int j = i + 1; j < n && Buffer[j].distance - h.distance <= 0.03f; j++)
            {
                Collider cj = Buffer[j].collider;
                if (cj == null || (ignoreRoot != null && cj.transform.IsChildOf(ignoreRoot))) continue;
                if (((1 << cj.gameObject.layer) & targetMask) != 0) { result = Buffer[j]; return true; }
            }
            return false; // tường / đồ rắn chắn trước
        }
        return false;
    }

    private sealed class HitComparer : System.Collections.Generic.IComparer<RaycastHit>
    {
        public static readonly HitComparer Instance = new HitComparer();
        public int Compare(RaycastHit a, RaycastHit b) => a.distance.CompareTo(b.distance);
    }
}
