using UnityEngine;

/// <summary>
/// Báo tiến độ nhiệm vụ khi object bị huỷ trong lúc chơi (vd: vết bẩn lau xong tự Destroy).
/// Không báo khi huỷ do đóng/đổi scene hoặc khi bị Suppress() (xoá cùng căn nhà cũ).
/// </summary>
public class QuestReportOnDestroy : MonoBehaviour
{
    public string questId;
    public int amount = 1;

    private bool suppressed;

    /// <summary>Gọi trước khi xoá object mà không phải do làm xong nhiệm vụ.</summary>
    public void Suppress() => suppressed = true;

    private void OnDestroy()
    {
        // Không dùng 'enabled' ở đây: trong OnDestroy của Destroy() thường nó không đáng tin
        if (suppressed || !gameObject.scene.isLoaded || string.IsNullOrEmpty(questId)) return;
        QuestLog.Report(questId, amount);
    }
}
