using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Attributes;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;

namespace WorkerCounter;

// Read-only towards the game: reads unit lists, sprites etc. and draws on its own canvas. No calls into save/load code.
// The exceptions are UnlimitedGold.cs, TimeSkip.cs and GreedStrength.cs, which can be switched off.
[BepInPlugin(Guid, "Worker Counter", "1.12.3")]
public class Plugin : BasePlugin
{
    internal const string Guid = "local.ktc.workercounter";
    internal static ManualLogSource Logger;
    private static ConfigFile _config;
    internal static ConfigEntry<KeyCode> ToggleKey;
    internal static ConfigEntry<bool> ShowBeggars;
    internal static ConfigEntry<float> IconSize;
    internal static ConfigEntry<float> TopOffset;
    internal static ConfigEntry<bool> ShowStaminaBar;
    internal static ConfigEntry<bool> ShowRedMoon;
    internal static ConfigEntry<bool> ShowWinter;
    internal static ConfigEntry<bool> ShowPortalHealth;
    internal static ConfigEntry<bool> ShowUnits;
    internal static ConfigEntry<int> BagLimit;
    internal static ConfigEntry<int> TakeAlong;
    internal static ConfigEntry<bool> ShowCoins;
    internal static ConfigEntry<bool> SkipTime;
    internal static ConfigEntry<KeyCode> SkipKey;
    internal static ConfigEntry<int> GreedPeakDay, GreedFallBackDay, GreedPressedOn, GreedSizedFor;
    internal static ConfigEntry<bool> GreedCycle;
    internal static ConfigEntry<string> GreedCampaign;
    internal static ConfigEntry<float> BarWidth;
    internal static ConfigEntry<float> BarBottomOffset;

    public override void Load()
    {
        Logger = Log;
        _config = Config;
        ShowUnits = Config.Bind("Units", "Show", true, "Show the number of units of every kind at the top.");
        ToggleKey = Config.Bind("General", "ToggleKey", KeyCode.F8, "Key that shows/hides everything this mod displays.");
        ShowBeggars = Config.Bind("General", "ShowBeggars", false, "Also count beggars (not recruited yet).");
        IconSize = Config.Bind("Display", "IconSize", 4.5f, "Icon height in percent of the screen height.");
        TopOffset = Config.Bind("Display", "TopOffset", 1f, "Distance from the top edge in percent of the screen height.");
        ShowStaminaBar = Config.Bind("StaminaBar", "Show", true, "Show the mount stamina bar with weapon and mount cooldowns.");
        BarWidth = Config.Bind("StaminaBar", "Width", 25f, "Bar width in percent of the screen width.");
        BarBottomOffset = Config.Bind("StaminaBar", "BottomOffset", 3f, "Distance from the bottom edge in percent of the screen height.");
        ShowRedMoon = Config.Bind("RedMoon", "Show", true, "Show the days until the next red moon.");
        ShowWinter = Config.Bind("Winter", "Show", true, "Show the days until winter, and during winter the days left.");
        ShowPortalHealth = Config.Bind("PortalHealth", "Show", true, "Show a small health bar above Greed portals.");
        ShowCoins = Config.Bind("Coins", "Show", true, "Show the number of coins next to the coin bag.");
        BagLimit = Config.Bind("Gold", "LimitInBags", 3, "Most coins while on an island, in full bags (1 to 10). 1 = the normal game. More than 1 changes the game, and the game saves the extra coins. Off in online games.");
        TakeAlong = Config.Bind("Gold", "TakeAlong", 0, "Most coins to take along when sailing; the rest is gone. 0 = one normal full bag.");
        SkipTime = Config.Bind("Time", "Skip", true, "Tap the skip key four times quickly to skip to the next midnight; every further tap adds a day. Only on islands where the Greed is defeated. This changes the time of day in the game. Off in online games.");
        SkipKey = Config.Bind("Time", "SkipKey", KeyCode.T, "Key for the time skip. Do not use keys of the game: A D S W H K J G U Y, arrows, Shift, Tab, Space, Enter.");
        GreedCycle = Config.Bind("Greed", "Cycle", true, "Attacks grow until the peak day, then fall back to an earlier day and grow again, over and over. false = the normal game. Off in online games.");
        GreedPeakDay = Config.Bind("Greed", "PeakDay", 128, "On this day attacks fall back to the size of FallBackDay.");
        GreedFallBackDay = Config.Bind("Greed", "FallBackDay", 64, "Attacks fall back to the size of this day. Must be lower than PeakDay.");
        GreedCampaign = Config.Bind("Greed", "ResetCampaign", "", "Set by the button Reset now: the campaign in which it was pressed.");
        GreedPressedOn = Config.Bind("Greed", "ResetPressedOnDay", 0, "Set by the button.");
        GreedSizedFor = Config.Bind("Greed", "ResetSizedForDay", 0, "Set by the button.");
        AddComponent<CounterOverlay>();
        AddComponent<SettingsPanel>();
        AddComponent<WorkerCounter.UnlimitedGold>();
        WorkerCounter.UnlimitedGold.Patch();
        GreedStrength.Patch();
        AddComponent<Calendar>();
        AddComponent<TimeSkip>();
        AddComponent<CoinCounter>();
        AddComponent<StatusBar>();
        AddComponent<PortalHealth>();
        Log.LogInfo("Worker Counter loaded");
    }

