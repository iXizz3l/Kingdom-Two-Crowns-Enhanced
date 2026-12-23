using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;
using UnityEngine.UI;

namespace WorkerCounter;

// Top left corner, one row each, same size and height as the unit row:
//   red sun     + days until the next red moon
//   snowman     + days until winter; during winter a golden sun + days of winter left
//
// How the game works: every island has a fixed calendar (LandData: years > seasons > cycles of regular, boss and
// recovery days) indexed by the days in the current reign. A red moon starts when a boss wave spawns, and boss waves
// are scheduled for the evening of every bossDay. That day already has the red sun.
public class Calendar : MonoBehaviour
{
    private const int SearchDays = 400;
    private static readonly Color SunRed = new(0.90f, 0.20f, 0.13f, 1f);
    private static readonly Color SunGold = new(1.00f, 0.80f, 0.25f, 1f);
    private static readonly Color IceBlue = new(0.60f, 0.85f, 1.00f, 1f);

    private sealed class Picture { public Texture2D Texture; public Rect Area; public float Width, Height; }
    private sealed class Row { public RawImage Icon; public Text Text; }

    private GameObject _canvas;
    private Row _moonRow, _winterRow;
    private Picture _sun, _snowman;
    private float _nextRefresh, _nextSunSearch;
    private int _world = int.MinValue;
    private IntPtr _land;
    private int _day = -1;
    private int _moonDays = -1;
    private int _winterDays = -1; // until winter, or left of winter
    private bool _isWinter;
    private readonly HashSet<string> _loggedErrors = new();

    public Calendar(IntPtr ptr) : base(ptr) { }

    private void Update()
    {
        if (Time.unscaledTime < _nextRefresh) return;
        _nextRefresh = Time.unscaledTime + 0.25f;
        var show = false;
        try { show = CounterOverlay.Visible && (Plugin.ShowRedMoon.Value || Plugin.ShowWinter.Value) && Refresh(); }
        catch (Exception e) { if (_loggedErrors.Add(e.Message)) Plugin.Logger.LogError(e); }
        if (_canvas != null && _canvas.activeSelf != show) _canvas.SetActive(show);
    }

    // Same choice as the game's own LandCycleData property, which is not used because it caches a value.
    [HideFromIl2Cpp]
    internal static CycleData.LandData Land(Director director)
    {
        var config = director._currentLevelConfig;
        if (config == null) return null;
        return director._usingAlternateLandData && config.alternateLandCycleData != null ? config.alternateLandCycleData : config.landCycleData;
    }

    [HideFromIl2Cpp]
    private bool Refresh()
    {
        if (!CounterOverlay.TryGetKingdom(out _)) return false;
        var managers = Managers._Inst;
        var director = managers.director;
        if (director == null) return false;

        var land = Land(director);
        if (land == null) return false;

        var day = director.TotalDaysInReign;
        if (day != _day || land.Pointer != _land)
        {
            var newLand = land.Pointer != _land;
            _day = day;
            _land = land.Pointer;
            _moonDays = DaysUntil(i => land.GetDayTypeForDay(day + i) == Day.DayType.bossDay);
            _isWinter = IsWinter(land, day);
            _winterDays = DaysUntil(i => IsWinter(land, day + i) != _isWinter);
            Plugin.Logger.LogInfo($"Day {day} on {land.name}: red moon in {_moonDays}, " +
                (_isWinter ? $"winter, {_winterDays} days left" : $"winter in {_winterDays}") + $", game's own season: {director._currentSeason}");
            if (newLand) LogCalendar(land, day);
        }

        Build();
        FindPictures();

        // The attack goes on after midnight, when the calendar is already one day further.
        var enemies = managers.enemies;
        var moonNow = _moonDays == 0 || (enemies != null && enemies.isRedMoon);
        var showMoon = Plugin.ShowRedMoon.Value && (moonNow || _moonDays > 0); // some islands have no red moons
        var showWinter = Plugin.ShowWinter.Value && _winterDays > 0;           // or no winter

        var top = Ui.RowTop;
        Draw(_moonRow, showMoon, _sun, SunRed, moonNow ? "today" : _moonDays.ToString(), ref top);
        if (_isWinter) Draw(_winterRow, showWinter, _sun, SunGold, _winterDays.ToString(), ref top);
        else if (_snowman != null) Draw(_winterRow, showWinter, _snowman, Color.white, _winterDays.ToString(), ref top);
        else Draw(_winterRow, showWinter, _sun, IceBlue, _winterDays.ToString(), ref top);
        return showMoon || showWinter;
    }

