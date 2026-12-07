using System.Collections;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

/// <summary>
/// Cảnh chết riêng cho từng quái (GameFlow chạy ngay khi người chơi chết, trước màn hình biên bản):
///  - SHADE: mọi đèn quanh vụt tắt, đèn pin chớp rồi chết. Trong bóng tối chỉ còn ánh đỏ mờ trên thân nó;
///           camera bị kéo quay về phía nó, nó đứng nhìn rồi lao sát mặt, khói đen nuốt màn hình.
///  - THỢ MÙ: camera giật quay về phía hắn, bị túm nhấc bổng (rung lắc), đầu hắn ghé sát hít hít,
///           rồi vung tay đập -> cắt đen tức thì + tiếng ù tai.
///  - BAKER CAT: bị đè xuống sàn, nhìn lên con mèo khổng lồ đang nhào bột; mỗi nhịp nhào camera bị ép xuống,
///           màn hình ngả màu bột dần tới khi kín hẳn.
///  - Khác (bóng trên sàn hút máu...): camera ngã xuống sàn như cũ.
/// Sau đó: tiếng tim đập chậm dần rồi tắt, màn hình tối hẳn.
/// </summary>
public static class DeathCinematic
{
    private class Overlay
    {
        public Canvas canvas;
        public Image fill;      // phủ kín (đen / màu bột)
        public Image vignette;  // viền tối
    }

    public static IEnumerator Play(Transform player, Camera cam, MonsterBase killer, float fallTime)
    {
        if (player == null || cam == null) yield break;
        Prepare(player, cam);
        Overlay o = MakeOverlay();
        Transform c = cam.transform;

        if (killer is ShadeMonster shade) yield return ShadeKill(player, c, shade, o);
        else if (killer is BlindWorker worker) yield return WorkerKill(player, c, worker, o);
        else if (killer is BakerCat cat) yield return CatKill(player, c, cat, o);
        else if (killer is FloorShark shark) yield return SharkKill(player, c, shark, o);
        else yield return Fall(player, c, fallTime, o);

        yield return Flatline(o);
        Object.Destroy(o.canvas.gameObject, 3f); // màn hình biên bản phủ lên trên
    }

    // ================================================================ Chuẩn bị

    private static void Prepare(Transform player, Camera cam)
    {
        if (player.TryGetComponent(out HeadBob bob)) bob.enabled = false;
        // Ẩn đồ đang cầm (camera phụ vẽ layer HeldItem) + HUD
        foreach (Camera other in cam.GetComponentsInChildren<Camera>(true)) if (other != cam) other.enabled = false;
        if (ScreenOverlay.Instance != null)
            foreach (Canvas cv in ScreenOverlay.Instance.GetComponentsInChildren<Canvas>(true)) cv.enabled = false; // ô pin, gợi ý...
        GameObject hud = GameObject.Find("GameHUD");
        if (hud != null) hud.SetActive(false);
        if (MonsterBase.LastKiller != null)
        {
            MonsterBase k = MonsterBase.LastKiller;
            k.enabled = false;
            if (k.TryGetComponent(out NavMeshAgent a) && a.isOnNavMesh) { a.isStopped = true; a.velocity = Vector3.zero; }
        }
    }

