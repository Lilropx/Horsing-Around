using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Ô xem trước nhân vật trong menu CO-OP: model thợ đầu ngựa đứng xoay chậm, đổi màu ngay khi bấm ô màu.
/// Kéo chuột để xoay, bấm vào để nó hí. Model đặt ở chỗ khuất (y = -500), camera riêng vẽ vào RenderTexture.
/// </summary>
public class HorsePreview : MonoBehaviour, IPointerClickHandler, IDragHandler
{
    private RenderTexture rt;
    private Camera cam;
    private GameObject stage;
    private Transform turn;
    private HorseAvatarRig rig;
    private float yaw = 200f, idleSpin = 1f;

    public static HorsePreview Create(Transform parent, Vector2 size, Vector2 anchoredPos)
    {
        var go = new GameObject("HorsePreview", typeof(RectTransform), typeof(RawImage), typeof(LayoutElement));
        go.transform.SetParent(parent, false);
        go.GetComponent<LayoutElement>().ignoreLayout = true;
        var rect = (RectTransform)go.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(1f, 0.5f);
        rect.pivot = new Vector2(0f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = anchoredPos;
        var p = go.AddComponent<HorsePreview>();
        p.Build(size);
        return p;
    }

    private void Build(Vector2 size)
    {
        GameObject prefab = Resources.Load<GameObject>("Characters/HorsePlayer");
        if (prefab == null) { gameObject.SetActive(false); return; }

        stage = new GameObject("HorsePreviewStage");
        stage.transform.position = new Vector3(0f, -500f, 0f);
        turn = new GameObject("Turn").transform;
        turn.SetParent(stage.transform, false);
        GameObject horse = Instantiate(prefab, turn);
        rig = horse.GetComponentInChildren<HorseAvatarRig>();

        var key = new GameObject("Key").AddComponent<Light>();
        key.transform.SetParent(stage.transform, false);
        key.type = LightType.Point;
        key.range = 6f;
        key.intensity = 3f;
        key.transform.localPosition = new Vector3(0.9f, 1.6f, -1.6f);
        var fill = new GameObject("Fill").AddComponent<Light>();
        fill.transform.SetParent(stage.transform, false);
        fill.type = LightType.Point;
        fill.range = 6f;
        fill.intensity = 1.2f;
        fill.color = new Color(0.75f, 0.85f, 1f);
        fill.transform.localPosition = new Vector3(-1.4f, 0.8f, -0.8f);

        rt = new RenderTexture(Mathf.RoundToInt(size.x), Mathf.RoundToInt(size.y), 24, RenderTextureFormat.ARGB32) { antiAliasing = 4 };
        cam = new GameObject("PreviewCam").AddComponent<Camera>();
        cam.transform.SetParent(stage.transform, false);
        cam.transform.localPosition = new Vector3(0f, 0.62f, -2.3f);
        cam.transform.localRotation = Quaternion.Euler(6f, 0f, 0f);
        cam.fieldOfView = 30f;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 10f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        cam.targetTexture = rt;
        GetComponent<RawImage>().texture = rt;

        HorseAvatarRig.ExtraLookTargets.Add(cam.transform); // thỉnh thoảng liếc ra nhìn người chơi
        PlayerProfile.Changed += Refresh;
        Refresh();
    }

    private void Refresh()
    {
        if (rig == null) return;
        int ci = PlayerProfile.ColorIndex;
        rig.ApplyLook(PlayerProfile.Palette[ci >= 0 ? ci : 0], PlayerProfile.CoatIndex, PlayerProfile.PantsIndex);
    }

    private void OnEnable() { if (stage != null) stage.SetActive(true); }
    private void OnDisable() { if (stage != null) stage.SetActive(false); }

    private void OnDestroy()
    {
        PlayerProfile.Changed -= Refresh;
        if (cam != null) HorseAvatarRig.ExtraLookTargets.Remove(cam.transform);
        if (stage != null) Destroy(stage);
        if (rt != null) rt.Release();
    }

    private void Update()
    {
        if (turn == null) return;
        idleSpin = Mathf.MoveTowards(idleSpin, 1f, Time.unscaledDeltaTime * 0.5f);
        yaw += 18f * idleSpin * Time.unscaledDeltaTime;
        turn.localRotation = Quaternion.Euler(0f, yaw, 0f);
    }

    public void OnDrag(PointerEventData e)
    {
        yaw -= e.delta.x * 0.4f;
        idleSpin = 0f;
    }

    public void OnPointerClick(PointerEventData e)
    {
        if (e.dragging || rig == null) return;
        rig.PlayAction(AvatarAction.Emote);
        AudioLibrary.PlayAt("Player/Neigh", cam.transform.position, 0.8f, 20f, null, 0.1f, 0f);
    }
}
