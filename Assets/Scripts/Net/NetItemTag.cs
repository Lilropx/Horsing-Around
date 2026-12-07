using UnityEngine;

/// <summary>(Host, online) Báo cả phòng khi một món đồ bị huỷ ở host (thợ mù lấy mất, rơi khỏi bản đồ...).</summary>
public class NetItemTag : MonoBehaviour
{
    public int itemId = -1;

    private void OnDestroy()
    {
        if (itemId >= 0 && gameObject.scene.isLoaded) NetWorld.OnHostItemDestroyed(itemId);
    }
}
