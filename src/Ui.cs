using System;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.UI;

namespace WorkerCounter;

// Small helpers for the mod's own UI objects. Positions are pixels from the top left corner of the parent.
internal static class Ui
{
    private static Font _font;

    // Shared look of the top row: unit counter and red moon indicator use the same size and height.
    public static float RowSize => Math.Max(16f, Screen.height * Plugin.IconSize.Value / 100f);
    public static float RowTop => Screen.height * Plugin.TopOffset.Value / 100f;
    public static int RowFontSize => (int)(RowSize * 0.6f);

    // The drawn part of a sprite inside its texture, without the empty border.
    public static bool TryGetSpriteArea(Sprite sprite, out Texture2D texture, out Rect area, out float width, out float height)
    {
        texture = null; area = default; width = height = 0f;
        if (sprite == null) return false;
        texture = sprite.texture;
        var uv = sprite.uv;
        if (texture == null || uv == null || uv.Length == 0) return false;
        float x0 = 1f, y0 = 1f, x1 = 0f, y1 = 0f;
        foreach (var p in uv)
        {
            x0 = Math.Min(x0, p.x); x1 = Math.Max(x1, p.x);
            y0 = Math.Min(y0, p.y); y1 = Math.Max(y1, p.y);
        }
        width = (x1 - x0) * texture.width;
        height = (y1 - y0) * texture.height;
        area = new Rect(x0, y0, x1 - x0, y1 - y0);
        return width >= 4f && height >= 6f;
    }

    public static GameObject NewCanvas(string name)
    {
        var go = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
        UnityEngine.Object.DontDestroyOnLoad(go);
        var canvas = go.AddComponent<Canvas>(); // no raycaster: never catches clicks
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30000;
        return go;
    }

    public static GameObject NewObject(string name, Transform parent)
    {
        var go = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
        go.AddComponent<RectTransform>();
        go.transform.SetParent(parent, false);
        return go;
    }

    public static Text NewText(Transform parent, TextAnchor anchor)
    {
        if (_font == null) _font = Resources.GetBuiltinResource(Il2CppType.Of<Font>(), "LegacyRuntime.ttf")?.TryCast<Font>();
        var go = NewObject("Text", parent);
        var text = go.AddComponent<Text>();
        text.font = _font;
        text.fontStyle = FontStyle.Bold;
        text.alignment = anchor;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.color = Color.white;
        text.raycastTarget = false;
        var outline = go.AddComponent<Outline>();
        outline.effectColor = Color.black;
        outline.effectDistance = new Vector2(1.5f, 1.5f);
        return text;
    }

    public static void Place(GameObject go, float x, float y, float width, float height)
    {
        var rect = go.transform.Cast<RectTransform>();
        var topLeft = new Vector2(0f, 1f);
        rect.anchorMin = topLeft;
        rect.anchorMax = topLeft;
        rect.pivot = topLeft;
        rect.anchoredPosition = new Vector2((float)Math.Round(x), -(float)Math.Round(y));
        rect.sizeDelta = new Vector2(width, height);
    }
}
