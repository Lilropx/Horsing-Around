using System.Collections.Generic;
using System.IO;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.Components;
using Unity.Netcode.Transports.UTP;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Dựng các prefab mạng trong Assets/Resources/Net (NetSession nạp bằng Resources.Load):
///  - NetworkManager: NetworkManager + UnityTransport, bật scene management, không tự spawn player prefab
///    (host spawn capsule khi client đã tải xong scene).
///  - NetPlayer: capsule người chơi (NetworkTransform quyền Owner) + mặt nạ, đèn pin, bảng tên, chấm "đang nói".
///  - NetMonsterProxy: bóng quái cho client (NetworkTransform quyền Server) + danh sách prefab quái.
/// Bật Run In Background (chơi online thì cửa sổ mất focus vẫn phải chạy).
/// Menu: Tools > Horsing Around > Build Net Prefabs.
/// </summary>
public static class NetPrefabBuilder
{
    private const string Dir = "Assets/Resources/Net";
    private const string MatDir = "Assets/Resources/Net/Materials";
    private const string MonsterDir = "Assets/Prefabs/Monsters";

    [MenuItem("Tools/Horsing Around/Build Net Prefabs")]
    public static void Build()
    {
        Directory.CreateDirectory(Dir);
        Directory.CreateDirectory(MatDir);
        AssetDatabase.Refresh();

        BuildNetworkManager();
        BuildPlayer();
        BuildMonsterProxy();

        PlayerSettings.runInBackground = true;
        AssetDatabase.SaveAssets();
        Debug.Log("[NetPrefabBuilder] Đã dựng prefab mạng trong " + Dir);
    }

    // ================================================================ NetworkManager

    private static void BuildNetworkManager()
    {
        var go = new GameObject("NetworkManager");
        var nm = go.AddComponent<NetworkManager>();
        var utp = go.AddComponent<UnityTransport>();
        utp.MaxPacketQueueSize = 512; // mặc định 128 dễ tràn khi nhiều sự kiện thế giới dồn cùng lúc
        nm.NetworkConfig = new NetworkConfig
        {
            NetworkTransport = utp,
            EnableSceneManagement = true,
            PlayerPrefab = null,
            ConnectionApproval = false,
            TickRate = 30,
        };
        Save(go, Dir + "/NetworkManager.prefab");
    }

    // ================================================================ Capsule người chơi

