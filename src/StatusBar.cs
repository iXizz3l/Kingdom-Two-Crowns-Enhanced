using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;
using UnityEngine.UI;

namespace WorkerCounter;

// Mount stamina bar with weapon and mount cooldowns above it. Read-only, like everything in this mod.
//
// How the game works (from Player.UpdateActionState / Steed / SteedAbility / ItemOfPower):
//  - Stamina is 0..1. Standing and walking refill it, galloping drains it - but not while the mount is well fed.
//  - At 0 there is a chance for a small reserve; otherwise the mount is exhausted and cannot gallop for tiredDuration seconds.
//  - Skills are ready when Time.time passed _nextActivationTime, nothing is active, and stamina covers the cost.
public class StatusBar : MonoBehaviour
{
    internal static readonly Color Dark = new(0.07f, 0.06f, 0.08f, 0.95f);
    internal static readonly Color Bronze = new(0.55f, 0.42f, 0.24f, 1f);
    internal static readonly Color Trough = new(0.17f, 0.14f, 0.16f, 0.95f);
    private static readonly Color ReadyText = new(0.98f, 0.93f, 0.78f, 1f);
    private static readonly Color WaitText = new(0.66f, 0.62f, 0.60f, 1f);

    private const int GradientSteps = 48;

    private GameObject _canvas;
    private RawImage _fill;
    private Text _weaponText, _mountText, _barText;
    private Texture2D _staminaTexture, _wellFedTexture, _tiredTexture;
    private (int Width, int Height) _screen;
    private float _fillX, _fillY, _fillWidth, _fillHeight;

    private float _nextSearch;
    private Player _player;
    private Steed _steed;
    private SteedAbility _mountAbility;
    private RulerAbility _rulerAbility;
    private IntPtr _loggedSteed;
    private readonly HashSet<string> _loggedErrors = new();

    public StatusBar(IntPtr ptr) : base(ptr) { }

    private void Update()
    {
        var show = false;
        try { show = CounterOverlay.Visible && Plugin.ShowStaminaBar.Value && Refresh(); }
        catch (Exception e) { if (_loggedErrors.Add(e.Message)) Plugin.Logger.LogError(e); }
        if (_canvas != null && _canvas.activeSelf != show) _canvas.SetActive(show);
    }

    [HideFromIl2Cpp]
    private bool Refresh()
    {
        if (!CounterOverlay.TryGetKingdom(out var kingdom)) return false;
        if (Time.unscaledTime >= _nextSearch)
        {
            _nextSearch = Time.unscaledTime + 0.5f;
            FindPlayer(kingdom);
        }
        if (_player == null || _steed == null) return false;
        Build();

        var now = Time.time;
        var stamina = Mathf.Clamp01(_steed.Stamina);
        var tired = _steed._tiredTimer - now;
        if (tired > 0f)
        {
            // Exhausted: the bar fills up until galloping is possible again.
            SetFill(_tiredTexture, 1f - Mathf.Clamp01(tired / Math.Max(0.1f, _steed.tiredDuration)));
            SetText(_barText, Seconds(tired), ReadyText);
        }
        else
        {
            SetFill(_steed.WellFedTimer > 0f ? _wellFedTexture : _staminaTexture, stamina);
            SetText(_barText, "", ReadyText);
        }

        ShowWeapon(now);
        ShowMount(now, stamina);
        return true;
    }

    [HideFromIl2Cpp]
    private void ShowWeapon(float now)
    {
        if (_rulerAbility != null)
        {
            var itemAbility = _rulerAbility.TryCast<Rulers.ItemBasedRulerAbility>();
            if (itemAbility == null)
            {
                // Built-in ruler skills use the time since level load, weapons use the normal game time.
                ShowSkill(_weaponText, "Skill", _rulerAbility.nextActivationTime - Time.timeSinceLevelLoad, false, false);
                return;
            }
            var item = itemAbility._itemOfPower;
            if (item != null)
            {
                ShowSkill(_weaponText, "Weapon", item._nextActivationTime - now, itemAbility._isAbilityAnimationRunning, false);
                return;
            }
        }
        SetText(_weaponText, "", ReadyText);
    }

