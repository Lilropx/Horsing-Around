using UnityEditor;
using UnityEngine;

/// <summary>Nút sinh / xoá nhà ngay trong Editor (không cần Play) để xem trước bố cục.</summary>
[CustomEditor(typeof(LevelGenerator))]
public class LevelGeneratorEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        var gen = (LevelGenerator)target;
        EditorGUILayout.Space();

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Sinh (seed mới)"))
            {
                Undo.RegisterFullObjectHierarchyUndo(gen.gameObject, "Generate Level");
                gen.Generate(Random.Range(0, int.MaxValue), gen.Difficulty);
                MarkDirty(gen);
            }

            if (GUILayout.Button("Sinh lại (seed này)"))
            {
                Undo.RegisterFullObjectHierarchyUndo(gen.gameObject, "Generate Level");
                gen.Generate(gen.Seed, gen.Difficulty);
                MarkDirty(gen);
            }

            if (GUILayout.Button("Xoá"))
            {
                Undo.RegisterFullObjectHierarchyUndo(gen.gameObject, "Clear Level");
                gen.Clear();
                MarkDirty(gen);
            }
        }

        EditorGUILayout.HelpBox(
            "Nhà sinh trong Edit mode chỉ để xem trước. Khi Play, nếu 'Generate On Start' bật thì nhà sẽ được sinh lại.",
            MessageType.Info);
    }

    private static void MarkDirty(LevelGenerator gen)
    {
        EditorUtility.SetDirty(gen);
        if (!Application.isPlaying)
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gen.gameObject.scene);
    }
}
