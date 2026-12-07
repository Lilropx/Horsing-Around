using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Nối 1 dòng cài đặt trong menu với GameSettings.
/// - Setting dạng số (độ nhạy, FOV, âm lượng): dùng Slider + valueLabel
/// - Setting dạng lựa chọn (ON/OFF, Quality, Resolution): dùng 2 nút prev/next + valueLabel
/// </summary>
public class SettingControl : MonoBehaviour
{
    [SerializeField] private SettingId setting;

    [Header("Slider (setting dạng số)")]
    [SerializeField] private Slider slider;

    [Header("Stepper (setting dạng lựa chọn)")]
    [SerializeField] private Button prevButton;
    [SerializeField] private Button nextButton;

    [SerializeField] private TMP_Text valueLabel;

    private string[] options;

    private void Awake()
    {
        if (slider != null) slider.onValueChanged.AddListener(OnSliderChanged);
        if (prevButton != null) prevButton.onClick.AddListener(() => Step(-1));
        if (nextButton != null) nextButton.onClick.AddListener(() => Step(1));
    }

    private void OnEnable() => Refresh();

    private void Refresh()
    {
        options = GameSettings.GetOptions(setting);
        float value = GameSettings.Get(setting);

        if (slider != null)
        {
            Vector2 range = GameSettings.GetRange(setting);
            slider.minValue = range.x;
            slider.maxValue = range.y;
            slider.wholeNumbers = options != null;
            slider.SetValueWithoutNotify(value);
        }

        UpdateLabel(value);
    }

    private void OnSliderChanged(float value)
    {
        GameSettings.Set(setting, value);
        UpdateLabel(GameSettings.Get(setting));
    }

    private void Step(int dir)
    {
        if (options == null || options.Length == 0) return;

        // Vòng lại đầu/cuối danh sách
        int index = Mathf.RoundToInt(GameSettings.Get(setting));
        index = (index + dir + options.Length) % options.Length;

        GameSettings.Set(setting, index);
        UpdateLabel(index);
    }

    private void UpdateLabel(float value)
    {
        if (valueLabel == null) return;

        if (options != null)
        {
            int i = Mathf.Clamp(Mathf.RoundToInt(value), 0, options.Length - 1);
            valueLabel.text = options.Length > 0 ? options[i] : "-";
        }
        else
        {
            valueLabel.text = GameSettings.Format(setting, value);
        }
    }
}
