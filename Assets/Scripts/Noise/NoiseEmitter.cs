using UnityEngine;

/// <summary>
/// Phát tiếng ồn khi được gọi từ UnityEvent (vd: HammerTool.onHit, BreakableWall.onHit -> Emit).
/// </summary>
public class NoiseEmitter : MonoBehaviour
{
    public float radius = 10f;
    public NoiseType type = NoiseType.Tool;

    public void Emit() => NoiseSystem.Emit(transform.position, radius, type, gameObject);

    public void EmitWithRadius(float r) => NoiseSystem.Emit(transform.position, r, type, gameObject);
}
