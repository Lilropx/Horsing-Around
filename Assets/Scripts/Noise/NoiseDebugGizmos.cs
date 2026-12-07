using UnityEngine;

/// <summary>
/// Debug: vẽ vòng tròn tiếng ồn gần đây (NoiseSystem.Recent) trong Scene view / Game view (bật nút Gizmos).
/// Màu theo loại tiếng, mờ dần theo thời gian. Gắn vào object bất kỳ trong scene.
/// </summary>
public class NoiseDebugGizmos : MonoBehaviour
{
    [SerializeField] private float showSeconds = 2.5f;

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        if (!Application.isPlaying) return;

        foreach (NoiseEvent e in NoiseSystem.Recent)
        {
            float age = Time.time - e.time;
            if (age > showSeconds) continue;

            Color c = e.type switch
            {
                NoiseType.Footstep => new Color(0.4f, 0.8f, 1f),
                NoiseType.Landing => new Color(0.3f, 0.6f, 1f),
                NoiseType.Impact => new Color(1f, 0.85f, 0.2f),
                NoiseType.Tool => new Color(1f, 0.55f, 0.15f),
                NoiseType.Break => new Color(1f, 0.2f, 0.15f),
                NoiseType.Machine => new Color(0.8f, 0.4f, 1f),
                NoiseType.CatYowl => new Color(1f, 0.4f, 0.8f),
                _ => Color.white,
            };
            c.a = 1f - age / showSeconds;

            UnityEditor.Handles.color = c;
            UnityEditor.Handles.DrawWireDisc(e.position + Vector3.up * 0.05f, Vector3.up, e.radius);
            UnityEditor.Handles.DrawWireDisc(e.position + Vector3.up * 0.05f, Vector3.up, 0.15f);
        }
    }
#endif
}