    // Coins in a full bag of this kind, measured the first time it overflows.
    internal static ConfigEntry<int> FullBag(string bag) =>
        _config.Bind("Gold", "FullBag_" + bag, 0, "Coins in a full bag of this kind. 0 = measured when the bag overflows.");
}

public class CounterOverlay : MonoBehaviour
{
    // Display order by the game's own unit tags. Unknown (new DLC) units are appended automatically.
    private static readonly string[] Order =
    {
        "Peasant", "Worker", "Archer", "Farmer", "Pikeman", "Squire", "Knight", "Ninja",
        "Berserker", "BerserkerLeader", "JavelinThrower", "StableKeeper", "Fisher", "Beggar",
    };

    // Characters that are not workers.
    private static readonly HashSet<string> Ignored = new()
        { "Untagged", "Player", "Merchant", "Banker", "Baker", "Persephone", "Ghost", "HermesShade", "Dog", "Cat", "Enemy", "Troll" };

    private const float RefreshSeconds = 0.5f;

    // One icon + number on our own canvas.
    private sealed class Cell
    {
        public GameObject Root;
        public RawImage Icon;
        public Text Number;
        public Material Material;
        public float PixelWidth, PixelHeight; // 0 until a sprite was found
    }

    private readonly Dictionary<string, List<GameObject>> _units = new();
    private readonly Dictionary<string, Cell> _cells = new();
    private readonly Dictionary<string, Cell> _crewCells = new();     // second row: units the boats still lack, by unit class
    private readonly Dictionary<string, string> _tagOfType = new();   // unit class (e.g. "Knight") -> tag with its icon
    private Text _crewLabel;
    private string _crewLogged = "";
    private static readonly Color MissingColor = new(1f, 0.55f, 0.35f, 1f);
    private static readonly Color FullColor = new(0.55f, 0.95f, 0.5f, 1f);
    private static readonly Color UnavailableColor = new(0.6f, 0.6f, 0.6f, 1f);
    private static readonly Color CoinGold = new(1.00f, 0.80f, 0.32f, 1f); // same as the coin counter
    private const string CoinsType = "Coins"; // the gold entry in the boat row; no unit class has this name
    private readonly HashSet<IntPtr> _seen = new();
    private readonly HashSet<string> _loggedErrors = new();
    private GameObject _canvas;
    private Shader _shader;
    internal static bool Visible = true;
    private bool _loggedCount;
    private float _nextRefresh;
    private int _tick;
    private int _world = int.MinValue;

    public CounterOverlay(IntPtr ptr) : base(ptr) { }

    private void Update()
    {
        if (Time.unscaledTime < _nextRefresh) return;
        _nextRefresh = Time.unscaledTime + RefreshSeconds;
        var show = false;
        try { show = Visible && Plugin.ShowUnits.Value && Refresh(); }
        catch (Exception e) { LogOnce(e); }
        if (_canvas != null && _canvas.activeSelf != show) _canvas.SetActive(show);
    }

