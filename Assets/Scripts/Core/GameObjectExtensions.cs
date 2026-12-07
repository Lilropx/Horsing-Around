using UnityEngine;

public static class GameObjectExtensions
{
    /// <summary>Đổi layer cho object và toàn bộ object con.</summary>
    public static void SetLayerRecursive(this GameObject go, int layer)
    {
        go.layer = layer;
        Transform t = go.transform;
        for (int i = 0; i < t.childCount; i++)
        {
            t.GetChild(i).gameObject.SetLayerRecursive(layer);
        }
    }
}