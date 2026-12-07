using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Menu Controls: tự tạo 1 RebindRow cho mỗi phím bàn phím/chuột trong action map OnFoot
/// (bỏ qua Look vì là chuột di chuyển). Phím mới được lưu vào PlayerPrefs qua GameSettings
/// và InputManager nạp lại khi vào game.
/// </summary>
public class ControlsPanel : MonoBehaviour
{
    [SerializeField] private RebindRow rowTemplate; // object mẫu (để inactive)
    [SerializeField] private Transform container;

    private PlayerInputs inputs;
    private readonly List<RebindRow> rows = new List<RebindRow>();

    private void Awake()
    {
        inputs = new PlayerInputs(); // bản riêng cho menu, không bật (rebind yêu cầu action đang tắt)
        GameSettings.ApplyBindingOverrides(inputs.asset);
        if (rowTemplate != null) rowTemplate.gameObject.SetActive(false);
        BuildRows();
    }

    private void OnDestroy() => inputs?.Dispose();

    private void OnEnable()
    {
        for (int i = 0; i < rows.Count; i++) rows[i].Refresh();
    }

    /// <summary>Nút "RESET DEFAULTS".</summary>
    public void ResetDefaults()
    {
        inputs.asset.RemoveAllBindingOverrides();
        Save();
        for (int i = 0; i < rows.Count; i++) rows[i].Refresh();
    }

    private void Save() => GameSettings.SaveBindingOverrides(inputs.asset);

    private void BuildRows()
    {
        if (rowTemplate == null || container == null) return;

        foreach (InputAction action in inputs.OnFoot.Get().actions)
        {
            if (action.name == "Look") continue;

            for (int i = 0; i < action.bindings.Count; i++)
            {
                InputBinding b = action.bindings[i];
                if (b.isComposite || string.IsNullOrEmpty(b.effectivePath)) continue;
                if (!IsKeyboardOrMouse(b.effectivePath)) continue;

                string label = action.name.ToUpperInvariant();
                if (b.isPartOfComposite) label += " " + b.name.ToUpperInvariant(); // MOVEMENT UP...

                RebindRow row = Instantiate(rowTemplate, container);
                row.gameObject.SetActive(true);
                row.name = "Row_" + label;
                row.Setup(action, i, label, Save);
                rows.Add(row);
            }
        }
    }

    private static bool IsKeyboardOrMouse(string path) =>
        path.StartsWith("<Keyboard>") || path.StartsWith("<Mouse>");
}