    private static void BuildPlayer()
    {
        Material body = Mat("NetPlayerBody", "Universal Render Pipeline/Lit", Color.white, 0.35f);
        Material visor = Mat("NetPlayerVisor", "Universal Render Pipeline/Lit", new Color(0.05f, 0.06f, 0.08f), 0.9f);
        Material dot = Mat("NetVoiceDot", "Universal Render Pipeline/Unlit", new Color(0.3f, 1f, 0.4f), 0f);

        var root = new GameObject("NetPlayer");
        root.AddComponent<NetworkObject>();
        var nt = root.AddComponent<NetworkTransform>();
        nt.AuthorityMode = NetworkTransform.AuthorityModes.Owner;
        nt.SyncRotAngleX = false;
        nt.SyncRotAngleZ = false;
        nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
        nt.Interpolate = true;
        var avatar = root.AddComponent<NetPlayerAvatar>();

        // Thân xoay quanh chân (để đổ gục khi chết)
        var pivot = new GameObject("BodyPivot").transform;
        pivot.SetParent(root.transform, false);
        GameObject capsule = Prim(PrimitiveType.Capsule, "Capsule", pivot, new Vector3(0f, 0.5f, 0f), new Vector3(0.42f, 0.5f, 0.42f), body); // = nhân vật thật: cao 1m (CharacterController 2m x scale 0.5)

        var head = new GameObject("Head").transform;
        head.SetParent(pivot, false);
        head.localPosition = new Vector3(0f, 0.8f, 0f); // ngang tầm mắt camera
        Prim(PrimitiveType.Cube, "Visor", head, new Vector3(0f, 0f, 0.18f), new Vector3(0.3f, 0.09f, 0.07f), visor);

        var lightGo = new GameObject("Flashlight");
        lightGo.transform.SetParent(head, false);
        lightGo.transform.localPosition = new Vector3(0.07f, -0.04f, 0.24f);
        var spot = lightGo.AddComponent<Light>();
        spot.type = LightType.Spot;
        spot.range = 14f;
        spot.spotAngle = 55f;
        spot.innerSpotAngle = 30f;
        spot.intensity = 4f;
        spot.color = new Color(1f, 0.93f, 0.8f);
        spot.shadows = LightShadows.None;
        spot.enabled = false;

        var tagGo = new GameObject("NameTag");
        tagGo.transform.SetParent(root.transform, false);
        tagGo.transform.localPosition = new Vector3(0f, 1.25f, 0f);
        var tmp = tagGo.AddComponent<TextMeshPro>();
        tmp.text = "Player";
        tmp.fontSize = 1.3f;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.color = new Color(1f, 1f, 1f, 0.85f);
        tmp.rectTransform.sizeDelta = new Vector2(2.5f, 0.4f);
        if (UIFactory.Font != null) tmp.font = UIFactory.Font;

        GameObject dotGo = Prim(PrimitiveType.Sphere, "VoiceDot", root.transform, new Vector3(0f, 1.42f, 0f), Vector3.one * 0.08f, dot);
        dotGo.GetComponent<Renderer>().enabled = false;

        var so = new SerializedObject(avatar);
        so.FindProperty("body").objectReferenceValue = pivot;
        so.FindProperty("head").objectReferenceValue = head;
        so.FindProperty("flashlight").objectReferenceValue = spot;
        so.FindProperty("nameTag").objectReferenceValue = tmp;
        so.FindProperty("voiceDot").objectReferenceValue = dotGo.GetComponent<Renderer>();
        SerializedProperty tinted = so.FindProperty("tinted");
        tinted.arraySize = 1;
        tinted.GetArrayElementAtIndex(0).objectReferenceValue = capsule.GetComponent<Renderer>();
        so.ApplyModifiedPropertiesWithoutUndo();

        Save(root, Dir + "/NetPlayer.prefab");
    }

    // ================================================================ Bóng quái

    private static void BuildMonsterProxy()
    {
        var root = new GameObject("NetMonsterProxy");
        root.AddComponent<NetworkObject>();
        var nt = root.AddComponent<NetworkTransform>();
        nt.AuthorityMode = NetworkTransform.AuthorityModes.Server;
        nt.SyncRotAngleX = false;
        nt.SyncRotAngleZ = false;
        nt.SyncScaleX = nt.SyncScaleY = nt.SyncScaleZ = false;
        nt.Interpolate = true;
        var proxy = root.AddComponent<NetMonsterProxy>();

        var prefabs = new List<GameObject>();
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { MonsterDir }))
        {
            var p = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
            if (p != null && p.GetComponent<MonsterBase>() != null) prefabs.Add(p);
        }
        var so = new SerializedObject(proxy);
        SerializedProperty arr = so.FindProperty("monsterPrefabs");
        arr.arraySize = prefabs.Count;
        for (int i = 0; i < prefabs.Count; i++) arr.GetArrayElementAtIndex(i).objectReferenceValue = prefabs[i];
        so.ApplyModifiedPropertiesWithoutUndo();

        Save(root, Dir + "/NetMonsterProxy.prefab");
    }

    // ================================================================ Tiện ích

    private static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale, Material mat)
    {
        GameObject g = GameObject.CreatePrimitive(type);
        g.name = name;
        Object.DestroyImmediate(g.GetComponent<Collider>());
        g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        var r = g.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.On;
        return g;
    }

    private static Material Mat(string name, string shader, Color color, float smoothness)
    {
        string path = MatDir + "/" + name + ".mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find(shader));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", color);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        EditorUtility.SetDirty(m);
        return m;
    }

    private static void Save(GameObject go, string path)
    {
        PrefabUtility.SaveAsPrefabAsset(go, path);
        Object.DestroyImmediate(go);
    }
}
