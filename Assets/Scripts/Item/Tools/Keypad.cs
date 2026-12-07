using UnityEngine;

/// <summary>Bảng phím mở/đóng cửa. Cửa cần Animator có tham số bool "IsOpen".</summary>
public class Keypad : Interactable
{
    private static readonly int IsOpenHash = Animator.StringToHash("IsOpen");

    [SerializeField] private GameObject door;

    private Animator doorAnimator;
    private bool doorOpen;

    private void Awake()
    {
        // Chỉ tự đặt prompt nếu chưa nhập trong Inspector
        if (string.IsNullOrEmpty(promptMessage))
            promptMessage = "Use " + gameObject.name;

        if (door != null) door.TryGetComponent(out doorAnimator);
        if (doorAnimator == null)
            Debug.LogWarning($"{name}: chưa gán door hoặc door không có Animator.", this);
    }

    protected override void Interact()
    {
        if (doorAnimator == null) return;

        doorOpen = !doorOpen;
        doorAnimator.SetBool(IsOpenHash, doorOpen);
    }
}