    [HideFromIl2Cpp]
    private void ShowMount(float now, float stamina)
    {
        if (_mountAbility == null) { SetText(_mountText, "", ReadyText); return; }
        ShowSkill(_mountText, "Mount", _mountAbility._nextActivationTime - now, _mountAbility._isAbilityActive, stamina < _mountAbility._staminaCost);
    }

    [HideFromIl2Cpp]
    private static void ShowSkill(Text text, string name, float remaining, bool active, bool lowStamina)
    {
        if (active) SetText(text, name + " active", ReadyText);
        else if (remaining > 0f) SetText(text, name + " " + Seconds(remaining), WaitText);
        else if (lowStamina) SetText(text, name + " low stamina", WaitText);
        else SetText(text, name + " ready", ReadyText);
    }

    private static string Seconds(float s) => (int)Math.Ceiling(s) + "s";

    [HideFromIl2Cpp]
    private void FindPlayer(Kingdom kingdom)
    {
        _player = CounterOverlay.LocalPlayer(kingdom);
        _steed = _player == null ? null : _player._steed;
        _mountAbility = null;
        _rulerAbility = null;
        if (_steed == null) return;

        var abilities = new List<SteedAbility>();
        var all = _steed.steedAbilities;
        if (all != null) foreach (var a in all) if (a != null) abilities.Add(a);
        // Ignore purely passive abilities (no cooldown, no cost); prefer the one the player triggers.
        _mountAbility = abilities.Where(a => a._cooldown > 0.5f || (!a._isAutomaticAbility && a._staminaCost > 0f))
            .OrderBy(a => a._isAutomaticAbility).ThenByDescending(a => a._cooldown).FirstOrDefault();

        foreach (var c in _player.gameObject.GetComponentsInChildren(Il2CppType.Of<RulerAbility>(), false))
        {
            var ability = c == null ? null : c.TryCast<RulerAbility>();
            if (ability != null && ability.enabled) { _rulerAbility = ability; break; }
        }

        if (_loggedSteed == _steed.Pointer) return;
        _loggedSteed = _steed.Pointer;
        Plugin.Logger.LogInfo($"Mount {_steed.steedType}: stamina/s stand={_steed.standStaminaRate} walk={_steed.walkStaminaRate} run={_steed.runStaminaRate}" +
            $", reserve={_steed.reserveStamina} chance={_steed.reserveProbability}, exhausted={_steed.tiredDuration}s, wellFed={_steed.wellFedDuration}s | skills: " +
            string.Join(", ", abilities.Select(a => $"{a.GetIl2CppType().Name}(cooldown={a._cooldown} cost={a._staminaCost} auto={a._isAutomaticAbility})")) +
            $" | ruler: {(_rulerAbility == null ? "none" : _rulerAbility.GetIl2CppType().Name)}" +
            $" item={_rulerAbility?.TryCast<Rulers.ItemBasedRulerAbility>()?._itemOfPower?.itemType.ToString() ?? "none"}");
    }

    // ---- drawing ----