    private void OnGUI() // only used for the key press; works with both Unity input systems
    {
        var e = Event.current;
        if (SettingsPanel.WaitingForKey || SettingsPanel.KeyFrame == Time.frameCount || e.type != EventType.KeyDown || e.keyCode != Plugin.ToggleKey.Value) return;
        Visible = !Visible;
        _nextRefresh = 0f;
    }

    // The loaded island, or false while loading, in the main menu, etc.
    [HideFromIl2Cpp]
    internal static bool TryGetKingdom(out Kingdom kingdom)
    {
        kingdom = null;
        var managers = Managers._Inst;
        if (managers == null) return false;
        var game = managers.game;
        kingdom = managers.kingdom;
        if (game == null || kingdom == null) return false;
        var state = game.state;
        return state == Game.State.Playing || state == Game.State.Menu || state == Game.State.NetworkClientPlaying;
    }

    // Player one, or in an online game the player controlled on this PC.
    [HideFromIl2Cpp]
    internal static Player LocalPlayer(Kingdom kingdom)
    {
        var one = kingdom.playerOne;
        var two = kingdom.playerTwo;
        return one != null && one.hasLocalAuthority ? one : two != null && two.hasLocalAuthority ? two : one;
    }

    [HideFromIl2Cpp]
    private bool Refresh()
    {
        if (!TryGetKingdom(out var kingdom)) return false;

        // Another world (DLC) has other sprites: collect the icons again.
        var biomes = BiomeHolder.inst;
        var world = biomes == null ? -1 : biomes.BiomeIndex;
        if (world != _world) { _world = world; _loggedCount = false; ClearCells(); }

        CollectUnits(kingdom);
        _tick++;
        BuildCanvas();

        // Upgraded variants (e.g. WorkerPapyrus) right after their base unit; other unknown units at the end.
        var tags = _units.Keys.Where(t => t != "Beggar" || Plugin.ShowBeggars.Value)
            .OrderBy(t => Rank(BaseTag(t))).ThenBy(t => t == BaseTag(t) ? 0 : 1).ThenBy(t => t, StringComparer.Ordinal).ToList();

        foreach (var tag in tags)
        {
            if (!_cells.TryGetValue(tag, out var cell)) _cells[tag] = cell = NewCell();
            var list = _units[tag];
            // Look at one unit per type and refresh: cheap, and finds a calm standing pose over time.
            try { SampleSprite(cell, list[_tick % list.Count]); }
            catch (Exception e) { LogOnce(e); }
            cell.Number.text = list.Count.ToString();
        }
        Layout(tags);
        try { ShowCrew(kingdom); }
        catch (Exception e) { LogOnce(e); HideCrew(); }

        if (!_loggedCount && tags.Count > 0)
        {
            _loggedCount = true;
            Plugin.Logger.LogInfo($"First count, world {world}: " + string.Join(", ", tags.Select(t => $"{t}={_units[t].Count}{(_cells[t].PixelWidth > 0 ? "" : " (no icon yet)")}")) +
                $" | game's own lists: archers={kingdom._archers?.Count} workers={kingdom._workers?.Count} farmers={kingdom._farmers?.Count}" +
                $" knights+squires={kingdom._knights?.Count} pikemen={kingdom._pikemen?.Count} | recolor shader found={_shader != null}");
        }
        return tags.Count > 0;
    }

    [HideFromIl2Cpp]
    private void CollectUnits(Kingdom kingdom)
    {
        _units.Clear();
        _seen.Clear();
        var characters = kingdom._characters;
        if (characters != null && characters.Count > 0)
        {
            var copy = new Il2CppReferenceArray<Character>(characters.Count);
            characters.CopyTo(copy);
            foreach (var c in copy) AddUnit(c);
        }
        // Units with their own lists; _seen prevents counting anybody twice.
        var berserkers = kingdom._berserkers;
        if (berserkers != null) for (var i = 0; i < berserkers.Count; i++) AddUnit(berserkers[i]);
        var keepers = kingdom._stableKeepers;
        if (keepers != null) for (var i = 0; i < keepers.Count; i++) AddUnit(keepers[i]);
    }

