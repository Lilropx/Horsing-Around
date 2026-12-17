#if UNITY_EDITOR
using System.Collections;
using System.Text;
using UnityEngine;
using UnityEngine.AI;

/// <summary>Công cụ test (chỉ Editor, lúc Play): thử nhảy lên từng món nội thất thấp (mặt trên 0.15..0.75 m).
/// Đặt người chơi trước món đồ, vừa đi tới vừa nhảy, rồi ghi lại có đứng được trên mặt đồ không. Kết quả: JumpOntoTest.Result.</summary>
public class JumpOntoTest : MonoBehaviour
{
    public static string Result = "";
    public static bool Running;

    public static void Run()
    {
        Result = "";
        Running = true;
        new GameObject("JumpOntoTest").AddComponent<JumpOntoTest>().StartCoroutine2();
    }

    private void StartCoroutine2() => StartCoroutine(Test());

    private IEnumerator Test()
    {
        var log = new StringBuilder();
        foreach (MonsterBase m in FindObjectsByType<MonsterBase>(FindObjectsInactive.Include, FindObjectsSortMode.None)) Destroy(m.gameObject);
        PlayerMotor me = FindFirstObjectByType<PlayerMotor>();
        CharacterController cc = me.GetComponent<CharacterController>();
        InputManager im = me.GetComponent<InputManager>();
        im.enabled = false;
        LevelGenerator gen = FindFirstObjectByType<LevelGenerator>();
        int tried = 0, ok = 0;

        foreach (RoomModule room in gen.Rooms)
        foreach (Transform t in room.GetComponentsInChildren<Transform>())
        {
            if (t.name != "Furniture") continue;
            foreach (Transform item in t)
            {
                if (tried >= 10) break;
                var rb = new Bounds(); bool has = false;
                foreach (Renderer r in item.GetComponentsInChildren<Renderer>()) { if (!has) { rb = r.bounds; has = true; } else rb.Encapsulate(r.bounds); }
                if (!has || rb.size.x < 0.35f || rb.size.z < 0.35f) continue;
                float floorY = item.position.y;
                Vector3 top = rb.center; top.y = rb.max.y + 0.5f;
                if (!Physics.Raycast(top, Vector3.down, out RaycastHit hit, 3f, 1, QueryTriggerInteraction.Ignore)) continue;
                float surface = hit.point.y - floorY;
                if (surface < 0.15f || surface > 0.75f || hit.normal.y < 0.8f) continue;

                // Chỗ đứng trống trước món đồ (thử 4 hướng)
                Vector3 start = Vector3.zero, dir = Vector3.zero; bool found = false;
                foreach (Vector3 d in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
                {
                    float ext = Mathf.Abs(d.x) * rb.extents.x + Mathf.Abs(d.z) * rb.extents.z;
                    Vector3 p = new Vector3(hit.point.x, floorY, hit.point.z) + d * (ext + 0.6f);
                    if (!NavMesh.SamplePosition(p, out NavMeshHit nh, 0.4f, NavMesh.AllAreas)) continue;
                    if (Physics.CheckCapsule(nh.position + Vector3.up * 0.35f, nh.position + Vector3.up * 0.9f, 0.27f, 1, QueryTriggerInteraction.Ignore)) continue;
                    start = nh.position; dir = (new Vector3(hit.point.x, start.y, hit.point.z) - start).normalized; found = true; break;
                }
                if (!found) continue;
                tried++;

                cc.enabled = false;
                me.transform.SetPositionAndRotation(start + Vector3.up * 0.55f, Quaternion.LookRotation(dir));
                cc.enabled = true;
                yield return new WaitForSeconds(0.4f);

                me.SetMoveInput(new Vector2(0f, 1f));
                yield return new WaitForSeconds(0.12f);
                me.Jump();
                float until = Time.time + 1.2f;
                while (Time.time < until)
                {
                    // Đi tới tới khi đứng trên mặt đồ thì dừng
                    Vector3 flat = me.transform.position - hit.point; flat.y = 0f;
                    if (flat.magnitude < 0.25f) me.SetMoveInput(Vector2.zero);
                    yield return null;
                }
                me.SetMoveInput(Vector2.zero);
                yield return new WaitForSeconds(0.5f);

                float feet = me.transform.position.y + (cc.center.y - cc.height * 0.5f) * me.transform.lossyScale.y - floorY;
                bool onTop = Mathf.Abs(feet - surface) < 0.12f;
                if (onTop) ok++;
                log.AppendLine($"{item.name}: mặt {surface:0.00} m -> chân ở {feet:0.00} m {(onTop ? "ĐỨNG ĐƯỢC" : "không lên được")}");
            }
        }
        me.SetMoveInput(Vector2.zero);
        im.enabled = true;
        Result = $"thử {tried}, lên được {ok}\n" + log;
        Running = false;
        Destroy(gameObject);
    }
}
#endif
