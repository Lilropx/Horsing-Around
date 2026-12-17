using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

public sealed class MenuNavigationFocus : MonoBehaviour
{
    public static void Enter(GameObject panel)
    {
        if (!panel.TryGetComponent<MenuNavigationFocus>(out _))
            panel.AddComponent<MenuNavigationFocus>();
        EventSystem.current?.SetSelectedGameObject(null);
    }

    private void Update()
    {
        var events = EventSystem.current;
        if (events == null || events.currentSelectedGameObject != null ||
            !(events.currentInputModule is InputSystemUIInputModule module) ||
            module.move?.action == null || !module.move.action.WasPressedThisFrame()) return;
        if (GetComponentInParent<Canvas>().sortingOrder < 380 &&
            FindFirstObjectByType<TruckConsole>() is TruckConsole console && console.Visible) return;
        foreach (var control in GetComponentsInChildren<Selectable>())
            if (control.IsInteractable()) { events.SetSelectedGameObject(control.gameObject); break; }
    }
}