    [HideFromIl2Cpp]
    private void AddUnit(Component unit)
    {
        if (unit == null) return; // also true for destroyed Unity objects
        var go = unit.gameObject;
        if (!_seen.Add(go.Pointer)) return;
        var tag = go.tag;
        if (Ignored.Contains(tag) || tag.StartsWith("Hermit", StringComparison.Ordinal)) return;
        if (!_units.TryGetValue(tag, out var list)) _units[tag] = list = new List<GameObject>();
        list.Add(go);
    }

    // Reads the unit's current sprite. A standing pose is narrow and tall, so only better poses replace the icon.
    [HideFromIl2Cpp]
    private void SampleSprite(Cell cell, GameObject unit)
    {
        var renderer = unit.GetComponentInChildren(Il2CppType.Of<SpriteRenderer>(), false)?.TryCast<SpriteRenderer>();
        if (renderer == null || !renderer.enabled) return;
        if (!Ui.TryGetSpriteArea(renderer.sprite, out var texture, out var area, out var w, out var h)) return;

        var first = cell.PixelWidth <= 0f || cell.Icon.texture == null;
        var better = h > cell.PixelHeight * 1.1f || (w < cell.PixelWidth - 0.5f && h >= cell.PixelHeight * 0.9f);
        if (!first && !better) return;

        cell.PixelWidth = w;
        cell.PixelHeight = h;
        cell.Icon.texture = texture;
        cell.Icon.uvRect = area;

        // Same skin/outfit colours as the unit, on our own material with the game's unlit UI recolor shader.
        var source = renderer.sharedMaterial;
        if (_shader == null || source == null) return;
        if (cell.Material == null) cell.Material = new Material(_shader) { hideFlags = HideFlags.HideAndDontSave };
        foreach (var name in new[] { "_RecolorA", "_RecolorB" })
            if (source.HasProperty(name) && cell.Material.HasProperty(name))
                cell.Material.SetColor(name, source.GetColor(name));
        cell.Icon.material = cell.Material;
    }

    [HideFromIl2Cpp]
    private void BuildCanvas()
    {
        if (_canvas != null) return;
        ClearCells();
        _canvas = Ui.NewCanvas("WorkerCounterCanvas");
        _shader = Shader.Find("Custom/UI/Recolor");
    }

    [HideFromIl2Cpp]
    private Cell NewCell()
    {
        var cell = new Cell { Root = Ui.NewObject("Unit", _canvas.transform) };
        cell.Icon = Ui.NewObject("Icon", cell.Root.transform).AddComponent<RawImage>();
        cell.Icon.raycastTarget = false;
        cell.Number = Ui.NewText(cell.Root.transform, TextAnchor.MiddleLeft);
        return cell;
    }

    // Centered row at the top of the screen. All positions are measured from the top left corner.
    [HideFromIl2Cpp]
    private void Layout(List<string> tags)
    {
        var size = Ui.RowSize;
        var top = Ui.RowTop;
        var fontSize = Ui.RowFontSize;
        float gap = size * 0.15f, spacing = size * 0.6f, total = -spacing;

        var row = new List<(Cell Cell, float Icon, float Height, float Number, float Before)>();
        foreach (var (tag, cell) in _cells)
        {
            var show = tags.Contains(tag) && cell.PixelWidth > 0f; // never show a number without its icon
            if (cell.Root.activeSelf != show) cell.Root.SetActive(show);
        }
        // A unit and its upgrades (same BaseTag) stand close together; groups are further apart.
        string lastBase = null;
        total = 0f;
        foreach (var tag in tags)
        {
            var cell = _cells[tag];
            if (cell.PixelWidth <= 0f) continue;
            var scale = Math.Min(size / cell.PixelHeight, size * 1.6f / cell.PixelWidth);
            cell.Number.fontSize = fontSize;
            var group = BaseTag(tag);
            var before = row.Count == 0 ? 0f : group == lastBase ? spacing * 0.3f : spacing;
            lastBase = group;
            var item = (cell, cell.PixelWidth * scale, cell.PixelHeight * scale, cell.Number.preferredWidth, before);
            row.Add(item);
            total += before + item.Item2 + gap + item.Item4;
        }

        var x = (Screen.width - total) / 2f;
        foreach (var (cell, icon, height, number, before) in row)
        {
            x += before;
            Ui.Place(cell.Root, x, top, icon + gap + number, size);
            Ui.Place(cell.Icon.gameObject, 0f, size - height, icon, height); // feet on one line
            Ui.Place(cell.Number.gameObject, icon + gap, 0f, number, size);
            x += icon + gap + number;
        }
    }

