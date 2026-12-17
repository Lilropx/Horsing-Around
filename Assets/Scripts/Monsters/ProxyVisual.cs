using UnityEngine;

/// <summary>
/// Script CHỈ để hiển thị (rung, thở, xoay mắt...) trên prefab quái. NetMonsterProxy gỡ mọi script khi dựng bóng quái ở client,
/// trừ script đánh dấu interface này -> hiệu ứng chạy giống nhau trên host và client.
/// Không được đụng gameplay; muốn biết trạng thái quái thì đọc qua ProxyVisualState.Pose.
/// </summary>
public interface IProxyVisual { }

/// <summary>Đọc "tư thế" (MonsterBase.NetPose) của quái từ host (quái thật) hoặc client (NetMonsterProxy).</summary>
public static class ProxyVisualState
{
    public static int Pose(Component c)
    {
        MonsterBase m = c.GetComponentInParent<MonsterBase>();
        if (m != null) return m.NetPose;
        NetMonsterProxy p = c.GetComponentInParent<NetMonsterProxy>();
        return p != null ? p.Pose : 0;
    }
}
