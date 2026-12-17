using UnityEngine;

/// <summary>
/// Collider nội thất BÁM SÁT HÌNH. Prefab nội thất (FurnitureGenerator / gói LowPoly) chỉ có MỘT hộp collider bao trọn cả món:
/// giường có đầu giường cao 1,25 m -> cả cái giường thành khối cao 1,25 m (không nhảy lên đệm được), ghế sofa thành khối
/// cao bằng tựa lưng, hộp to hơn hình -> chặn mất khe giữa hai món đồ.
///
/// Lúc sinh nhà (LightingDirector, sau khi dựng ngăn kéo / cánh tủ, TRƯỚC khi bake NavMesh) mọi món trong các nhóm "Furniture":
///  - thêm MeshCollider (không lồi) cho từng phần có hình -> đứng / nhảy lên được đúng mặt đồ, đi lọt khe thật;
///  - tắt hộp bao cũ (tắt ngay, không Destroy, để NavMesh bake ngay sau đó thấy đúng hình mới);
///  - chừa lại: ngăn kéo / cánh tủ (StorageCompartment, đã có collider bấm được riêng), đồ có Rigidbody, đồ tương tác
///    (Interactable ở gốc), phần đã có collider riêng, mesh không đọc được (giữ hộp cũ cho cả món).
/// Chạy giống nhau trên mọi máy (nhà sinh theo seed) -> va chạm khớp nhau khi chơi online.
/// </summary>
public static class FurnitureColliders
{
    public static int Fit(LevelGenerator gen)
    {
        if (gen == null) return 0;
        int fitted = 0;
        foreach (RoomModule room in gen.Rooms)
        {
            if (room == null) continue;
            foreach (Transform t in room.GetComponentsInChildren<Transform>(true))
            {
                if (t.name != "Furniture") continue;
                foreach (Transform item in t)
                    if (FitItem(item)) fitted++;
            }
        }
        Physics.SyncTransforms();
        return fitted;
    }

    private static bool FitItem(Transform item)
    {
        if (!item.TryGetComponent(out BoxCollider box) || box.isTrigger || !box.enabled) return false;
        if (item.GetComponent<Rigidbody>() != null || item.GetComponent<Interactable>() != null) return false;

        // Mọi phần có hình phải đọc được mesh (MeshCollider cần), không thì giữ hộp cũ
        MeshFilter[] parts = item.GetComponentsInChildren<MeshFilter>(true);
        int usable = 0;
        foreach (MeshFilter mf in parts)
        {
            if (Skip(mf, item)) continue;
            if (!mf.sharedMesh.isReadable) return false;
            usable++;
        }
        if (usable == 0) return false;

        foreach (MeshFilter mf in parts)
        {
            if (Skip(mf, item)) continue;
            var mc = mf.gameObject.AddComponent<MeshCollider>();
            mc.sharedMesh = mf.sharedMesh;
            mc.convex = false;
            mf.gameObject.layer = item.gameObject.layer; // cùng layer (NavMesh / tầm nhìn quái xét như cũ)
        }
        box.enabled = false;
        return true;
    }

    private static bool Skip(MeshFilter mf, Transform root)
    {
        if (mf == null || mf.sharedMesh == null) return true;
        if (mf.TryGetComponent(out MeshRenderer mr) && !mr.enabled) return true;
        // Phần đã có collider riêng (mặt ngăn kéo...). Gốc thì khác: collider ở gốc chính là hộp bao sắp bị tắt.
        if (mf.transform != root && mf.GetComponent<Collider>() != null) return true;
        // Nằm trong ngăn kéo / cánh tủ / vật cầm được / thứ tương tác: có collider và cách xử lý riêng
        for (Transform p = mf.transform; p != null && p != root; p = p.parent)
            if (p.GetComponent<StorageCompartment>() != null || p.GetComponent<Rigidbody>() != null || p.GetComponent<Interactable>() != null)
                return true;
        return false;
    }
}
