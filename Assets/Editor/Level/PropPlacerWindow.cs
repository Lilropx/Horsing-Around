using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Công cụ xếp vật cản / đồ đạc / nhiệm vụ nhanh trong Scene view (cả trong Prefab Mode của phòng).
/// Menu: Tools > Horsing Around > Prop Placer.
///
/// Cách dùng:
///   1. Chọn một prefab trong bảng (lấy từ các thư mục ở mục "Thư mục").
///   2. Rê chuột trong Scene view: bóng mờ (ghost) bám theo bề mặt.
///        - Trỏ vào sàn: đặt đứng trên sàn, xoay theo bước góc, bám lưới.
///        - Trỏ vào tường: đồ gắn tường (cửa sổ, ô tường, cầu dao) dính lên tường;
///          đồ đặt sàn (tủ, kệ, sofa) tự lùi sát chân tường, lưng (+Z) quay vào tường.
///   3. Click trái để đặt (đặt liên tục được). R / Shift+R xoay, Esc để thoát.
/// Đặt bên trong một RoomModule thì object được gom vào con "Props" của phòng.
/// Có thêm nút đặt RoomSpawnPoint (điểm việc / quái / người chơi) để thiết kế phòng mới.
/// </summary>
public class PropPlacerWindow : EditorWindow
{
    private const string PrefsFolders = "HA_PropPlacer_Folders";
    private static readonly string[] DefaultFolders = { "Assets/Prefabs/Obstacles", "Assets/Prefabs/Props", "Assets/Prefabs/Power" };

    private List<string> folders = new List<string>();
    private readonly List<GameObject> palette = new List<GameObject>();

    private GameObject selectedPrefab;
    private RoomSpawnPoint.SpawnType? selectedMarker;
    private bool placing;

    // Cài đặt
    private bool snapToGrid = true;
    private float gridSize = 0.25f;
    private int rotationStepIndex = 2;
    private static readonly float[] RotationSteps = { 15f, 45f, 90f };
    private bool randomYaw;
    private bool backAgainstWall = true;
    private bool autoParentToRoom = true;

    private float yaw;
    private GameObject ghost;
    private GameObject ghostSource;
    private Vector2 scroll;

    private bool hasPose;
    private Vector3 posePos;
    private Quaternion poseRot;
    private Transform poseHitTransform;

    [MenuItem("Tools/Horsing Around/Prop Placer")]
    private static void Open()
    {
        var w = GetWindow<PropPlacerWindow>("Prop Placer");
        w.minSize = new Vector2(300f, 420f);
    }