    [HideFromIl2Cpp]
    private void Build()
    {
        var screen = (Screen.width, Screen.height);
        if (_canvas != null && _screen == screen) return;
        if (_canvas != null) UnityEngine.Object.Destroy(_canvas);
        _screen = screen;
        _canvas = Ui.NewCanvas("StatusBarCanvas");
        if (_staminaTexture == null)
        {
            _staminaTexture = NewStaminaGradient();
            _wellFedTexture = NewGradient(new Color(0.80f, 0.55f, 0.16f), new Color(0.93f, 0.74f, 0.28f), new Color(0.99f, 0.91f, 0.55f));
            _tiredTexture = NewGradient(new Color(0.34f, 0.17f, 0.19f), new Color(0.42f, 0.27f, 0.28f), new Color(0.50f, 0.40f, 0.39f));
        }

        // One "art pixel", so the bar looks as chunky as the game's pixel art.
        var px = Math.Max(1, (int)Math.Round(Screen.height / 360f));
        var width = (float)Math.Round(Screen.width * Plugin.BarWidth.Value / 100f / px) * px;
        var height = 9f * px;
        var x = (float)Math.Round((Screen.width - width) / 2f);
        var y = (float)Math.Round(Screen.height * (1f - Plugin.BarBottomOffset.Value / 100f) - height);

        // Dark outline with cut corners, bronze rim, dark trough, then the fill.
        Block(x + px, y, width - 2 * px, height, Dark);
        Block(x, y + px, width, height - 2 * px, Dark);
        Block(x + px, y + px, width - 2 * px, height - 2 * px, Bronze);
        Block(x + 2 * px, y + 2 * px, width - 4 * px, height - 4 * px, Trough);
        _fillX = x + 2 * px; _fillY = y + 2 * px; _fillWidth = width - 4 * px; _fillHeight = height - 4 * px;
        _fill = Block(_fillX, _fillY, _fillWidth, _fillHeight, Color.white);

        var font = Math.Max(10, (int)(Screen.height * 0.02f));
        var row = font * 1.5f;
        _weaponText = Label(x, y - row - px, width / 2f, row, font, TextAnchor.MiddleLeft);
        _mountText = Label(x + width / 2f, y - row - px, width / 2f, row, font, TextAnchor.MiddleRight);
        _barText = Label(x, y, width, height, Math.Max(9, (int)(height * 0.75f)), TextAnchor.MiddleCenter);
    }

    [HideFromIl2Cpp]
    private void SetFill(Texture2D texture, float amount)
    {
        if (_fill.texture != texture) _fill.texture = texture;
        // Reveal the gradient from the left instead of squeezing it.
        _fill.uvRect = new Rect(0f, 0f, amount, 1f);
        Ui.Place(_fill.gameObject, _fillX, _fillY, (float)Math.Round(_fillWidth * amount), _fillHeight);
    }

    [HideFromIl2Cpp]
    private RawImage Block(float x, float y, float width, float height, Color color)
    {
        var go = Ui.NewObject("Block", _canvas.transform);
        var image = go.AddComponent<RawImage>();
        image.color = color;
        image.raycastTarget = false;
        Ui.Place(go, x, y, width, height);
        return image;
    }

    [HideFromIl2Cpp]
    private Text Label(float x, float y, float width, float height, int size, TextAnchor anchor)
    {
        var text = Ui.NewText(_canvas.transform, anchor);
        text.fontSize = size;
        Ui.Place(text.gameObject, x, y, width, height);
        return text;
    }

    [HideFromIl2Cpp]
    private static void SetText(Text text, string value, Color color)
    {
        if (text.text != value) text.text = value;
        if (text.color != color) text.color = color;
    }

    // Red, gold, green. Also used for the health of portals.
    [HideFromIl2Cpp]
    internal static Texture2D NewStaminaGradient() =>
        NewGradient(new Color(0.72f, 0.17f, 0.13f), new Color(0.88f, 0.62f, 0.20f), new Color(0.42f, 0.62f, 0.27f));

    // Stepped left-to-right gradient with a light top row and a shaded bottom row.
    [HideFromIl2Cpp]
    private static Texture2D NewGradient(Color left, Color middle, Color right)
    {
        var texture = new Texture2D(GradientSteps, 5, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        texture.filterMode = FilterMode.Point;
        texture.wrapMode = TextureWrapMode.Clamp;
        for (var x = 0; x < GradientSteps; x++)
        {
            var t = x / (float)(GradientSteps - 1);
            var c = t < 0.5f ? Mix(left, middle, t * 2f) : Mix(middle, right, t * 2f - 1f);
            for (var y = 0; y < 5; y++)
                texture.SetPixel(x, y, y == 4 ? Mix(c, Color.white, 0.3f) : y == 0 ? Mix(c, Color.black, 0.3f) : c);
        }
        texture.Apply();
        return texture;
    }

    [HideFromIl2Cpp]
    private static Color Mix(Color a, Color b, float t) =>
        new(a.r + (b.r - a.r) * t, a.g + (b.g - a.g) * t, a.b + (b.b - a.b) * t, 1f);
}
