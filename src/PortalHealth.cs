using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;

namespace WorkerCounter;

// A small health bar above every Greed portal, as wide as the portal, in the colours of the stamina bar. Read-only.
//
// How the game works: Kingdom._portals holds the portals of the island; Damageable._hitPoints starts at initialHitPoints.
// The cracks in the stone stop changing long before the end. Crumbled and destroyed portals get no bar. A cliff portal is
// destroyed with a bomb, not by hitting it, so it only gets a bar once it has been damaged.
public class PortalHealth : MonoBehaviour
{
    private sealed class Bar
    {
        public Portal Portal;
        public GameObject Root;
        public RawImage Fill;
        public Vector3 TopLeft, TopRight; // of the stones, in the world
        public float Width, Filled;       // pixels on the screen; Filled -1 = draw again
        public float NextMeasure;
        public bool Seen;
    }

    private readonly Dictionary<IntPtr, Bar> _bars = new();
    private readonly HashSet<string> _loggedErrors = new();
    private GameObject _canvas;
    private Texture2D _texture;
    private Camera _camera;
    private float _nextSearch;
    private bool _show, _listening;

    public PortalHealth(IntPtr ptr) : base(ptr) { }

    private void Update()
    {
        _show = false;
        try { _show = CounterOverlay.Visible && Plugin.ShowPortalHealth.Value && Refresh(); }
        catch (Exception e) { LogOnce(e); }
        if (_canvas != null && _canvas.activeSelf != _show) _canvas.SetActive(_show);
    }

    // Called right before the UI is drawn. The game moves its camera in LateUpdate; following it any earlier would make the
    // bars lag behind the portals while riding.
    private void BeforeDrawing()
    {
        if (!_show) return;
        if (_loggedErrors.Add("hook")) Plugin.Logger.LogInfo("Portal bars: drawing hook called");
        try { foreach (var bar in _bars.Values) Follow(bar); }
        catch (Exception e) { LogOnce(e); }
    }

    // Fallback in case the drawing hook is not called; the hook runs later and wins.
    private void LateUpdate()
    {
        if (!_show) return;
        try { foreach (var bar in _bars.Values) Follow(bar); }
        catch (Exception e) { LogOnce(e); }
    }

    [HideFromIl2Cpp]
    private bool Refresh()
    {
        if (!CounterOverlay.TryGetKingdom(out var kingdom) || Managers._Inst.game.state == Game.State.Menu) return false;
        var player = CounterOverlay.LocalPlayer(kingdom);
        var view = player == null ? null : player._camera;
        var cameras = CameraMarshaller._Inst;
        _camera = view == null || cameras == null || cameras.camerasCurrentlySplit ? null : view._camera; // not in split screen
        if (_camera == null) return false;

        if (_canvas == null)
        {
            foreach (var bar in _bars.Values) if (bar.Root != null) UnityEngine.Object.Destroy(bar.Root);
            _bars.Clear();
            _canvas = Ui.NewCanvas("PortalHealthCanvas");
            _canvas.GetComponent(Il2CppType.Of<Canvas>()).Cast<Canvas>().sortingOrder = 29000; // below the other displays
            if (_texture == null) _texture = StatusBar.NewStaminaGradient();
        }
        if (!_listening)
        {
            _listening = true;
            Canvas.add_willRenderCanvases((Canvas.WillRenderCanvases)(Action)BeforeDrawing);
        }
        if (Time.unscaledTime >= _nextSearch)
        {
            _nextSearch = Time.unscaledTime + 0.5f;
            FindPortals(kingdom);
        }
        return _bars.Count > 0;
    }

