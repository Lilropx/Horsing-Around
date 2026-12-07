using System;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// Một dòng trong menu Controls: tên hành động + nút hiện phím hiện tại.
/// Bấm nút -> "PRESS A KEY..." -> bấm phím mới (Esc để huỷ). ControlsPanel tạo các dòng này.
/// </summary>
public class RebindRow : MonoBehaviour
{
    /// <summary>Đang chờ người chơi bấm phím (MainMenu dùng để không xử lý Esc = Back).</summary>
    public static bool IsRebinding { get; private set; }

    [SerializeField] private TMP_Text actionLabel;
    [SerializeField] private TMP_Text bindingLabel;
    [SerializeField] private Button button;

    private InputAction action;
    private int bindingIndex;
    private Action onChanged;
    private InputActionRebindingExtensions.RebindingOperation operation;

    /// <summary>Gán UI khi dựng bằng code (menu tạm dừng).</summary>
    public void Init(TMP_Text actionText, TMP_Text bindingText, Button rebindButton)
    {
        actionLabel = actionText;
        bindingLabel = bindingText;
        button = rebindButton;
    }

    public void Setup(InputAction inputAction, int index, string displayName, Action changed)
    {
        action = inputAction;
        bindingIndex = index;
        onChanged = changed;

        if (actionLabel != null) actionLabel.text = displayName;
        button.onClick.RemoveAllListeners();
        button.onClick.AddListener(StartRebind);
        Refresh();
    }

    public void Refresh()
    {
        if (bindingLabel != null && action != null)
            bindingLabel.text = action.GetBindingDisplayString(bindingIndex).ToUpperInvariant();
    }

    private void StartRebind()
    {
        if (IsRebinding || action == null) return;

        IsRebinding = true;
        if (bindingLabel != null) bindingLabel.text = "PRESS A KEY...";

        operation = action.PerformInteractiveRebinding(bindingIndex)
            .WithControlsExcluding("<Mouse>/position")
            .WithControlsExcluding("<Mouse>/delta")
            .WithControlsExcluding("<Mouse>/leftButton") // chuột trái đã dùng cho Use / bấm menu
            .WithCancelingThrough("<Keyboard>/escape")
            .OnMatchWaitForAnother(0.1f)
            .OnComplete(_ => Finish(true))
            .OnCancel(_ => Finish(false))
            .Start();
    }

    private void Finish(bool changed)
    {
        operation?.Dispose();
        operation = null;
        Refresh();

        if (changed) onChanged?.Invoke();

        // Đợi hết frame để phím Esc vừa bấm không bị MainMenu hiểu là Back
        Invoke(nameof(ClearRebinding), 0.05f);
    }

    private void ClearRebinding() => IsRebinding = false;

    private void OnDisable()
    {
        if (operation != null)
        {
            operation.Cancel();
            operation?.Dispose();
            operation = null;
        }
        CancelInvoke();
        IsRebinding = false;
    }
}