    [HideFromIl2Cpp]
    private void ClearCells()
    {
        foreach (var cell in _cells.Values.Concat(_crewCells.Values))
        {
            if (cell.Root != null) UnityEngine.Object.Destroy(cell.Root);
            if (cell.Material != null) UnityEngine.Object.Destroy(cell.Material);
        }
        _cells.Clear();
        _crewCells.Clear();
        _tagOfType.Clear();
        if (_crewLabel != null) UnityEngine.Object.Destroy(_crewLabel.gameObject);
        _crewLabel = null;
    }

    // ---- second row: what the boats still lack, while the local player stands at the sailing point ----

    [HideFromIl2Cpp]
    private void ShowCrew(Kingdom kingdom)
    {
        var all = new List<GameObject>();
        foreach (var list in _units.Values) all.AddRange(list);
        var needs = BoatCrew.Check(kingdom, all, out bool summoned);
        if (needs == null) { HideCrew(); return; }
        LearnTypes();

        // The whole crew, in the same order as the top row: "have/seats" per unit class (green when complete, orange
        // when units are missing, grey for seats the island has no unit for at all), then the gold.
        var shown = needs.OrderBy(n => Rank(n.Type)).ToList();

        // Gold: the player at the sailing point should bring the most coins that come along (a full bag, or the
        // take-along setting) plus the sailing price, which is paid before the boat leaves.
        var sailor = SailingPlayer(kingdom);
        var price = BoatCrew.SailPrice(kingdom);
        var (coins, wanted) = UnlimitedGold.SailingGold(sailor, price);
        if (wanted > 0) shown.Add(new BoatCrew.Need { Type = CoinsType, Places = wanted, Coming = coins, OnIsland = 1 });
        var missing = shown.Where(n => n.Missing > 0).ToList();

        var line = $"Boat crew {(summoned ? "after" : "before")} the bell: " + string.Join(", ", needs.OrderBy(n => Rank(n.Type)).Select(n => $"{n.Type} {n.Coming}/{n.Places}{(n.Unavailable ? " (none on the island)" : "")}"))
            + (wanted > 0 ? $", coins {coins}/{wanted} (sailing costs {price})" : ", coins: bag not measured yet");
        if (line != _crewLogged) { _crewLogged = line; Plugin.Logger.LogInfo(line); }

        if (_crewLabel == null) _crewLabel = Ui.NewText(_canvas.transform, TextAnchor.MiddleLeft);
        _crewLabel.fontSize = (int)(Ui.RowFontSize * 0.85f);
        _crewLabel.text = missing.Count == 0 ? "Boat full" : "Boat needs";
        _crewLabel.color = missing.Count == 0 ? FullColor : MissingColor;
        _crewLabel.gameObject.SetActive(true);

        foreach (var (type, cell) in _crewCells) if (shown.All(n => n.Type != type)) cell.Root.SetActive(false);

        // One centered line under the unit row: label, then icon and "have/seats" for every unit class.
        var size = Ui.RowSize * 0.8f;
        var top = Ui.RowTop + Ui.RowSize * 1.15f;
        float gap = size * 0.15f, spacing = size * 0.6f;
        var row = new List<(float Width, Action<float> Place)>();
        var label = _crewLabel;
        var labelWidth = label.preferredWidth;
        row.Add((labelWidth, x => Ui.Place(label.gameObject, x, top, labelWidth, size)));
        foreach (var need in shown)
        {
            var cell = CrewCell(need.Type);
            var hasIcon = cell.PixelWidth > 0f;
            cell.Number.fontSize = label.fontSize;
            cell.Number.color = need.Unavailable ? UnavailableColor : need.Missing > 0 ? MissingColor : need.Type == CoinsType ? CoinGold : FullColor;
            cell.Number.text = (hasIcon ? "" : need.Type + " ") + need.Coming + "/" + need.Places;
            var scale = hasIcon ? Math.Min(size / cell.PixelHeight, size * 1.6f / cell.PixelWidth) : 0f;
            float icon = cell.PixelWidth * scale, height = cell.PixelHeight * scale, number = cell.Number.preferredWidth;
            var width = (hasIcon ? icon + gap : 0f) + number;
            cell.Icon.gameObject.SetActive(hasIcon);
            cell.Root.SetActive(true);
            row.Add((width, x =>
            {
                Ui.Place(cell.Root, x, top, width, size);
                if (hasIcon) Ui.Place(cell.Icon.gameObject, 0f, size - height, icon, height); // feet on one line
                Ui.Place(cell.Number.gameObject, hasIcon ? icon + gap : 0f, 0f, number, size);
            }));
        }
        var left = (Screen.width - (row.Sum(r => r.Width) + spacing * (row.Count - 1))) / 2f;
        foreach (var (width, place) in row)
        {
            place(left);
            left += width + spacing;
        }
    }

