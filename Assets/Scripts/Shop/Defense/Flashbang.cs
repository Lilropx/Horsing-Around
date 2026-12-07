using UnityEngine;

/// <summary>
/// Lựu đạn chớp: ném đi, 1.3 giây sau nổ. Mọi quái nhìn thấy chỗ nổ trong 10 m bị choáng 4.5 giây (bóng tối tan biến).
/// Ai (kể cả mình) đang nhìn về phía đó bị lóa trắng. Tiếng nổ rất to: quái ở xa nghe thấy và kéo tới sau khi tỉnh.
/// </summary>
[RequireComponent(typeof(Rigidbody))]
public class Flashbang : MonoBehaviour, IArmable
{
    public float fuse = 1.3f, radius = 10f, stun = 4.5f;
    private float explodeAt = -1f;

    public void Arm(ulong thrower)
    {
        if (explodeAt > 0f) return;
        explodeAt = Time.time + fuse;
        AudioLibrary.PlayAt("Items/FlashbangPin", transform.position, 0.6f, 8f, ProceduralAudio.Pop, 0.1f);
    }

    private void Update()
    {
        if (explodeAt < 0f || Time.time < explodeAt || NetWorld.IsClient) return;
        explodeAt = -1f;
        Vector3 p = transform.position + Vector3.up * 0.1f;
        MonsterBase.RepelArea(p, radius, stun, MonsterBase.RepelKind.Stun, true);
        NoiseSystem.Emit(p, 22f, NoiseType.Impact, gameObject);
        DefenseNet.Fx(ShopFx.Kind.Flash, p);
        DefenseNet.DestroyLoose(gameObject);
    }
}
