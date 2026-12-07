using UnityEngine;

public class PlayerLook : MonoBehaviour
{
    public Camera cam;

    // Mouse delta đã là "lượng di chuyển mỗi frame" nên KHÔNG nhân Time.deltaTime.
    // Độ nhạy cuối = giá trị này * hệ số "Mouse Sensitivity" trong Settings.
    [SerializeField] private float horizontalSensitivity = 0.15f;
    [SerializeField] private float verticalSensitivity = 0.15f;
    [SerializeField] private float maxLookAngle = 80f;

    private float xRotation;

    public void ProcessLook(Vector2 input)
    {
        float scale = GameSettings.MouseSensitivity;
        float invert = GameSettings.InvertY ? -1f : 1f;

        // Nhìn lên xuống: xoay camera
        xRotation = Mathf.Clamp(
            xRotation - input.y * verticalSensitivity * scale * invert,
            -maxLookAngle,
            maxLookAngle);
        cam.transform.localRotation = Quaternion.Euler(xRotation, 0f, 0f);

        // Nhìn trái phải: xoay thân người chơi
        transform.Rotate(Vector3.up * (input.x * horizontalSensitivity * scale));
    }
}
