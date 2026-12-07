using TMPro;
using UnityEngine;

public class PlayerUI : MonoBehaviour
{
    [SerializeField] private TMP_Text interactionPrompt;
    [SerializeField] private TMP_Text playerHint;

    public void UpdateInteractionPrompt(string text) => SetText(interactionPrompt, text);
    public void UpdatePlayerHint(string text) => SetText(playerHint, text);

    // Chỉ gán khi nội dung thay đổi -> tránh TMP rebuild mesh mỗi frame
    private static void SetText(TMP_Text label, string text)
    {
        if (label == null) return;
        text ??= string.Empty;
        if (label.text == text) return;
        label.text = text;
    }
}