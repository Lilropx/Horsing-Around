using UnityEngine;

[RequireComponent(typeof(InteractionEvent))]
public class EventOnlyInteractable : Interactable
{
    // Tự bật useEvents khi vừa thêm component
    private void Reset()
    {
        useEvents = true;
    }
}