using UnityEditor;
using UnityEngine;

/// <summary>
/// Kho vật liệu ở sảnh vào (Resources/Supplies), RenovationDirector xếp đồ sửa chữa lên gọn gàng:
///  - SupplyShelf: kệ sắt V lỗ 4 tầng (giống kệ kho), cỡ vừa người chơi cao ~1m. Tầng: "Level0..3" (mặt trên tầng, tâm).
///  - PanelRack: giá đựng tấm (khung sắt, các khe song song tường): tấm tường / tấm vá / kính dựng đứng trong khe "Slot0..4".
/// Quy ước đồ gắn tường: +Z hướng VÀO tường, mặt tường ở z = 0, gốc ở sàn.
/// Menu: Tools > Horsing Around > Generate Supply Shelves (Generate Lowpoly Props cũng gọi).
/// </summary>
public static partial class PropGenerator
{
    private const string SupplyDir = "Assets/Resources/Supplies";

    [MenuItem("Tools/Horsing Around/Generate Supply Shelves")]
    private static void SuppliesMenu()
    {
        GenerateSupplies();
        EditorUtility.DisplayDialog("Supply Shelves", $"Đã tạo prefab trong:\n{SupplyDir}", "OK");
    }

    public static void GenerateSupplies()
    {
        box = GetOrCreateMesh("LP_Box", BuildBox);
        bool ownScene = !previewScene.IsValid();
        if (ownScene) previewScene = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
        try { CreateSupplyStorage(); }
        finally { if (ownScene) UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(previewScene); }
        AssetDatabase.SaveAssets();
    }

