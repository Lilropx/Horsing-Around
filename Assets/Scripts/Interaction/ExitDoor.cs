using UnityEngine;

/// <summary>
/// Cửa chính của sảnh vào. Làm xong đủ việc (GameFlow.CanLeave) thì nhấn E để rời nhà = thắng.
/// Chưa đủ thì cửa không mở, báo tiến độ còn thiếu.
/// RoomModuleBuilder gắn sẵn lên "FrontDoor" của Start_Foyer.
/// </summary>
public class ExitDoor : Interactable
{
    private GameFlow flow;

    private GameFlow Flow => flow != null ? flow : flow = FindFirstObjectByType<GameFlow>();

    public override string OnLook()
    {
        if (TutorialDirector.Instance != null)
            return TutorialDirector.Instance.AllDone ? "[E] Leave - start the real job" : "Finish the tutorial first";
        return OnLookGame();
    }

    private string OnLookGame()
    {
        if (Flow == null) return "Leave the house";
        if (Flow.CanLeave) return "[E] Leave the house";
        return $"Finish the job first ({Mathf.FloorToInt(Flow.JobProgress * 100f)}% / {Mathf.CeilToInt(Flow.JobRequired * 100f)}%)";
    }

    protected override void Interact()
    {
        if (TutorialDirector.Instance != null) { TutorialDirector.Instance.TryLeave(); return; }
        if (Flow == null) return;
        if (Flow.CanLeave)
        {
            AudioLibrary.PlayAt("Doors/Creak", transform.position, 0.8f, 15f, ProceduralAudio.Creak);
            if (NetWorld.Active) NetWorld.RequestWin(); // online: host kiểm tra rồi cả phòng cùng thắng
            else Flow.Win();
        }
        else
        {
            AudioLibrary.PlayAt("Doors/Locked", transform.position, 0.8f, 12f, ProceduralAudio.Knock);
            ScreenOverlay.Instance.Toast("The job isn't finished yet", 2.5f);
        }
    }
}
