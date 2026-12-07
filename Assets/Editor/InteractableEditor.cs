using UnityEditor;
using UnityEngine;

/// <summary>
/// Inspector cho Interactable: tự thêm InteractionEvent khi bật useEvents.
/// Dùng SerializedObject + Undo để thay đổi được lưu và Ctrl+Z được.
/// Không tự xoá InteractionEvent (tránh mất event đã nối) mà hỏi bằng nút bấm.
/// </summary>
[CustomEditor(typeof(Interactable), true), CanEditMultipleObjects]
public class InteractableEditor : Editor
{
    public override void OnInspectorGUI()
    {
        bool eventOnly = target is EventOnlyInteractable;

        if (eventOnly)
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("promptMessage"));
            serializedObject.FindProperty("useEvents").boolValue = true;
            serializedObject.ApplyModifiedProperties();
            EditorGUILayout.HelpBox("EventOnlyInteractable chỉ dùng UnityEvent (component InteractionEvent).", MessageType.Info);
        }
        else
        {
            DrawDefaultInspector();
        }

        foreach (Object o in targets)
        {
            var interactable = (Interactable)o;
            bool hasEvent = interactable.TryGetComponent(out InteractionEvent ev);

            if (interactable.useEvents && !hasEvent)
            {
                // Thêm component ngoài vòng vẽ GUI để tránh lỗi layout
                GameObject go = interactable.gameObject;
                EditorApplication.delayCall += () =>
                {
                    if (go != null && !go.TryGetComponent(out InteractionEvent _))
                        Undo.AddComponent<InteractionEvent>(go);
                };
            }
            else if (!interactable.useEvents && hasEvent && !eventOnly)
            {
                EditorGUILayout.HelpBox($"{interactable.name}: useEvents đang tắt nhưng vẫn còn InteractionEvent.", MessageType.Warning);
                if (GUILayout.Button("Xoá InteractionEvent"))
                {
                    Undo.DestroyObjectImmediate(ev);
                    GUIUtility.ExitGUI();
                }
            }
        }
    }
}
