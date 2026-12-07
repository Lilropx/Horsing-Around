#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

/// <summary>Công cụ test (chỉ Editor, lúc Play): thả 1 loại quái vào sảnh, cho phát hiện người chơi rồi người chơi trốn tủ,
/// ghi lại quái có chịu bỏ đi không. Kết quả: HideCampTest.Result.</summary>
public class HideCampTest : MonoBehaviour
{
    public static string Result = "";
    public static bool Running;

    public static void Run(string monsterType)
    {
        Result = "";
        Running = true;
        new GameObject("HideCampTest").AddComponent<HideCampTest>().StartCoroutine2(monsterType);
    }

    private void StartCoroutine2(string type) => StartCoroutine(Test(type));

    private IEnumerator Test(string type)
    {
        var log = new System.Text.StringBuilder();
        LevelGenerator gen = FindFirstObjectByType<LevelGenerator>();
        foreach (MonsterBase old in FindObjectsByType<MonsterBase>(FindObjectsSortMode.None)) Destroy(old.gameObject);
        yield return null;

        HidingSpot spot = gen.StartRoom.GetComponentInChildren<HidingSpot>();
        if (spot == null) { Finish("no wardrobe in safe room"); yield break; }
        PlayerMotor player = FindFirstObjectByType<PlayerMotor>();
        CharacterController cc = player.GetComponent<CharacterController>();

        MonsterDirector dir = FindFirstObjectByType<MonsterDirector>();
        var list = (IList)typeof(MonsterDirector).GetField("monsters", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(dir);
        MonsterBase prefab = null;
        foreach (object e in list)
        {
            var p = (MonsterBase)e.GetType().GetField("prefab").GetValue(e);
            if (p != null && p.GetType().Name == type) prefab = p;
        }
        if (prefab == null) { Finish("no prefab " + type); yield break; }

        // Người chơi đứng trước tủ; quái cách 5 m trong sảnh
        Vector3 exit = spot.ExitPosition;
        cc.enabled = false;
        player.transform.position = exit + Vector3.up * 0.6f;
        cc.enabled = true;
        Vector3 mPos = exit - spot.transform.forward * 6f;
        if (NavMesh.SamplePosition(mPos, out NavMeshHit hit, 3f, NavMesh.AllAreas)) mPos = hit.position;
        MonsterBase m = Instantiate(prefab, mPos, Quaternion.LookRotation(exit - mPos), gen.StartRoom.transform.parent);
        if (m.TryGetComponent(out NavMeshAgent a)) a.Warp(mPos);
        m.Init(gen, player.transform);
        yield return new WaitForSeconds(0.5f);

        // Bị phát hiện: tiếng động lớn + để quái nhìn thấy 3 giây
        NoiseSystem.Emit(player.transform.position, 15f, NoiseType.Impact, player.gameObject);
        yield return new WaitForSeconds(0.6f);
        log.Append($"before hide: state={m.StateName} dist={Vector3.Distance(m.transform.position, exit):0.0}\n");

        PlayerHiding hiding = player.GetComponent<PlayerHiding>();
        hiding.Enter(spot);
        float maxNear = 0f, firstLeft = -1f;
        for (float t = 0f; t < 45f; t += 3f)
        {
            yield return new WaitForSeconds(3f);
            if (m == null) { log.Append("monster gone\n"); break; }
            float d = Vector3.Distance(m.transform.position, exit);
            log.Append($"t={t + 3f:0} state={m.StateName} dist={d:0.0} hidden={hiding.IsHidden} dead={(player.GetComponent<PlayerHealth>().IsDead)}\n");
            if (d < 4f) maxNear = t + 3f;
            else if (firstLeft < 0f && maxNear > 0f) firstLeft = t + 3f;
        }
        log.Append($"=> last time near wardrobe: {maxNear:0}s\n");
        if (hiding.IsHidden) hiding.Leave();
        if (m != null) Destroy(m.gameObject);
        Finish(log.ToString());
    }

    private void Finish(string s)
    {
        Result = s;
        Running = false;
        Destroy(gameObject);
    }
}
#endif
