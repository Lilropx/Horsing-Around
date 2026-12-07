using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Bánh quy gừng hình người (Resources/Death/Biscuit): người chơi bị Baker Cat nhào chết biến thành cái bánh này.
/// Các phần tách riêng (Head, ArmL, ArmR, Torso, LegL, LegR) để hoạt cảnh ăn cắn mất từng phần; kem trang trí là con của phần đó.
/// Mặt bánh hướng -Z (nằm ngửa trên sàn khi xoay X 90°).
/// Menu: Tools > Horsing Around > Generate Biscuit.
/// </summary>
public static partial class PropGenerator
{
    [MenuItem("Tools/Horsing Around/Generate Biscuit")]
    private static void BiscuitMenu()
    {
        GenerateBiscuit();
        EditorUtility.DisplayDialog("Biscuit", "Đã tạo Assets/Resources/Death/Biscuit.prefab", "OK");
    }

    public static void GenerateBiscuit()
    {
        box = GetOrCreateMesh("LP_Box", BuildBox);
        layerInteractable = Layer("Interactable");
        bool ownScene = !previewScene.IsValid();
        if (ownScene) previewScene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
        try { CreateBiscuit(); }
        finally { if (ownScene) UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(previewScene); }
        AssetDatabase.SaveAssets();
    }

    private static List<Vector2> Ellipse(float rx, float ry, int n = 16) =>
        Radial(n, a => 1f / Mathf.Sqrt(Mathf.Pow(Mathf.Cos(a) / rx, 2f) + Mathf.Pow(Mathf.Sin(a) / ry, 2f)));

    private static void CreateBiscuit()
    {
        Material dough = Mat("LP_Gingerbread", new Color(0.72f, 0.44f, 0.19f), 0.25f);
        Material doughEdge = Mat("LP_GingerbreadDark", new Color(0.55f, 0.3f, 0.12f), 0.2f);
        Material icing = Mat("LP_Icing", new Color(0.97f, 0.95f, 0.9f), 0.6f, 0f, false, new Color(0.12f, 0.12f, 0.11f));
        Material choc = Mat("LP_BiscuitEye", new Color(0.16f, 0.08f, 0.04f), 0.6f);
        Material red = Mat("LP_CandyRed", new Color(0.85f, 0.1f, 0.1f), 0.7f);
        Material green = Mat("LP_CandyGreen", new Color(0.15f, 0.7f, 0.25f), 0.7f);

        const float thick = 0.06f;
        GameObject root = NewRoot("Biscuit", layerInteractable);
        Transform r = root.transform;

        Transform Piece(string name, List<Vector2> poly, Vector2 at, float rotZ)
        {
            Mesh m = PolyMesh("Biscuit_" + name, Normalize(poly));
            Transform t = Part(r, name, m, dough, new Vector3(at.x, at.y, 0f), new Vector3(1f, 1f, thick), new Vector3(0f, 0f, rotZ));
            // Viền nướng sậm hơn phía sau (dày hơn chút, lùi ra sau)
            Part(t, "Crust", m, doughEdge, new Vector3(0f, 0f, 0.25f), new Vector3(1.04f, 1.04f, 0.6f));
            return t;
        }
        void Deco(Transform parent, string name, Material mat, Vector2 localXY, Vector2 size, float rotZ = 0f)
        {
            // Đặt trên mặt bánh (-Z), bù scale Z của phần cha
            Transform d = Part(parent, name, box, mat, new Vector3(localXY.x, localXY.y, -0.55f), new Vector3(size.x, size.y, 0.15f), new Vector3(0f, 0f, rotZ));
            d.gameObject.layer = layerInteractable;
        }

        Transform head = Piece("Head", Ellipse(0.14f, 0.14f, 18), new Vector2(0f, 0.3f), 0f);
        Transform torso = Piece("Torso", Pts(-0.15f, 0.1f, -0.1f, 0.16f, 0.1f, 0.16f, 0.15f, 0.1f, 0.15f, -0.12f, 0.1f, -0.17f, -0.1f, -0.17f, -0.15f, -0.12f), new Vector2(0f, 0.04f), 0f);
        Transform armL = Piece("ArmL", Ellipse(0.16f, 0.065f), new Vector2(-0.22f, 0.1f), -18f);
        Transform armR = Piece("ArmR", Ellipse(0.16f, 0.065f), new Vector2(0.22f, 0.1f), 18f);
        Transform legL = Piece("LegL", Ellipse(0.07f, 0.17f), new Vector2(-0.085f, -0.2f), -10f);
        Transform legR = Piece("LegR", Ellipse(0.07f, 0.17f), new Vector2(0.085f, -0.2f), 10f);

        // Mặt: mắt sô-cô-la, miệng kem cười
        Deco(head, "EyeL", choc, new Vector2(-0.05f, 0.03f), new Vector2(0.035f, 0.035f));
        Deco(head, "EyeR", choc, new Vector2(0.05f, 0.03f), new Vector2(0.035f, 0.035f));
        for (int i = 0; i < 5; i++)
        {
            float a = Mathf.Lerp(-0.9f, 0.9f, i / 4f);
            Deco(head, "Smile", icing, new Vector2(Mathf.Sin(a) * 0.06f, -0.04f - Mathf.Cos(a) * 0.025f), new Vector2(0.022f, 0.014f), a * Mathf.Rad2Deg);
        }
        // Cúc kẹo trên thân + kem viền cổ tay, cổ chân (zíc zắc)
        Deco(torso, "Button1", red, new Vector2(0f, 0.08f), new Vector2(0.035f, 0.035f), 45f);
        Deco(torso, "Button2", green, new Vector2(0f, 0.01f), new Vector2(0.035f, 0.035f), 45f);
        Deco(torso, "Button3", red, new Vector2(0f, -0.06f), new Vector2(0.035f, 0.035f), 45f);
        foreach (Transform limb in new[] { armL, armR })
            for (int i = 0; i < 3; i++)
                Deco(limb, "Icing", icing, new Vector2((limb == armL ? -1f : 1f) * (0.1f + (i % 2) * 0.012f), -0.035f + i * 0.035f), new Vector2(0.012f, 0.03f), i % 2 == 0 ? 25f : -25f);
        foreach (Transform limb in new[] { legL, legR })
            for (int i = 0; i < 3; i++)
                Deco(limb, "Icing", icing, new Vector2(-0.035f + i * 0.035f, -0.11f + (i % 2) * 0.012f), new Vector2(0.03f, 0.012f), i % 2 == 0 ? 25f : -25f);

        foreach (Transform t in root.GetComponentsInChildren<Transform>()) t.gameObject.layer = layerInteractable;
        FitCollider(root);
        SaveTo(root, "Assets/Resources/Death", "Biscuit");
    }
}