    [HideFromIl2Cpp]
    private void FindPortals(Kingdom kingdom)
    {
        foreach (var bar in _bars.Values) bar.Seen = false;
        var portals = kingdom._portals;
        if (portals != null && portals.Count > 0)
        {
            var copy = new Il2CppReferenceArray<Portal>(portals.Count);
            portals.CopyTo(copy);
            foreach (var portal in copy)
            {
                if (portal == null || !portal.gameObject.activeInHierarchy) continue;
                if (!_bars.TryGetValue(portal.Pointer, out var bar)) _bars[portal.Pointer] = bar = new Bar { Portal = portal };
                bar.Seen = true;
                if (_loggedErrors.Add("found " + portal.name))
                {
                    var body = portal._damageable;
                    Plugin.Logger.LogInfo($"Portal '{portal.name}' found: type {portal.type}, state {portal.state}, " +
                        (body == null ? "no damageable" : $"useHitPoints {body.useHitPoints}, health {body._hitPoints}/{body.initialHitPoints}"));
                }
            }
        }
        var gone = new List<IntPtr>();
        foreach (var (key, bar) in _bars)
        {
            if (bar.Seen) continue;
            if (bar.Root != null) UnityEngine.Object.Destroy(bar.Root);
            gone.Add(key);
        }
        foreach (var key in gone) _bars.Remove(key);
    }

    // 0..1, or -1 for no bar.
    [HideFromIl2Cpp]
    private static float Health(Portal portal)
    {
        var state = portal.state;
        if (state != Portal.State.Open && state != Portal.State.Closed) return -1f;
        var body = portal._damageable;
        if (body == null || !body.useHitPoints) return -1f;
        int left = body._hitPoints, full = body.initialHitPoints;
        if (left <= 0 || full <= 0 || portal.type == Portal.Type.Cliff && left >= full) return -1f;
        return Math.Min(1f, left / (float)full);
    }

    [HideFromIl2Cpp]
    private void Follow(Bar bar)
    {
        var health = bar.Portal == null || _camera == null ? -1f : Health(bar.Portal);
        if (health >= 0f && Time.unscaledTime >= bar.NextMeasure)
        {
            bar.NextMeasure = Time.unscaledTime + 0.5f;
            Measure(bar);
        }
        var visible = health >= 0f && bar.TopRight.x > bar.TopLeft.x;
        float x = 0f, y = 0f;
        var px = Math.Max(1, (int)Math.Round(Screen.height / 540f)); // the stamina bar uses height / 360
        if (visible)
        {
            var left = ToScreen(bar.TopLeft);
            var width = (float)Math.Round((ToScreen(bar.TopRight).x - left.x) / px) * px;
            x = left.x;
            y = Math.Max(left.y - 11f * px, Ui.RowTop + Ui.RowSize * 1.1f); // never on top of the unit row
            visible = width >= 12f * px && x < Screen.width && x + width > 0f;
            if (visible && (bar.Root == null || Math.Abs(width - bar.Width) > 1.5f * px)) Draw(bar, width, px);
        }
        if (bar.Root == null) return;
        if (bar.Root.activeSelf != visible) bar.Root.SetActive(visible);
        if (!visible) return;
        Ui.Place(bar.Root, x, y, bar.Width, 7f * px);

        var inner = bar.Width - 4f * px;
        var filled = Math.Max(px, (float)Math.Round(inner * health / px) * px);
        if (filled == bar.Filled) return;
        bar.Filled = filled;
        bar.Fill.uvRect = new Rect(0f, 0f, filled / inner, 1f); // reveals the gradient from the left, like the stamina bar
        Ui.Place(bar.Fill.gameObject, 2f * px, 2f * px, filled, 3f * px);
    }

    [HideFromIl2Cpp]
    private Vector2 ToScreen(Vector3 world)
    {
        var p = _camera.WorldToScreenPoint(world);
        return new Vector2(p.x / _camera.pixelWidth * Screen.width, (1f - p.y / _camera.pixelHeight) * Screen.height);
    }

