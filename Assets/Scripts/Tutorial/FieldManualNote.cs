public class FieldManualNote : Interactable
{
    public override string OnLook() => "Read field manual";
    protected override void Interact() => TutorialFieldManual.Active?.Open();
}
