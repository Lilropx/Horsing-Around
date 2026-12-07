using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Góc trên phải khi chơi online: mã phòng (để rủ thêm bạn), số người, trạng thái mic.
/// Báo khi có người vào / rời phòng. Chỉ hiện trong scene level.
/// </summary>
public class NetHUD : MonoBehaviour
{
    private Canvas canvas;
    private TextMeshProUGUI roomText, micText;
    private int lastCount = -1;

    private void Update()
    {
        bool show = NetSession.InSession && NetSession.IsGameScene(SceneManager.GetActiveScene());
        if (!show)
        {
            if (canvas != null) canvas.gameObject.SetActive(false);
            lastCount = -1;
            return;
        }
        if (canvas == null) Build();
        canvas.gameObject.SetActive(true);

        int count = NetSession.PlayerCount;
        roomText.text = $"ROOM  <b>{NetSession.JoinCode}</b>    {count}/{NetSession.MaxPlayers}";
        if (lastCount >= 0 && count != lastCount && ScreenOverlay.Instance != null)
            ScreenOverlay.Instance.Toast(count > lastCount ? "A coworker joined the job" : "A coworker left the job", 2.5f);
        lastCount = count;

        if (ProximityVoice.StatusText != null) { micText.text = ProximityVoice.StatusText; micText.color = new Color(1f, 0.75f, 0.3f, 0.8f); }
        else if (!ProximityVoice.Connected) micText.text = "";
        else if (ProximityVoice.MicMuted) { micText.text = "[V] MIC MUTED"; micText.color = new Color(1f, 0.35f, 0.3f, 0.9f); }
        else { micText.text = "[V] MIC ON"; micText.color = new Color(0.55f, 1f, 0.6f, 0.85f); }
    }

    private void Build()
    {
        canvas = UIFactory.Canvas("NetHUD", 40, persistent: false);
        DontDestroyOnLoad(canvas.gameObject);
        canvas.GetComponent<UnityEngine.UI.GraphicRaycaster>().enabled = false;
        roomText = UIFactory.Text(canvas.transform, "Room", "", 26, new Color(1f, 1f, 1f, 0.75f),
            new Vector2(1f, 1f), new Vector2(-230f, -36f), new Vector2(420f, 40f), TextAlignmentOptions.Right);
        micText = UIFactory.Text(canvas.transform, "Mic", "", 22, Color.white,
            new Vector2(1f, 1f), new Vector2(-230f, -70f), new Vector2(420f, 34f), TextAlignmentOptions.Right);
    }

    private void OnDestroy()
    {
        if (canvas != null) Destroy(canvas.gameObject);
    }
}