    // The outline of the stones. Some portals move, so the largest outline seen counts: the bar must not jump. Goo, ground and shadows belong to the portal as well, but are wider or invisible.
    [HideFromIl2Cpp]
    private void Measure(Bar bar)
    {
        float left = float.MaxValue, right = float.MinValue, top = float.MinValue, z = bar.Portal.transform.position.z;
        var parts = 0;
        // The stones belong to the portal's debris groups, which the game moves out from under the portal.
        var renderers = new List<Component>();
        foreach (var found in bar.Portal.gameObject.GetComponentsInChildren(Il2CppType.Of<SpriteRenderer>(), false)) renderers.Add(found);
        var groups = bar.Portal.debris;
        if (groups != null)
            foreach (var group in groups)
                if (group != null)
                    foreach (var found in group.gameObject.GetComponentsInChildren(Il2CppType.Of<SpriteRenderer>(), false)) renderers.Add(found);
        foreach (var found in renderers)
        {
            var renderer = found == null ? null : found.TryCast<SpriteRenderer>();
            if (renderer == null || !renderer.enabled || !IsStone(renderer.name)) continue;
            var sprite = renderer.sprite;
            var corners = sprite == null ? null : sprite.vertices; // without the empty border of the picture
            if (corners == null || corners.Length == 0 || sprite.name.Contains("destroy")) continue;
            parts++;
            var place = renderer.transform;
            foreach (var corner in corners)
            {
                var p = place.TransformPoint(new Vector3(renderer.flipX ? -corner.x : corner.x, corner.y, 0f));
                left = Math.Min(left, p.x);
                right = Math.Max(right, p.x);
                top = Math.Max(top, p.y);
            }
        }
        if (parts == 0)
        {
            if (_loggedErrors.Add("nostones " + bar.Portal.name))
            {
                var names = new List<string>();
                names.Add($"debris groups {(groups == null ? -1 : groups.Length)}");
                foreach (var found in renderers)
                {
                    var r = found == null ? null : found.TryCast<SpriteRenderer>();
                    if (r != null && names.Count < 25) names.Add($"{r.name}={(r.sprite == null ? "-" : r.sprite.name)}{(r.enabled ? "" : "(off)")}");
                }
                Plugin.Logger.LogInfo($"Portal '{bar.Portal.name}': no stone sprites found, parts: {string.Join(", ", names)}");
            }
            return;
        }
        if (bar.TopRight.x > bar.TopLeft.x)
        {
            left = Math.Min(left, bar.TopLeft.x);
            right = Math.Max(right, bar.TopRight.x);
            top = Math.Max(top, bar.TopLeft.y);
        }
        bar.TopLeft = new Vector3(left, top, z);
        bar.TopRight = new Vector3(right, top, z);
        var name = bar.Portal.name;
        if (_loggedErrors.Add("size " + name)) Plugin.Logger.LogInfo($"Portal '{name}' ({bar.Portal.type}): {parts} stones, {right - left:0.##} wide, {top - bar.Portal.transform.position.y:0.##} high, health {bar.Portal._damageable._hitPoints}/{bar.Portal._damageable.initialHitPoints}");
    }

    private static bool IsStone(string name) =>
        name.Contains("portal_front") || name.Contains("portal_back") || name.StartsWith("cliff_cave_stone") || name is "Bottom Front" or "Bottom Back";

    // Same build as the stamina bar: dark outline with cut corners, bronze rim, dark trough, fill.
    [HideFromIl2Cpp]
    private void Draw(Bar bar, float width, int px)
    {
        if (bar.Root != null) UnityEngine.Object.Destroy(bar.Root);
        bar.Root = Ui.NewObject("Portal", _canvas.transform);
        bar.Width = width;
        bar.Filled = -1f;
        var height = 7f * px;
        Block(bar, px, 0f, width - 2f * px, height, StatusBar.Dark);
        Block(bar, 0f, px, width, height - 2f * px, StatusBar.Dark);
        Block(bar, px, px, width - 2f * px, height - 2f * px, StatusBar.Bronze);
        Block(bar, 2f * px, 2f * px, width - 4f * px, height - 4f * px, StatusBar.Trough);
        bar.Fill = Block(bar, 2f * px, 2f * px, px, height - 4f * px, Color.white);
        bar.Fill.texture = _texture;
    }

    [HideFromIl2Cpp]
    private static RawImage Block(Bar bar, float x, float y, float width, float height, Color color)
    {
        var go = Ui.NewObject("Block", bar.Root.transform);
        var image = go.AddComponent<RawImage>();
        image.color = color;
        image.raycastTarget = false;
        Ui.Place(go, x, y, width, height);
        return image;
    }

    [HideFromIl2Cpp]
    private void LogOnce(Exception e)
    {
        if (_loggedErrors.Add(e.Message)) Plugin.Logger.LogError(e);
    }
}
