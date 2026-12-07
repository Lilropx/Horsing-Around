using UnityEngine;

/// <summary>
/// Đặt trên object có Animator của model Land Shark (FBX). Nhận Animation Event từ clip
/// và chuyển cho FloorShark ở object cha (Animation Event chỉ gọi được hàm trên chính object có Animator).
/// </summary>
public class FloorSharkAnimEvents : MonoBehaviour
{
    private FloorShark shark;

    private void Awake()
    {
        shark = GetComponentInParent<FloorShark>();
    }

    /// <summary>Clip "Bite", frame 10 (normalized 0.556): hàm sập xuống.</summary>
    public void OnBiteHit()
    {
        if (shark != null) shark.OnBiteHit();
    }
}
