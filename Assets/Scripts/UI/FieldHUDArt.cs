using System.Collections.Generic;
using UnityEngine;

internal static class FieldHUDArt
{
    private static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();

    public static Sprite Load(string name)
    {
        if (sprites.TryGetValue(name, out var sprite) && sprite != null) return sprite;
        var texture = Resources.Load<Texture2D>("FieldHUD/" + name);
        if (texture == null) return null;
        sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.one * 0.5f);
        sprites[name] = sprite;
        return sprite;
    }
}