    // The local player who has the sailing point selected (player one first).
    [HideFromIl2Cpp]
    private static Player SailingPlayer(Kingdom kingdom)
    {
        var sail = kingdom.boatSailPosition;
        if (sail == null && kingdom.boat != null) sail = kingdom.boat.sailPosition;
        var one = kingdom.playerOne;
        var two = kingdom.playerTwo;
        if (sail != null && two != null && two.hasLocalAuthority && sail.selectedByP2 && !(one != null && one.hasLocalAuthority && sail.selectedByP1)) return two;
        return one != null && one.hasLocalAuthority ? one : LocalPlayer(kingdom);
    }

    [HideFromIl2Cpp]
    private void HideCrew()
    {
        if (_crewLabel != null) _crewLabel.gameObject.SetActive(false);
        foreach (var cell in _crewCells.Values) if (cell.Root != null) cell.Root.SetActive(false);
    }

    // Unit class -> the tag of the units of that class, so the row can borrow their icon.
    [HideFromIl2Cpp]
    private void LearnTypes()
    {
        foreach (var (tag, list) in _units)
        {
            if (list.Count == 0 || _tagOfType.ContainsValue(tag)) continue;
            var embarkee = list[0].GetComponent(Il2CppType.Of<Embarkee>())?.TryCast<Embarkee>();
            var type = embarkee == null ? null : embarkee.UnitType;
            if (type == null) continue;
            var name = type.Name;
            // Several tags share a class (squire and knight): keep the one with more units.
            if (!_tagOfType.TryGetValue(name, out var known) || !_units.TryGetValue(known, out var other) || other.Count < list.Count) _tagOfType[name] = tag;
        }
    }

    [HideFromIl2Cpp]
    private Cell CrewCell(string type)
    {
        if (!_crewCells.TryGetValue(type, out var cell)) _crewCells[type] = cell = NewCell();
        if (_tagOfType.TryGetValue(type, out var tag) && _cells.TryGetValue(tag, out var source) && source.PixelWidth > 0f)
        { // always the same picture as in the top row
            cell.PixelWidth = source.PixelWidth;
            cell.PixelHeight = source.PixelHeight;
            cell.Icon.texture = source.Icon.texture;
            cell.Icon.uvRect = source.Icon.uvRect;
            cell.Icon.material = source.Icon.material;
        }
        return cell;
    }

    // The unit a tag belongs to: itself if it is in Order, else the longest Order tag it starts with
    // ("WorkerPapyrus" -> "Worker", "FarmerPapyrus" -> "Farmer"), so upgrades sit next to their base unit.
    private static string BaseTag(string tag)
    {
        if (Array.IndexOf(Order, tag) >= 0) return tag;
        string best = null;
        foreach (var o in Order)
            if (tag.StartsWith(o, StringComparison.Ordinal) && (best == null || o.Length > best.Length)) best = o;
        return best ?? tag;
    }

    // Same order as the top row.
    private static int Rank(string type)
    {
        var i = Array.IndexOf(Order, type);
        return i < 0 ? Order.Length : i;
    }

    [HideFromIl2Cpp]
    private void LogOnce(Exception e)
    {
        if (_loggedErrors.Add(e.Message)) Plugin.Logger.LogError(e);
    }
}