    private void OnEnable()
    {
        string saved = EditorPrefs.GetString(PrefsFolders, string.Join(";", DefaultFolders));
        folders = new List<string>(saved.Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries));
        RefreshPalette();
        SceneView.duringSceneGui += OnSceneGUI;
    }

    private void OnDisable()
    {
        SceneView.duringSceneGui -= OnSceneGUI;
        DestroyGhost();
    }

    // ================================================================ Cửa sổ

    private void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);

        // --- Trạng thái
        using (new EditorGUILayout.HorizontalScope())
        {
            GUI.backgroundColor = placing ? new Color(0.5f, 1f, 0.5f) : Color.white;
            if (GUILayout.Button(placing ? "ĐANG ĐẶT (Esc để dừng)" : "Bắt đầu đặt", GUILayout.Height(28)))
                SetPlacing(!placing);
            GUI.backgroundColor = Color.white;
        }
        string current = selectedMarker.HasValue ? $"Spawn point: {selectedMarker}" : selectedPrefab != null ? selectedPrefab.name : "(chưa chọn)";
        EditorGUILayout.LabelField("Đang chọn", current, EditorStyles.boldLabel);

        // --- Cài đặt
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Cài đặt", EditorStyles.boldLabel);
        snapToGrid = EditorGUILayout.Toggle("Bám lưới", snapToGrid);
        using (new EditorGUI.DisabledScope(!snapToGrid))
            gridSize = Mathf.Max(0.05f, EditorGUILayout.FloatField("Ô lưới (m)", gridSize));
        rotationStepIndex = EditorGUILayout.Popup("Bước xoay (R)", rotationStepIndex, new[] { "15°", "45°", "90°" });
        randomYaw = EditorGUILayout.Toggle("Xoay ngẫu nhiên khi đặt", randomYaw);
        backAgainstWall = EditorGUILayout.Toggle("Đồ sàn tựa lưng vào tường", backAgainstWall);
        autoParentToRoom = EditorGUILayout.Toggle("Gom vào 'Props' của phòng", autoParentToRoom);
        EditorGUILayout.LabelField("Góc xoay hiện tại", $"{yaw:0}°");

        // --- Bảng prefab
        EditorGUILayout.Space();
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.LabelField($"Prefab ({palette.Count})", EditorStyles.boldLabel);
            if (GUILayout.Button("Làm mới", GUILayout.Width(70))) RefreshPalette();
        }
        DrawPalette();

        // --- Spawn point
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Đặt RoomSpawnPoint (thiết kế phòng)", EditorStyles.boldLabel);
        var types = (RoomSpawnPoint.SpawnType[])System.Enum.GetValues(typeof(RoomSpawnPoint.SpawnType));
        for (int i = 0; i < types.Length; i += 2)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                for (int j = i; j < Mathf.Min(i + 2, types.Length); j++)
                {
                    bool on = selectedMarker == types[j];
                    GUI.backgroundColor = on ? new Color(0.6f, 0.85f, 1f) : Color.white;
                    if (GUILayout.Button(types[j].ToString()))
                    {
                        selectedMarker = types[j];
                        selectedPrefab = null;
                        SetPlacing(true);
                    }
                }
                GUI.backgroundColor = Color.white;
            }
        }

        // --- Tiện ích cho object đang chọn
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Object đang chọn trong Hierarchy", EditorStyles.boldLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Thả xuống sàn")) DropSelectionToFloor();
            if (GUILayout.Button("Bám lưới")) SnapSelectionToGrid();
            if (GUILayout.Button("Xoay 90°")) RotateSelection(90f);
        }

        // --- Thư mục
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Thư mục lấy prefab", EditorStyles.boldLabel);
        for (int i = 0; i < folders.Count; i++)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                folders[i] = EditorGUILayout.TextField(folders[i]);
                if (GUILayout.Button("X", GUILayout.Width(22)))
                {
                    folders.RemoveAt(i);
                    SaveFolders();
                    RefreshPalette();
                    GUIUtility.ExitGUI();
                }
            }
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("+ Thêm thư mục đang chọn trong Project"))
            {
                string path = AssetDatabase.GetAssetPath(Selection.activeObject);
                if (AssetDatabase.IsValidFolder(path) && !folders.Contains(path))
                {
                    folders.Add(path);
                    SaveFolders();
                    RefreshPalette();
                }
            }
            if (GUILayout.Button("Lưu", GUILayout.Width(50)))
            {
                SaveFolders();
                RefreshPalette();
            }
        }

        EditorGUILayout.HelpBox(
            "Click trái: đặt   |   R / Shift+R: xoay   |   Esc: dừng\n" +
            "Trỏ vào tường: đồ gắn tường dính lên tường, đồ sàn lùi sát chân tường.\n" +
            "Vật cản layer Default sẽ được tính vào NavMesh khi sinh nhà.",
            MessageType.Info);

        EditorGUILayout.EndScrollView();
    }

    private void DrawPalette()
    {
        const float cell = 84f;
        int perRow = Mathf.Max(1, Mathf.FloorToInt((position.width - 20f) / (cell + 4f)));
        bool loading = false;

        for (int i = 0; i < palette.Count; i += perRow)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                for (int j = i; j < Mathf.Min(i + perRow, palette.Count); j++)
                {
                    GameObject p = palette[j];
                    if (p == null) continue;

                    Texture tex = AssetPreview.GetAssetPreview(p);
                    if (tex == null)
                    {
                        loading |= AssetPreview.IsLoadingAssetPreview(p.GetInstanceID());
                        tex = AssetPreview.GetMiniThumbnail(p);
                    }

                    bool on = selectedPrefab == p && !selectedMarker.HasValue;
                    GUI.backgroundColor = on ? new Color(0.5f, 1f, 0.5f) : Color.white;
                    var content = new GUIContent(p.name, tex, p.name);
                    var style = new GUIStyle(GUI.skin.button)
                    {
                        imagePosition = ImagePosition.ImageAbove,
                        fontSize = 9,
                        wordWrap = true,
                    };
                    if (GUILayout.Button(content, style, GUILayout.Width(cell), GUILayout.Height(cell)))
                    {
                        selectedPrefab = p;
                        selectedMarker = null;
                        SetPlacing(true);
                    }
                    GUI.backgroundColor = Color.white;
                }
            }
        }

        if (loading) Repaint();
    }

    private void RefreshPalette()
    {
        palette.Clear();
        var valid = folders.FindAll(AssetDatabase.IsValidFolder);
        if (valid.Count == 0) return;

        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", valid.ToArray()))
        {
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            if (go != null && go.GetComponent<RoomModule>() == null) palette.Add(go);
        }
        palette.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
    }

    private void SaveFolders() => EditorPrefs.SetString(PrefsFolders, string.Join(";", folders));

    private void SetPlacing(bool on)
    {
        placing = on;
        if (!on) DestroyGhost();
        if (on) SceneView.lastActiveSceneView?.Focus();
        Repaint();
        SceneView.RepaintAll();
    }

    // ================================================================ Scene view

    private void OnSceneGUI(SceneView view)
    {
        if (!placing || (selectedPrefab == null && !selectedMarker.HasValue))
        {
            DestroyGhost();
            return;
        }

        Event e = Event.current;
        int controlId = GUIUtility.GetControlID(FocusType.Passive);
        HandleUtility.AddDefaultControl(controlId); // chặn click chọn object khi đang đặt

        // Phím tắt
        if (e.type == EventType.KeyDown)
        {
            if (e.keyCode == KeyCode.Escape)
            {
                SetPlacing(false);
                e.Use();
                return;
            }
            if (e.keyCode == KeyCode.R)
            {
                yaw = Mathf.Repeat(yaw + (e.shift ? -1f : 1f) * RotationSteps[rotationStepIndex], 360f);
                e.Use();
                Repaint();
            }
        }

        if (e.type == EventType.MouseMove || e.type == EventType.MouseDrag || e.type == EventType.Layout || e.type == EventType.Repaint || e.type == EventType.MouseDown)
            UpdatePose(e.mousePosition);

        if (!hasPose) return;

        UpdateGhost();

        // Vẽ điểm đặt
        Handles.color = new Color(0.4f, 1f, 0.5f, 0.9f);
        Handles.DrawWireDisc(posePos, poseRot * Vector3.up, 0.25f);
        Handles.DrawLine(posePos, posePos + poseRot * Vector3.forward * 0.5f);

        if (e.type == EventType.MouseDown && e.button == 0 && !e.alt)
        {
            Place();
            e.Use();
        }
    }

    private void UpdatePose(Vector2 mousePos)
    {
        Ray ray = HandleUtility.GUIPointToWorldRay(mousePos);
        PhysicsScene physics = CurrentScene().GetPhysicsScene();
        Physics.SyncTransforms();

        int mask = ~(1 << 2); // bỏ Ignore Raycast (ghost)
        Vector3 point, normal;
        Transform hitTransform = null;

        if (physics.Raycast(ray.origin, ray.direction, out RaycastHit hit, 500f, mask, QueryTriggerInteraction.Ignore))
        {
            point = hit.point;
            normal = hit.normal;
            hitTransform = hit.transform;
        }
        else
        {
            var ground = new Plane(Vector3.up, Vector3.zero);
            if (!ground.Raycast(ray, out float enter))
            {
                hasPose = false;
                return;
            }
            point = ray.GetPoint(enter);
            normal = Vector3.up;
        }

        bool onWall = Mathf.Abs(normal.y) < 0.5f;
        Vector3 wallNormal = Vector3.ProjectOnPlane(normal, Vector3.up).normalized;

        if (selectedMarker.HasValue)
        {
            // Spawn point: WallTask dính tường (forward hướng vào phòng), còn lại đặt trên sàn
            if (onWall && selectedMarker == RoomSpawnPoint.SpawnType.WallTask)
            {
                posePos = point + wallNormal * 0.05f;
                poseRot = Quaternion.LookRotation(wallNormal, Vector3.up);
            }
            else
            {
                posePos = onWall ? DropToFloor(physics, point + wallNormal * 0.5f, mask) : point;
                poseRot = Quaternion.Euler(0f, yaw, 0f);
            }
        }
        else if (onWall && IsWallMounted(selectedPrefab))
        {
            // Đồ gắn tường: +Z hướng vào tường
            posePos = point;
            if (snapToGrid)
            {
                posePos.y = RoomGrid.Snap(posePos.y, gridSize);
                Vector3 along = Vector3.Cross(Vector3.up, wallNormal);
                float a = Vector3.Dot(posePos, along);
                posePos += along * (RoomGrid.Snap(a, gridSize) - a);
            }
            poseRot = Quaternion.LookRotation(-wallNormal, Vector3.up);
        }
        else if (onWall && backAgainstWall)
        {
            // Đồ sàn trỏ vào tường: lùi sát chân tường, lưng (+Z) quay vào tường
            poseRot = Quaternion.LookRotation(-wallNormal, Vector3.up);
            float back = 0.3f;
            if (selectedPrefab.TryGetComponent(out BoxCollider box))
                back = box.size.z * 0.5f + box.center.z;
            Vector3 p = point + wallNormal * (back + 0.01f);
            posePos = DropToFloor(physics, p, mask);
        }
        else
        {
            posePos = point;
            if (snapToGrid)
            {
                posePos.x = RoomGrid.Snap(posePos.x, gridSize);
                posePos.z = RoomGrid.Snap(posePos.z, gridSize);
            }
            poseRot = Quaternion.Euler(0f, yaw, 0f);
        }

        poseHitTransform = hitTransform;
        hasPose = true;
    }

    private static Vector3 DropToFloor(PhysicsScene physics, Vector3 p, int mask)
    {
        if (physics.Raycast(p + Vector3.up * 0.5f, Vector3.down, out RaycastHit h, 20f, mask, QueryTriggerInteraction.Ignore))
            return h.point;
        p.y = 0f;
        return p;
    }

    private static bool IsWallMounted(GameObject prefab)
    {
        if (prefab == null) return false;
        if (prefab.GetComponentInChildren<WallSlot>(true) != null) return true;
        if (prefab.GetComponentInChildren<Repairable>(true) != null) return true;
        if (prefab.GetComponentInChildren<NailPoint>(true) != null) return true;
        if (prefab.GetComponentInChildren<FuseBox>(true) != null) return true;
        string n = prefab.name.ToLowerInvariant();
        return n.Contains("window") || n.Contains("wallmount") || n.Contains("painting") || n.Contains("poster");
    }

    // ================================================================ Đặt

    private void Place()
    {
        Scene scene = CurrentScene();
        Transform parent = ResolveParent();
        GameObject go;

        if (selectedMarker.HasValue)
        {
            go = new GameObject($"Spawn_{selectedMarker.Value}");
            SceneManager.MoveGameObjectToScene(go, scene);
            var sp = go.AddComponent<RoomSpawnPoint>();
            sp.type = selectedMarker.Value;
        }
        else
        {
            go = (GameObject)PrefabUtility.InstantiatePrefab(selectedPrefab, scene);
        }

        Undo.RegisterCreatedObjectUndo(go, "Place Prop");
        if (parent != null) Undo.SetTransformParent(go.transform, parent, "Place Prop");

        float finalYaw = randomYaw && !selectedMarker.HasValue && IsFloorPose() ? Random.Range(0f, 360f) : 0f;
        go.transform.SetPositionAndRotation(posePos, poseRot * Quaternion.Euler(0f, finalYaw, 0f));

        // Spawn point mới: cập nhật danh sách của phòng
        RoomModule room = go.GetComponentInParent<RoomModule>();
        if (room != null && selectedMarker.HasValue)
        {
            Undo.RecordObject(room, "Place Spawn Point");
            room.EditorCollectReferences();
            EditorUtility.SetDirty(room);
        }

        EditorSceneManager.MarkSceneDirty(scene);
    }

    private bool IsFloorPose() => Vector3.Dot(poseRot * Vector3.up, Vector3.up) > 0.9f;

    private Transform ResolveParent()
    {
        RoomModule room = null;
        if (autoParentToRoom && poseHitTransform != null) room = poseHitTransform.GetComponentInParent<RoomModule>();

        if (room != null)
        {
            string childName = selectedMarker.HasValue ? "SpawnPoints" : "Props";
            Transform t = room.transform.Find(childName);
            if (t == null)
            {
                var go = new GameObject(childName);
                Undo.RegisterCreatedObjectUndo(go, "Create Props Group");
                Undo.SetTransformParent(go.transform, room.transform, "Create Props Group");
                go.transform.localPosition = Vector3.zero;
                go.transform.localRotation = Quaternion.identity;
                t = go.transform;
            }
            return t;
        }

        PrefabStage stage = PrefabStageUtility.GetCurrentPrefabStage();
        return stage != null ? stage.prefabContentsRoot.transform : null;
    }

    private static Scene CurrentScene()
    {
        PrefabStage stage = PrefabStageUtility.GetCurrentPrefabStage();
        return stage != null ? stage.scene : SceneManager.GetActiveScene();
    }

    // ================================================================ Ghost

    private void UpdateGhost()
    {
        GameObject source = selectedMarker.HasValue ? null : selectedPrefab;
        if (ghost != null && ghostSource != source) DestroyGhost();

        if (source == null)
        {
            // Spawn point: chỉ vẽ handle
            Handles.color = new Color(1f, 0.8f, 0.2f);
            Handles.SphereHandleCap(0, posePos, Quaternion.identity, 0.2f, EventType.Repaint);
            return;
        }

        if (ghost == null)
        {
            ghost = Instantiate(source);
            ghost.name = "__PropPlacerGhost";
            ghost.hideFlags = HideFlags.HideAndDontSave;
            SceneManager.MoveGameObjectToScene(ghost, CurrentScene());
            foreach (Transform t in ghost.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 2;
            foreach (Collider c in ghost.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            ghostSource = source;
        }

        ghost.transform.SetPositionAndRotation(posePos, poseRot);
    }

    private void DestroyGhost()
    {
        if (ghost != null) DestroyImmediate(ghost);
        ghost = null;
        ghostSource = null;
        hasPose = false;
    }

    // ================================================================ Tiện ích selection

    private static void DropSelectionToFloor()
    {
        foreach (Transform t in Selection.transforms)
        {
            PhysicsScene physics = t.gameObject.scene.GetPhysicsScene();
            Physics.SyncTransforms();
            // Tạm tắt collider của chính nó để không tự bắn trúng mình
            Collider[] own = t.GetComponentsInChildren<Collider>();
            var states = new bool[own.Length];
            for (int i = 0; i < own.Length; i++) { states[i] = own[i].enabled; own[i].enabled = false; }
            Physics.SyncTransforms();

            if (physics.Raycast(t.position + Vector3.up * 0.5f, Vector3.down, out RaycastHit hit, 50f, ~(1 << 2), QueryTriggerInteraction.Ignore))
            {
                Undo.RecordObject(t, "Drop To Floor");
                t.position = hit.point;
            }

            for (int i = 0; i < own.Length; i++) own[i].enabled = states[i];
        }
    }

    private void SnapSelectionToGrid()
    {
        foreach (Transform t in Selection.transforms)
        {
            Undo.RecordObject(t, "Snap To Grid");
            Vector3 p = t.position;
            t.position = new Vector3(RoomGrid.Snap(p.x, gridSize), p.y, RoomGrid.Snap(p.z, gridSize));
        }
    }

    private static void RotateSelection(float degrees)
    {
        foreach (Transform t in Selection.transforms)
        {
            Undo.RecordObject(t, "Rotate");
            t.Rotate(Vector3.up, degrees, Space.World);
        }
    }
}
