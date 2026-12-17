using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class TutorialFieldManual : MonoBehaviour
{
    private static readonly string[] Pages = { "01-Arrive-and-clean", "02-Light-and-repair", "03-Break-hide-and-leave" };
    public static TutorialFieldManual Active { get; private set; }
    public static bool IsOpen => Active != null && Active.canvas != null && Active.canvas.gameObject.activeSelf;

    private TutorialDirector director;
    private Canvas canvas;
    private Image paper;
    private GameObject previous, next;
    private readonly Image[] marks = new Image[3];
    private readonly List<Behaviour> restore = new List<Behaviour>();
    private int page;
    private bool lockedBefore;

    private void Awake() { Active = this; director = GetComponent<TutorialDirector>(); }

    private void OnDestroy()
    {
        if (canvas != null) { Close(); Destroy(canvas.gameObject); }
        if (Active == this) Active = null;
    }

    public void Open()
    {
        if (IsOpen || PauseMenu.IsOpen || ShopUI.IsOpen) return;
        if (canvas == null) Build();
        lockedBefore = CursorLockManager.IsLocked;
        var player = FindFirstObjectByType<PlayerInteract>();
        if (player != null)
            foreach (var control in new Behaviour[] { player.GetComponent<InputManager>(), player, player.GetComponent<DoorDragger>() })
                if (control != null && control.enabled) { restore.Add(control); control.enabled = false; }
        CursorLockManager.SetLocked(false);
        canvas.gameObject.SetActive(true);
        Show(Mathf.Min(director.CompletedSteps / 3, 2));
    }

    public void Close()
    {
        if (!IsOpen) return;
        canvas.gameObject.SetActive(false);
        foreach (var control in restore) if (control != null) control.enabled = true;
        restore.Clear();
        CursorLockManager.SetLocked(lockedBefore);
    }

    private void Update()
    {
        if (!IsOpen) return;
        var kb = Keyboard.current;
        if (kb != null && kb.leftArrowKey.wasPressedThisFrame) Show(page - 1);
        if (kb != null && kb.rightArrowKey.wasPressedThisFrame) Show(page + 1);
        for (int i = 0; i < marks.Length; ++i) marks[i].enabled = page * 3 + i < director.CompletedSteps;
    }

    private void Build()
    {
        UIFactory.EnsureEventSystem();
        canvas = UIFactory.Canvas("Crew field manual", 140, false);
        var shade = UIFactory.Image(canvas.transform, "Backdrop", null, new Color(0.05f,0.06f,0.05f,0.72f), Vector2.zero, Vector2.zero, Vector2.zero);
        UIFactory.Stretch(shade.rectTransform);
        shade.raycastTarget = true;
        paper = UIFactory.Image(canvas.transform, "Journal page", null, Color.white, Vector2.one * 0.5f, Vector2.zero, new Vector2(800,496));
        paper.transform.localScale = Vector3.one * 1.35f;
        for (int i = 0; i < marks.Length; ++i)
            marks[i] = UIFactory.Image(paper.transform, "Completed " + (i + 1), null, new Color32(62,77,51,255), Vector2.one * 0.5f,
                new Vector2(-347, 89 - i * 90), new Vector2(15,15));
        Hotspot("Close", -311, 92, Close);
        previous = Hotspot("Previous", 140, 120, () => Show(page - 1));
        next = Hotspot("Next", 273, 104, () => Show(page + 1));
        canvas.gameObject.SetActive(false);
    }

    private GameObject Hotspot(string name, float x, float width, UnityEngine.Events.UnityAction click)
    {
        var hit = UIFactory.Image(paper.transform, name, null, Color.clear, Vector2.one * 0.5f,
            new Vector2(x, -189), new Vector2(width, 40));
        hit.raycastTarget = true;
        var button = hit.gameObject.AddComponent<Button>();
        button.onClick.AddListener(click);
        return hit.gameObject;
    }

    private void Show(int index)
    {
        page = Mathf.Clamp(index, 0, Pages.Length - 1);
        paper.sprite = FieldHUDArt.Load(Pages[page]);
        previous.SetActive(page > 0);
        next.SetActive(page < Pages.Length - 1);
    }
}