    private static Overlay MakeOverlay()
    {
        var o = new Overlay { canvas = UIFactory.Canvas("DeathFx", 190, false) };
        o.canvas.GetComponent<CanvasGroup>().alpha = 1f;
        o.vignette = UIFactory.Image(o.canvas.transform, "Vignette", ProceduralSprites.Vignette, new Color(0f, 0f, 0f, 0f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(o.vignette.rectTransform);
        o.fill = UIFactory.Image(o.canvas.transform, "Fill", null, new Color(0f, 0f, 0f, 0f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        UIFactory.Stretch(o.fill.rectTransform);
        return o;
    }

    // ================================================================ Shade

    private static IEnumerator ShadeKill(Transform player, Transform cam, ShadeMonster shade, Overlay o)
    {
        // Đèn quanh vụt tắt
        foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (l == null || l.type == LightType.Directional) continue;
            if (!l.transform.IsChildOf(player) && (l.transform.position - player.position).sqrMagnitude < 15f * 15f) l.enabled = false;
        }
        AudioLibrary.PlayAt("Lights/Pop", player.position + Vector3.up * 2.5f, 0.8f, 10f, ProceduralAudio.Pop, 0.1f, 0f);

        // Đèn pin chớp vài lần rồi chết
        Light torch = null;
        if (player.TryGetComponent(out Flashlight fl)) torch = fl.GetComponentInChildren<Light>(true);
        if (torch != null)
        {
            torch.enabled = true;
            for (int i = 0; i < 5; i++)
            {
                torch.enabled = !torch.enabled;
                yield return new WaitForSeconds(Random.Range(0.05f, 0.14f));
            }
            torch.enabled = false;
        }

        // Nó hiện hình trước mặt, ánh đỏ mờ hắt lên thân
        Vector3 dir = Flat(shade.transform.position - player.position, cam.forward);
        Vector3 standAt = player.position + dir * 2.4f;
        shade.transform.SetPositionAndRotation(standAt, Quaternion.LookRotation(-dir));
        if (shade.ModelTemplate != null) shade.ModelTemplate.gameObject.SetActive(true);
        var glowGo = new GameObject("DeathGlow");
        Light glow = glowGo.AddComponent<Light>();
        glow.type = LightType.Point;
        glow.color = new Color(0.8f, 0.1f, 0.08f);
        glow.range = 4f;
        glow.intensity = 1.2f;
        glowGo.transform.position = standAt + dir * -0.9f + Vector3.up * 1.6f;

        Vector3 eye = cam.position;
        Vector3 chest = standAt + Vector3.up * 1.5f;
        yield return LookAt(cam, () => chest, 0.45f);
        AudioLibrary.PlayAt("Hallucinations", chest, 1f, 12f, ProceduralAudio.Whisper, 0.1f, 0f);
        yield return Tween(0.9f, k => o.vignette.color = new Color(0f, 0f, 0f, 0.6f * k)); // đứng nhìn nhau

        // Lao sát mặt
        AudioLibrary.PlayAt("Monsters/Shade/Kill", eye, 1f, 10f, () => ProceduralAudio.Growl(0.6f), 0.05f, 0f);
        Vector3 from = shade.transform.position;
        Vector3 to = player.position + dir * 0.35f;
        yield return Tween(0.28f, k =>
        {
            float e = k * k;
            shade.transform.position = Vector3.Lerp(from, to, e);
            glow.transform.position = shade.transform.position + Vector3.up * 1.6f - dir * 0.5f;
            cam.rotation = Quaternion.LookRotation(shade.transform.position + Vector3.up * 1.55f - cam.position) * Shake(0.6f * e);
            o.fill.color = new Color(0f, 0f, 0f, e * 0.9f);
        });
        o.fill.color = Color.black;
        Object.Destroy(glowGo);
        yield return new WaitForSeconds(0.5f);
    }

    // ================================================================ Thợ mù

    /// <summary>Ánh sáng yếu hắt từ phía người chơi để thấy rõ mặt quái (phòng có thể đang tối).</summary>
    private static GameObject FaceLight(Transform cam, Vector3 target, Color color, float intensity)
    {
        var go = new GameObject("DeathFaceLight");
        go.transform.position = Vector3.Lerp(cam.position, target, 0.35f) + Vector3.up * 0.3f;
        Light l = go.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = color;
        l.intensity = intensity;
        l.range = 4f;
        l.shadows = LightShadows.Soft;
        return go;
    }

    private static IEnumerator WorkerKill(Transform player, Transform cam, BlindWorker worker, Overlay o)
    {
        Vector3 dir = Flat(worker.transform.position - player.position, cam.forward);
        worker.transform.SetPositionAndRotation(player.position + dir * 0.85f, Quaternion.LookRotation(-dir));
        Animator anim = worker.Anim;
        if (anim != null)
        {
            anim.SetFloat("Speed", 0f);
            anim.SetBool("Chasing", false);
        }

        Transform head = worker.Head != null ? worker.Head : worker.transform;
        Vector3 HeadPos() => head == worker.transform ? worker.transform.position + Vector3.up * 1.7f : head.position;

        GameObject faceLight = FaceLight(cam, HeadPos(), new Color(1f, 0.82f, 0.6f), 1.4f);
        // Giật quay về phía hắn
        yield return LookAt(cam, HeadPos, 0.18f);

        // Bị túm nhấc bổng, rung lắc; hắn ghé sát hít hít
        if (anim != null) anim.SetTrigger("Sniff");
        Vector3 basePos = cam.position;
        AudioLibrary.PlayAt("Monsters/BlindWorker/Kill", HeadPos(), 1f, 10f, () => ProceduralAudio.Growl(0.85f), 0.05f, 0f);
        yield return Tween(1.3f, k =>
        {
            cam.position = basePos + Vector3.up * (0.35f * Mathf.Min(1f, k * 3f)) + Random.insideUnitSphere * 0.03f;
            cam.rotation = Quaternion.LookRotation(HeadPos() - cam.position) * Shake(0.35f);
            o.vignette.color = new Color(0f, 0f, 0f, 0.7f * k);
        });

        // Vung đập -> cắt đen + ù tai
        if (anim != null) anim.SetTrigger("Smash");
        yield return Tween(0.5f, k => cam.rotation = Quaternion.LookRotation(HeadPos() - cam.position) * Shake(0.5f * k));
        AudioLibrary.PlayAt("Doors/Slam", cam.position, 1f, 6f, ProceduralAudio.Slam, 0f, 0f);
        o.fill.color = Color.black;
        AudioLibrary.PlayAt("Death/Ringing", cam.position, 0.5f, 6f, Ringing, 0f, 0f);
        Object.Destroy(faceLight);
        yield return new WaitForSeconds(0.9f);
    }

    // ================================================================ Mèo

    private static IEnumerator CatKill(Transform player, Transform cam, BakerCat cat, Overlay o)
    {
        Vector3 dir = Flat(cat.transform.position - player.position, cam.forward);
        cat.transform.SetPositionAndRotation(player.position + dir * 1.1f, Quaternion.LookRotation(-dir));
        Animator anim = cat.Anim;
        if (anim != null)
        {
            anim.SetFloat("Speed", 0f);
            anim.SetBool("Kneading", true);
        }

        // Tâm đầu mèo theo bounds model
        Bounds b = new Bounds(cat.transform.position + Vector3.up, Vector3.one);
        bool has = false;
        foreach (Renderer r in cat.GetComponentsInChildren<Renderer>())
        {
            if (!has) { b = r.bounds; has = true; }
            else b.Encapsulate(r.bounds);
        }
        Vector3 catHead = new Vector3(b.center.x, b.max.y - b.size.y * 0.15f, b.center.z);
        GameObject catLight = FaceLight(cam, catHead, new Color(1f, 0.85f, 0.65f), 1.3f);

        // Bị đè xuống sàn, nhìn lên
        Vector3 start = cam.position;
        Vector3 floor = new Vector3(start.x, player.position.y + 0.3f, start.z) - dir * 0.2f;
        yield return Tween(0.45f, k =>
        {
            cam.position = Vector3.Lerp(start, floor, k * k);
            cam.rotation = Quaternion.Slerp(cam.rotation, Quaternion.LookRotation(catHead - cam.position) * Quaternion.Euler(0f, 0f, 12f), k);
        });

        // Nhào bột: mỗi nhịp ép xuống, màn hình ngả màu bột
        Color dough = new Color(0.93f, 0.82f, 0.6f);
        for (int i = 0; i < 5; i++)
        {
            AudioLibrary.PlayAt("Monsters/BakerCat/Kill", cat.transform.position + Vector3.up, 0.7f, 10f, () => ProceduralAudio.Growl(1.8f), 0.1f, 0f);
            float baseA = i / 5f;
            yield return Tween(0.42f, k =>
            {
                float press = Mathf.Sin(k * Mathf.PI);
                cam.position = floor + Vector3.down * 0.12f * press;
                cam.rotation = Quaternion.LookRotation(catHead - cam.position) * Quaternion.Euler(press * 6f, 0f, 12f + press * 4f);
                o.fill.color = new Color(dough.r, dough.g, dough.b, Mathf.Clamp01(baseA + press * 0.25f));
                o.vignette.color = new Color(0.25f, 0.15f, 0.05f, 0.5f + press * 0.3f);
            });
        }
        yield return Tween(0.3f, k => o.fill.color = new Color(dough.r, dough.g, dough.b, Mathf.Lerp(0.8f, 1f, k)));
        AudioLibrary.PlayAt("Death/Pop", cam.position, 0.8f, 6f, ProceduralAudio.Knock, 0f, 0f);
        yield return Tween(0.6f, k => o.fill.color = Color.Lerp(dough, Color.black, k));
        Object.Destroy(catLight);
    }

    // ================================================================ Cá mập dưới sàn

    private static IEnumerator SharkKill(Transform player, Transform cam, FloorShark shark, Overlay o)
    {
        // Sàn nổ tung trước mặt, cá mập trồi lên há mõm rồi kéo người chơi xuống dưới sàn
        Vector3 dir = Flat(shark.transform.position - player.position, cam.forward);
        shark.transform.SetPositionAndRotation(player.position + dir * 1.6f, Quaternion.LookRotation(-dir));
        Transform model = shark.Model;
        GameObject faceLight = FaceLight(cam, shark.transform.position + Vector3.up * 0.8f, new Color(0.85f, 0.85f, 1f), 1.2f);
        AudioLibrary.PlayAt("Monsters/FloorShark/Kill", shark.transform.position, 1f, 15f, ProceduralAudio.Slam, 0.05f, 0f);

        Vector3 mouth() => shark.transform.position + Vector3.up * 0.8f + shark.transform.forward * 0.9f;
        yield return Tween(0.4f, k =>
        {
            if (model != null)
            {
                model.localPosition = new Vector3(0f, Mathf.Lerp(-1.6f, 0.15f, k * k), 0f);
                model.localRotation = Quaternion.Euler(Mathf.Lerp(0f, -40f, k), 0f, 0f);
            }
            cam.rotation = Quaternion.Slerp(cam.rotation, Quaternion.LookRotation(mouth() - cam.position), k) * Shake(0.3f * k);
        });
        yield return new WaitForSeconds(0.35f);

        // Bị kéo tụt xuống sàn
        Vector3 start = cam.position;
        Vector3 under = new Vector3(start.x, player.position.y - 0.8f, start.z) + dir * 0.6f;
        yield return Tween(0.7f, k =>
        {
            float e = k * k;
            cam.position = Vector3.Lerp(start, under, e) + Random.insideUnitSphere * 0.05f;
            cam.rotation = Quaternion.LookRotation(mouth() - cam.position + Vector3.down * e) * Shake(0.5f);
            o.fill.color = new Color(0.08f, 0.03f, 0.02f, Mathf.Clamp01(e * 1.4f));
        });
        Object.Destroy(faceLight);
        o.fill.color = Color.black;
        yield return new WaitForSeconds(0.4f);
    }

    // ================================================================ Ngã (mặc định)

    private static IEnumerator Fall(Transform player, Transform cam, float time, Overlay o)
    {
        Vector3 startPos = cam.localPosition;
        Quaternion startRot = cam.localRotation;
        Vector3 endPos = startPos + Vector3.down * Mathf.Max(0.3f, cam.position.y - player.position.y + 0.5f) * 0.85f;
        Quaternion endRot = startRot * Quaternion.Euler(-15f, 0f, 75f);
        yield return UIAnim.Tween(time, UIAnim.OutBounce, k =>
        {
            cam.localPosition = Vector3.LerpUnclamped(startPos, endPos, k);
            cam.localRotation = Quaternion.SlerpUnclamped(startRot, endRot, Mathf.Min(1f, k * 1.2f));
        });
        yield return Tween(0.6f, k => o.vignette.color = new Color(0f, 0f, 0f, 0.8f * k));
    }

    // ================================================================ Tim ngừng đập

    private static IEnumerator Flatline(Overlay o)
    {
        Color startFill = o.fill.color;
        float[] gaps = { 0.7f, 1.0f, 1.4f };
        for (int i = 0; i < gaps.Length; i++)
        {
            AudioLibrary.PlayAt("Death/Heartbeat", Camera.main != null ? Camera.main.transform.position : Vector3.zero,
                0.9f - i * 0.25f, 5f, ChaseIndicator.HeartbeatClip, 0f, 0f);
            float from = i / (float)gaps.Length, to = (i + 1f) / gaps.Length;
            yield return Tween(gaps[i], k =>
            {
                float a = Mathf.Lerp(from, to, k);
                o.fill.color = Color.Lerp(startFill, Color.black, a);
            });
        }
        o.fill.color = Color.black;
        yield return new WaitForSeconds(0.4f);
    }

    // ================================================================ Tiện ích

    private static Vector3 Flat(Vector3 v, Vector3 fallback)
    {
        v.y = 0f;
        if (v.sqrMagnitude < 0.01f) { v = fallback; v.y = 0f; }
        return v.sqrMagnitude < 0.0001f ? Vector3.forward : v.normalized;
    }

    private static Quaternion Shake(float strength) =>
        Quaternion.Euler(Random.Range(-1f, 1f) * strength * 4f, Random.Range(-1f, 1f) * strength * 4f, Random.Range(-1f, 1f) * strength * 6f);

    private static IEnumerator LookAt(Transform cam, System.Func<Vector3> target, float duration)
    {
        Quaternion from = cam.rotation;
        yield return Tween(duration, k =>
        {
            float e = 1f - Mathf.Pow(1f - k, 3f);
            cam.rotation = Quaternion.Slerp(from, Quaternion.LookRotation(target() - cam.position), e);
        });
    }

    private static IEnumerator Tween(float duration, System.Action<float> step)
    {
        for (float t = 0f; t < duration; t += Time.deltaTime)
        {
            step(Mathf.Clamp01(t / duration));
            yield return null;
        }
        step(1f);
    }

    /// <summary>Tiếng ù tai sau cú đập.</summary>
    private static AudioClip Ringing()
    {
        const int rate = 44100;
        int n = rate * 2;
        var data = new float[n];
        for (int i = 0; i < n; i++)
        {
            float t = i / (float)rate;
            data[i] = Mathf.Sin(2f * Mathf.PI * 3100f * t) * Mathf.Exp(-t * 1.4f) * 0.25f;
        }
        AudioClip clip = AudioClip.Create("Ringing", n, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
