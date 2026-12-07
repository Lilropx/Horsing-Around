using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Gắn lên Point/Spot Light để tạo "vùng an toàn": đứng trong tầm sáng thì hồi sanity.
/// Đặt occluders (vd: Default) để tường chắn ánh sáng; để trống = xuyên tường (nhẹ hơn).
/// </summary>
[RequireComponent(typeof(Light))]
public class SafeLight : MonoBehaviour
{
    private static readonly List<SafeLight> All = new List<SafeLight>();

    [SerializeField, Range(0.1f, 1f)] private float rangeFactor = 0.8f;
    [Tooltip("Layer chắn sáng (tường). Để Nothing = không kiểm tra vật cản")]
    [SerializeField] private LayerMask occluders;
    [Tooltip("Đèn mang theo người (đèn pin). Quái sợ sáng dùng IsLit(pos, false) để bỏ qua loại này")]
    [SerializeField] private bool portable;

    private Light lightComp;

    public bool IsPortable { get => portable; set => portable = value; }
    public LayerMask Occluders { get => occluders; set => occluders = value; }

    private void Awake() => lightComp = GetComponent<Light>();
    private void OnEnable() => All.Add(this);
    private void OnDisable() => All.Remove(this);

    public static bool IsLit(Vector3 position) => IsLit(position, true);

    /// <param name="includePortable">false = chỉ tính đèn cố định (đèn phòng)</param>
    public static bool IsLit(Vector3 position, bool includePortable)
    {
        for (int i = 0; i < All.Count; i++)
        {
            SafeLight s = All[i];
            if (!includePortable && s.portable) continue;
            if (!s.lightComp.enabled || s.lightComp.intensity <= 0.01f) continue;

            Vector3 lightPos = s.transform.position;
            float r = s.lightComp.range * s.rangeFactor;
            if ((lightPos - position).sqrMagnitude > r * r) continue;

            // Chỉ raycast khi đã trong tầm -> rẻ
            if (s.occluders.value != 0
                && Physics.Linecast(lightPos, position, s.occluders, QueryTriggerInteraction.Ignore))
                continue;

            return true;
        }
        return false;
    }
}