    [HideFromIl2Cpp]
    private static int DaysUntil(Func<int, bool> match)
    {
        for (var i = 0; i <= SearchDays; i++) if (match(i)) return i;
        return -1;
    }

    [HideFromIl2Cpp]
    private static bool IsWinter(CycleData.LandData land, int day)
    {
        var season = land.GetSeasonForDay(day);
        return season != null && season.season == Season.Winter;
    }

    [HideFromIl2Cpp]
    private static void LogCalendar(CycleData.LandData land, int today)
    {
        var from = Math.Max(1, today - 40);
        var days = Enumerable.Range(from, today + 150 - from).ToList();
        Plugin.Logger.LogInfo($"{land.name}: red moon days {string.Join(", ", days.Where(d => land.GetDayTypeForDay(d) == Day.DayType.bossDay))}");
        Plugin.Logger.LogInfo($"{land.name}: winter days {string.Join(", ", days.Where(d => IsWinter(land, d)))}");
    }

    // ---- drawing ----

    [HideFromIl2Cpp]
    private void Build()
    {
        if (_canvas != null) return;
        _canvas = Ui.NewCanvas("CalendarCanvas");
        _moonRow = NewRow();
        _winterRow = NewRow();
    }

    [HideFromIl2Cpp]
    private Row NewRow()
    {
        var row = new Row { Icon = Ui.NewObject("Icon", _canvas.transform).AddComponent<RawImage>(), Text = Ui.NewText(_canvas.transform, TextAnchor.MiddleLeft) };
        row.Icon.raycastTarget = false;
        return row;
    }

    // The sun in the sky of the current world (a white disc the game tints) and the game's snowman.
    [HideFromIl2Cpp]
    private void FindPictures()
    {
        var biomes = BiomeHolder.inst;
        var world = biomes == null ? -1 : biomes.BiomeIndex;
        if (world != _world) { _world = world; _sun = _snowman = null; _nextSunSearch = 0f; FindSnowman(); }
        if (_snowman != null && _snowman.Texture == null) _snowman = null; // unloaded by the game
        if ((_sun != null && _sun.Texture != null) || Time.unscaledTime < _nextSunSearch) return;
        _sun = null;
        _nextSunSearch = Time.unscaledTime + 5f;

        foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppType.Of<CelestialBody>()))
        {
            var body = o == null ? null : o.TryCast<CelestialBody>();
            if (body == null || body.celestialBodyType != CelestialBody.CelestialBodyType.Sun) continue;
            _sun = ToPicture(body._renderer == null ? null : body._renderer.sprite);
            if (_sun != null) return;
        }
        if (_loggedErrors.Add("no sun " + world)) Plugin.Logger.LogWarning($"No sun sprite found yet for world {world}");
    }

    [HideFromIl2Cpp]
    private void FindSnowman() // looks through all loaded sprites, so only once per world
    {
        foreach (var o in Resources.FindObjectsOfTypeAll(Il2CppType.Of<Sprite>()))
            if (o != null && o.name == "snowman" && (_snowman = ToPicture(o.TryCast<Sprite>())) != null) break;
        Plugin.Logger.LogInfo($"Snowman sprite found: {_snowman != null}");
    }

    [HideFromIl2Cpp]
    private static Picture ToPicture(Sprite sprite) =>
        Ui.TryGetSpriteArea(sprite, out var texture, out var area, out var w, out var h) ? new Picture { Texture = texture, Area = area, Width = w, Height = h } : null;

    [HideFromIl2Cpp]
    private static void Draw(Row row, bool show, Picture picture, Color color, string value, ref float top)
    {
        var hasIcon = show && picture != null; // without a texture it would be a plain square
        if (row.Icon.enabled != hasIcon) row.Icon.enabled = hasIcon;
        if (row.Text.enabled != show) row.Text.enabled = show;
        if (!show) return;

        float size = Ui.RowSize, left = Ui.RowTop;
        if (hasIcon)
        {
            var scale = size / Math.Max(picture.Width, picture.Height);
            float width = picture.Width * scale, height = picture.Height * scale;
            row.Icon.texture = picture.Texture;
            row.Icon.uvRect = picture.Area;
            row.Icon.color = color;
            Ui.Place(row.Icon.gameObject, left + (size - width) / 2f, top + (size - height) / 2f, width, height);
        }
        if (row.Text.text != value) row.Text.text = value;
        row.Text.fontSize = Ui.RowFontSize;
        Ui.Place(row.Text.gameObject, left + size * 1.15f, top, size * 3f, size); // numbers of all rows line up
        top += size * 1.15f;
    }
}
