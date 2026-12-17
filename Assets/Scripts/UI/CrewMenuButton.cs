using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class CrewMenuButton : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler,
    IPointerDownHandler, IPointerUpHandler, ISelectHandler, IDeselectHandler, ISubmitHandler
{
    private RectTransform tab, board;
    private bool hover, focus, down;
    private float submitUntil;
    private Button button;

    public static void Apply(GameObject panel)
    {
        foreach (Transform child in panel.transform)
        {
            if (child.name == "Spacer") { child.gameObject.SetActive(false); continue; }
            if (!child.TryGetComponent<Button>(out var b)) continue;
            string art = child.name switch {
                "PLAY Button" => "Play", "TUTORIAL Button" => "Tutorial", "CO-OP Button" => "Coop",
                "SETTINGS Button" => "Settings", "QUIT GAME Button" => "Quit", _ => null };
            if (art == null) continue;
            var plank = Resources.Load<Sprite>("CrewMenu/" + art);
            var metal = Resources.Load<Sprite>("CrewMenu/Tab");
            if (plank == null || metal == null) continue;
            var skin = child.gameObject.AddComponent<CrewMenuButton>();
            skin.button = b;
            if (child.TryGetComponent<MenuButton>(out var old)) old.enabled = false;
            child.Find("Content")?.gameObject.SetActive(false);
            var layout = child.GetComponent<LayoutElement>();
            layout.preferredWidth = 550;
            layout.preferredHeight = 92;
            skin.tab = skin.Layer("Sliding metal tab", metal, new Vector2(42,26), new Vector2(45,-47));
            skin.board = skin.Layer("Wood panel", plank, new Vector2(540,78), new Vector2(276,-42));
        }
    }

    private RectTransform Layer(string label, Sprite sprite, Vector2 size, Vector2 position)
    {
        var img = UIFactory.Image(transform,label,sprite,Color.white,Vector2.up,position,size);
        return img.rectTransform;
    }

    public void OnPointerEnter(PointerEventData e) => hover = true;
    public void OnPointerExit(PointerEventData e) => hover = false;
    public void OnPointerDown(PointerEventData e) { if (e.button == PointerEventData.InputButton.Left) { down = true; focus = false; } }
    public void OnPointerUp(PointerEventData e) => down = false;
    public void OnSelect(BaseEventData e) => focus = !(e is PointerEventData);
    public void OnDeselect(BaseEventData e) => focus = false;
    public void OnSubmit(BaseEventData e) => submitUntil = Time.unscaledTime + 0.12f;
    private void OnDisable() { hover = focus = down = false; submitUntil = 0; }
    private void Update()
    {
        bool hot = button.IsInteractable() && (hover || focus);
        bool pressed = button.IsInteractable() && ((down && hover) || Time.unscaledTime < submitUntil);
        float blend = 1f - Mathf.Exp(-24f * Time.unscaledDeltaTime);
        tab.anchoredPosition = Vector2.Lerp(tab.anchoredPosition, new Vector2(hot || pressed ? 9 : 45,-47),blend);
        board.localRotation = Quaternion.Slerp(board.localRotation, Quaternion.Euler(0,0,pressed ? -3.6f : 0f),blend);
    }
}