    private static void CreateSupplyStorage()
    {
        Material steel = Mat("LP_ShelfSteel", new Color(0.52f, 0.58f, 0.64f), 0.45f, 0.6f);
        Material steelDark = Mat("LP_ShelfSteelDark", new Color(0.36f, 0.4f, 0.45f), 0.4f, 0.6f);
        Material holeMat = Mat("LP_Hole", new Color(0.03f, 0.03f, 0.035f), 0f);
        Material cardboard = Mat("LP_Cardboard", new Color(0.62f, 0.47f, 0.3f), 0.1f);
        Material label = Mat("LP_SupplyLabel", new Color(0.95f, 0.85f, 0.2f), 0.3f, 0f, false, new Color(0.3f, 0.25f, 0.02f));

        // ----- Kệ sắt V lỗ
        {
            const float w = 1.1f, d = 0.42f, h = 1.28f, post = 0.04f, t = 0.006f;
            float[] levels = { 0.06f, 0.46f, 0.86f, 1.24f };
            GameObject root = NewRoot("SupplyShelf", 0);
            Transform r = root.transform;
            float zBack = -0.03f, zFront = zBack - d;

            // 4 cột thép góc chữ L (2 bản mỏng) + hàng lỗ dọc theo thân
            foreach (float x in new[] { -w * 0.5f, w * 0.5f })
            {
                foreach (float z in new[] { zBack, zFront })
                {
                    float sx = x < 0f ? 1f : -1f, sz = z > zFront + 0.01f ? -1f : 1f;
                    Transform a = Part(r, "Post", box, steel, new Vector3(x + sx * post * 0.5f, h * 0.5f, z), new Vector3(post, h, t));
                    Transform b = Part(r, "Post", box, steel, new Vector3(x, h * 0.5f, z + sz * post * 0.5f), new Vector3(t, h, post));
                    a.gameObject.AddComponent<BoxCollider>();
                    b.gameObject.AddComponent<BoxCollider>();
                    for (float y = 0.08f; y < h - 0.05f; y += 0.075f)
                    {
                        // Lỗ oval (dài) xen lỗ tròn nhỏ, giống thép V lỗ
                        bool slot = Mathf.RoundToInt(y / 0.075f) % 2 == 0;
                        Part(r, "Hole", box, holeMat, new Vector3(x + sx * post * 0.5f, y, z - (z > zFront + 0.01f ? 0.004f : -0.004f)),
                            new Vector3(slot ? 0.01f : 0.008f, slot ? 0.035f : 0.008f, 0.002f));
                        Part(r, "Hole", box, holeMat, new Vector3(x + (x < 0f ? -0.004f : 0.004f), y, z + sz * post * 0.5f),
                            new Vector3(0.002f, slot ? 0.035f : 0.008f, slot ? 0.01f : 0.008f));
                    }
                }
            }
            // 4 tầng: mâm thép có gờ trước / sau
            for (int i = 0; i < levels.Length; i++)
            {
                float y = levels[i];
                Transform deck = Part(r, "Deck" + i, box, steelDark, new Vector3(0f, y - 0.012f, (zBack + zFront) * 0.5f), new Vector3(w, 0.024f, d));
                deck.gameObject.AddComponent<BoxCollider>();
                Part(r, "LipFront" + i, box, steel, new Vector3(0f, y - 0.025f, zFront + 0.005f), new Vector3(w, 0.05f, 0.012f));
                Part(r, "LipBack" + i, box, steel, new Vector3(0f, y - 0.025f, zBack - 0.005f), new Vector3(w, 0.05f, 0.012f));
                var marker = new GameObject("Level" + i).transform;
                marker.SetParent(r, false);
                marker.localPosition = new Vector3(0f, y, (zBack + zFront) * 0.5f);
            }
            // Thanh giằng chéo phía sau + ke góc
            Part(r, "Brace", box, steel, new Vector3(0f, h * 0.5f, zBack + 0.01f), new Vector3(0.025f, Mathf.Sqrt(w * w + h * h) * 0.98f, 0.005f), new Vector3(0f, 0f, Mathf.Atan2(w, h) * Mathf.Rad2Deg));
            foreach (float x in new[] { -w * 0.5f + 0.03f, w * 0.5f - 0.03f })
                Part(r, "Foot", box, steelDark, new Vector3(x, 0.006f, (zBack + zFront) * 0.5f), new Vector3(0.08f, 0.012f, d + 0.04f));
            // Biển nhãn "SUPPLIES" ở tầng trên
            Part(r, "Label", box, label, new Vector3(0f, levels[3] - 0.03f, zFront - 0.006f), new Vector3(0.3f, 0.05f, 0.004f));
            // Vài thùng carton trang trí ở tầng dưới cùng (bên phải - chừa chỗ cho đồ)
            Part(r, "Box", box, cardboard, new Vector3(w * 0.3f, levels[0] + 0.12f, (zBack + zFront) * 0.5f), new Vector3(0.36f, 0.24f, 0.3f));
            Part(r, "Box", box, cardboard, new Vector3(w * 0.3f + 0.05f, levels[0] + 0.3f, (zBack + zFront) * 0.5f), new Vector3(0.26f, 0.12f, 0.24f), new Vector3(0f, 12f, 0f));
            SaveTo(root, SupplyDir, "SupplyShelf");
        }

        // ----- Giá dựng tấm (panel rack)
        {
            const float w = 1.3f, d = 0.52f, h = 0.62f;
            GameObject root = NewRoot("PanelRack", 0);
            Transform r = root.transform;
            float zBack = -0.03f, zFront = zBack - d;
            Transform floorPlate = Part(r, "Base", box, steelDark, new Vector3(0f, 0.02f, (zBack + zFront) * 0.5f), new Vector3(w, 0.04f, d));
            floorPlate.gameObject.AddComponent<BoxCollider>();
            foreach (float x in new[] { -w * 0.5f, w * 0.5f })
            {
                Transform end = Part(r, "End", box, steel, new Vector3(x, h * 0.5f, (zBack + zFront) * 0.5f), new Vector3(0.03f, h, d));
                end.gameObject.AddComponent<BoxCollider>();
                for (float y = 0.1f; y < h - 0.05f; y += 0.09f)
                    Part(r, "Hole", box, holeMat, new Vector3(x + (x < 0f ? -0.016f : 0.016f), y, (zBack + zFront) * 0.5f), new Vector3(0.002f, 0.035f, 0.012f));
            }
            // Thanh chia khe song song tường (trên + dưới), tấm dựng đứng giữa các thanh
            const int slots = 5;
            float pitch = d / slots;
            for (int i = 0; i <= slots; i++)
            {
                float z = zBack - i * pitch;
                Part(r, "RailTop" + i, box, steel, new Vector3(0f, h - 0.02f, z), new Vector3(w, 0.02f, 0.015f));
                Part(r, "RailLow" + i, box, steel, new Vector3(0f, 0.08f, z), new Vector3(w, 0.02f, 0.015f));
            }
            for (int i = 0; i < slots; i++)
            {
                var marker = new GameObject("Slot" + i).transform;
                marker.SetParent(r, false);
                marker.localPosition = new Vector3(0f, 0.04f, zBack - (i + 0.5f) * pitch);
            }
            Part(r, "Label", box, label, new Vector3(0f, h - 0.06f, zFront - 0.01f), new Vector3(0.3f, 0.05f, 0.004f));
            SaveTo(root, SupplyDir, "PanelRack");
        }
    }
}
