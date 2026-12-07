using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Chơi online: mọi người chơi xuất hiện ở CÙNG một điểm (điểm spawn của scene / PlayerSpawn của nhà). Giờ người chơi có
/// thân va chạm, đứng chồng lên nhau sẽ bị đẩy văng (có khi văng ra ngoài xe tải). -> Mỗi người đứng một chỗ riêng
/// quanh điểm spawn (vòng tròn 0.75 m theo thứ tự vào phòng), chỉ chọn chỗ có sàn, trống, không cách tường.
/// </summary>
public static class SpawnSpread
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Init()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
    }

    private static void OnSceneLoaded(Scene s, LoadSceneMode m)
    {
        PlayerMotor motor = Object.FindFirstObjectByType<PlayerMotor>();
        if (motor != null) motor.StartCoroutine(Apply(motor));
    }

    private static IEnumerator Apply(PlayerMotor motor)
    {
        // Nhà sinh tự động: đợi LevelGenerator đưa người chơi tới PlayerSpawn xong
        LevelGenerator gen = Object.FindFirstObjectByType<LevelGenerator>();
        float wait = 0f;
        while (gen != null && gen.Rooms.Count == 0 && wait < 20f) { wait += Time.unscaledDeltaTime; yield return null; }
        yield return null;
        yield return null;
        // Vào phòng có thể xảy ra sau khi scene đã nạp (scene đầu): đợi tới khi online
        float t = 0f;
        while (!NetSession.InSession && t < 1f) { t += Time.unscaledDeltaTime; yield return null; }
        if (motor == null || !NetSession.InSession || !NetWorld.Online) yield break;

        int slot = (int)(NetWorld.LocalClientId % (ulong)NetSession.MaxPlayers);
        if (slot == 0) yield break; // host giữ đúng điểm spawn

        Vector3 origin = motor.transform.position;
        if (!TryFreeSpot(motor, origin, slot, out Vector3 spot)) yield break;
        var cc = motor.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = false;
        motor.transform.position = spot;
        if (cc != null) cc.enabled = true;
    }

    private static bool TryFreeSpot(PlayerMotor motor, Vector3 origin, int slot, out Vector3 spot)
    {
        var cc = motor.GetComponent<CharacterController>();
        float r = cc != null ? cc.radius * motor.transform.lossyScale.x : 0.25f;
        float h = cc != null ? cc.height * motor.transform.lossyScale.y : 1f;
        float baseAngle = slot * 60f;
        float centerY = cc != null ? cc.center.y * motor.transform.lossyScale.y : 0f;
        Vector3 feetOff = Vector3.up * (centerY - h * 0.5f); // từ gốc transform xuống chân
        int mask = ~LayerMask.GetMask("Player", "HeldItem", "Ignore Raycast", "Interactable", "Debris");
        foreach (float radius in new[] { 0.75f, 0.55f, 1.0f })
        {
            for (int k = 0; k < 6; k++)
            {
                float a = (baseAngle + k * 60f) * Mathf.Deg2Rad;
                Vector3 p = origin + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * radius;
                Vector3 chest = origin + feetOff + Vector3.up * (h * 0.6f);
                Vector3 to = p - origin;
                if (Physics.SphereCast(chest, r * 0.8f, to.normalized, out _, to.magnitude, mask, QueryTriggerInteraction.Ignore)) continue; // tường / đồ chắn
                if (!Physics.Raycast(p + feetOff + Vector3.up * 0.3f, Vector3.down, 0.6f, mask, QueryTriggerInteraction.Ignore)) continue;       // không có sàn
                Vector3 bottom = p + feetOff + Vector3.up * (r + 0.05f), top = p + feetOff + Vector3.up * (h - r);
                if (Physics.CheckCapsule(bottom, top, r, mask, QueryTriggerInteraction.Ignore)) continue;                                  // chật
                spot = p;
                return true;
            }
        }
        spot = origin;
        return false;
    }
}
