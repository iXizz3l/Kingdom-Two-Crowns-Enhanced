using System;
using System.Collections.Generic;
using System.Globalization;
using BepInEx.Configuration;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace WorkerCounter;

// Settings of this mod, opened with our own button "Mod Settings" in the pause menu, between Options and Save and Quit.
// The button is a copy of the game's Options button without its action. Changes are saved in the mod's own settings file,
// never in the save.
//
// While the window is open an empty object of ours is selected. So the game's buttons do not react to the controller, and
// B does not close the whole menu: the game only closes it when B is sent to one of its own buttons.
//
// The rows are spread over tabs (LB/RB, or left/right on the tab line), so the text can be big. The game's pixel font is
// drawn on a grid of 16, so only multiples of 16 look clean.
public class SettingsPanel : MonoBehaviour
{
    private static readonly Color Gold = new(1.00f, 0.80f, 0.32f, 1f);
    private static readonly Color Dim = new(0.62f, 0.60f, 0.58f, 1f);
    private static readonly Color Plain = new(0.88f, 0.86f, 0.82f, 1f);

    private sealed class Row
    {
        public string Label, Hint = "";
        public Func<string> Value;
        public Func<bool> IsOn;         // null = not a switch
        public bool IsButton;           // controller: only A, never left/right
        public Action<int> Change;      // -1 left half of the value, +1 right half; null = only shows something
        public bool HasArrows => Change != null && IsOn == null && !IsButton;
        public Text LabelText, ValueText, Less, More;
        public Image Box;               // behind the value of a button
        public Rect Area;
    }

    private sealed class Page
    {
        public string Name;
        public Text NameText;
        public Rect Area;
        public readonly List<Row> Rows = new();
    }

    internal static bool WaitingForKey;
    internal static int KeyFrame = -1; // frame in which a new key was chosen; that press must not hide the overlay

    private readonly List<Page> _pages = new();
    private readonly List<Row> _rows = new(); // can be selected now: the tab line, the rows of the open page, the back button
    private Row _tabs, _back;
    private int _page;
    private Text _title, _hint, _keys;
    private Image _tabMark, _lineTop, _lineBottom;
    private readonly HashSet<string> _loggedErrors = new();
    private GameObject _canvas;
    private Image _background;
    private bool _open;
    private Vector2 _mouse, _lastMouse;

    private const int Horizontal = 0, Vertical = 3, Submit = 4, Cancel = 6, PrevTab = 22, NextTab = 23; // the game's Rewired actions
    private const float RepeatDelay = 0.4f, RepeatSeconds = 0.12f;
    private Image _highlight;
    private GameObject _catcher;
    private Button _options, _button; // the game's and ours
    private Text _optionsText, _buttonText;
    private bool _wanted, _closing;   // _closing: closes in the next frame, so the game does not see the same press of B
    private int _openedFrame;
    private bool _controller, _useRow; // _useRow: controller or keyboard was used last, not the mouse
    private int _focusRow;
    private int _held; // direction held: 1 up, 2 down, 3 left, 4 right
    private float _nextRepeat;

    public SettingsPanel(IntPtr ptr) : base(ptr) { }

    private void Update()
    {
        _open = false;
        try { _open = Refresh(); }
        catch (Exception e) { if (_loggedErrors.Add(e.Message)) Plugin.Logger.LogError(e); }
        if (!_open) { WaitingForKey = false; _wanted = false; _closing = false; }
        if (_canvas != null && _canvas.activeSelf != _open) _canvas.SetActive(_open);
    }

    private void OnGUI()
    {
        if (!_open) return;
        var e = Event.current;
        _mouse = e.mousePosition;
        if (WaitingForKey && e.type == EventType.KeyDown && e.keyCode != KeyCode.None)
        {
            if (e.keyCode != KeyCode.Escape) Plugin.ToggleKey.Value = e.keyCode;
            WaitingForKey = false;
            KeyFrame = Time.frameCount;
            return;
        }
        if (e.type != EventType.MouseDown || e.button != 0) return;
        WaitingForKey = false;
        for (var i = 0; i < _pages.Count; i++)
            if (_pages[i].Area.Contains(_mouse)) { OpenPage(i); return; }
        foreach (var row in _rows)
        {
            if (row == _tabs || row.Change == null || !row.Area.Contains(_mouse)) continue;
            var middle = row.Area.x + row.Area.width * (1f - ValueWidth / 2f);
            if (row.HasArrows && _mouse.x < row.Area.x + row.Area.width * (1f - ValueWidth)) return; // numbers: only the value itself
            row.Change(_mouse.x < middle ? -1 : 1);
            return;
        }
    }

    [HideFromIl2Cpp]
    private bool Refresh()
    {
        var menu = Menu._Inst;
        if (menu == null || !AddButton(menu) || !_wanted) return false;
        if (!_button.gameObject.activeInHierarchy || !menu.atTopLevel) return false; // menu closed, or another panel opened
        if (_canvas == null) Build(menu);
        if (_closing)
        {
            if (menu._eventSystem != null) menu._eventSystem.SetSelectedGameObject(_button.gameObject);
            return false;
        }
        Navigate(menu);
        Layout();
        return true;
    }

    // ---- button in the pause menu ----

    [HideFromIl2Cpp]
    private bool AddButton(Menu menu)
    {
        if (_button == null)
        {
            var below = menu.saveAndQuitButton;
            var list = below == null ? null : below.transform.parent;
            var options = list == null ? null : list.Find("Options");
            _options = options == null ? null : options.gameObject.GetComponent(Il2CppType.Of<Button>())?.TryCast<Button>();
            if (_options == null)
            {
                if (_loggedErrors.Add("no button")) Plugin.Logger.LogWarning("The Options button of the pause menu was not found, no Mod Settings button");
                return false;
            }
            var copy = UnityEngine.Object.Instantiate((UnityEngine.Object)options.gameObject, list, false).Cast<GameObject>();
            copy.name = "Mod Settings";
            copy.transform.SetSiblingIndex(options.GetSiblingIndex() + 1);
            var localized = copy.GetComponentInChildren(Il2CppType.Of<LocalizedText>(), true); // would write "Options" again
            if (localized != null) UnityEngine.Object.Destroy(localized);
            _optionsText = options.gameObject.GetComponentInChildren(Il2CppType.Of<Text>(), true).Cast<Text>();
            _buttonText = copy.GetComponentInChildren(Il2CppType.Of<Text>(), true).Cast<Text>();
            _button = copy.GetComponent(Il2CppType.Of<Button>()).Cast<Button>();
            _button.onClick = new Button.ButtonClickedEvent(); // without the action of the Options button
            _button.onClick.AddListener((Action)Toggle);
            var way = Connect(list);
            Plugin.Logger.LogInfo($"Mod Settings button added, navigation {way}");
        }
        if (_buttonText.text != "Mod Settings") _buttonText.text = "Mod Settings";
        if (_buttonText.font != _optionsText.font) _buttonText.font = _optionsText.font; // depends on the language
        if (_buttonText.fontSize != _optionsText.fontSize) _buttonText.fontSize = _optionsText.fontSize;
        return true;
    }

    // Up and down in the menu: Options <-> Mod Settings <-> the button that followed Options.
    [HideFromIl2Cpp]
    private string Connect(Transform list)
    {
        var up = _options.navigation;
        if (up.mode != UnityEngine.UI.Navigation.Mode.Explicit) return up.mode.ToString(); // Unity finds the neighbours by position
        var own = _button.navigation;
        own.selectOnUp = _options;
        own.selectOnDown = up.selectOnDown;
        _button.navigation = own;
        for (var i = 0; i < list.childCount; i++)
        {
            var other = list.GetChild(i).gameObject.GetComponent(Il2CppType.Of<Button>())?.TryCast<Button>();
            if (other == null || other.Pointer == _button.Pointer) continue;
            var navigation = other.navigation;
            if (navigation.selectOnUp == null || navigation.selectOnUp.Pointer != _options.Pointer) continue;
            navigation.selectOnUp = _button;
            other.navigation = navigation;
        }
        up.selectOnDown = _button;
        _options.navigation = up;
        return "Explicit";
    }

    [HideFromIl2Cpp]
    private void Toggle()
    {
        if (_wanted) { _closing = true; return; }
        _wanted = true;
        _closing = false;
        _openedFrame = Time.frameCount;
        _focusRow = -1;
        _held = 0;
    }

    // ---- controller and keyboard ----

    [HideFromIl2Cpp]
    private void Navigate(Menu menu)
    {
        var events = menu._eventSystem;
        var input = menu._controllingRewired; // the player who opened the menu
        _controller = menu._controllerType == Rewired.ControllerType.Joystick;
        if (_focusRow < 0)
        {
            _focusRow = NextRow(0, 1); // the first row below the tabs
            _useRow = _controller;
            _lastMouse = _mouse;
        }
        if (_mouse != _lastMouse) { _useRow = false; _lastMouse = _mouse; }
        if (events == null || input == null) return;
        if (events.currentSelectedGameObject != _catcher) events.SetSelectedGameObject(_catcher); // the mouse clears it
        if (Time.frameCount <= _openedFrame + 1) return; // the press that opened the window

        if (WaitingForKey && !_controller) return;
        if (input.GetButtonDown(Cancel))
        {
            if (WaitingForKey) WaitingForKey = false; else _closing = true;
            return;
        }
        if (WaitingForKey) return;
        if (input.GetButtonDown(PrevTab)) { _useRow = true; OpenPage(_page - 1); return; }
        if (input.GetButtonDown(NextTab)) { _useRow = true; OpenPage(_page + 1); return; }

        var row = _rows[_focusRow];
        if (input.GetButtonDown(Submit) && Time.frameCount > KeyFrame + 1 && (row.IsButton || row.IsOn != null)) { _useRow = true; row.Change(1); return; }

        float x = input.GetAxis(Horizontal), y = input.GetAxis(Vertical);
        var held = Math.Max(Math.Abs(x), Math.Abs(y)) < 0.5f ? 0 : Math.Abs(y) >= Math.Abs(x) ? (y > 0f ? 1 : 2) : x < 0f ? 3 : 4;
        var first = held != _held;
        _held = held;
        if (held == 0 || !first && Time.unscaledTime < _nextRepeat) return;
        _nextRepeat = Time.unscaledTime + (first ? RepeatDelay : RepeatSeconds);
        _useRow = true;

        if (held <= 2) _focusRow = NextRow(_focusRow, held == 1 ? -1 : 1);
        else if (!row.IsButton && (first || row.IsOn == null)) row.Change(held == 3 ? -1 : 1); // a held switch must not flicker
    }

    [HideFromIl2Cpp]
    private int NextRow(int from, int step)
    {
        for (var i = 1; i <= _rows.Count; i++)
        {
            var row = ((from + step * i) % _rows.Count + _rows.Count) % _rows.Count;
            if (_rows[row].Change != null) return row;
        }
        return from;
    }

    [HideFromIl2Cpp]
    private void OpenPage(int page)
    {
        _page = (page + _pages.Count) % _pages.Count;
        var onTabs = _rows.Count > 0 && _focusRow == 0;
        _rows.Clear();
        _rows.Add(_tabs);
        _rows.AddRange(_pages[_page].Rows);
        _rows.Add(_back);
        foreach (var p in _pages)
            foreach (var row in p.Rows) ShowRow(row, p == _pages[_page]);
        if (_focusRow >= 0) _focusRow = onTabs ? 0 : NextRow(0, 1);
    }

    [HideFromIl2Cpp]
    private static void ShowRow(Row row, bool show)
    {
        row.LabelText.gameObject.SetActive(show);
        row.ValueText.gameObject.SetActive(show);
        if (row.Less != null) row.Less.gameObject.SetActive(show);
        if (row.More != null) row.More.gameObject.SetActive(show);
        if (row.Box != null) row.Box.gameObject.SetActive(show);
    }

    // ---- content ----

    [HideFromIl2Cpp]
    private void Build(Menu menu)
    {
        var window = menu.optionsPanel.transform.Find("Options Panel") ?? menu.optionsPanel.transform; // for frame and font
        _canvas = Ui.NewCanvas("SettingsCanvas");
        var background = window.gameObject.GetComponent(Il2CppType.Of<Image>())?.TryCast<Image>();
        _background = Ui.NewObject("Background", _canvas.transform).AddComponent<Image>();
        _canvas.AddComponent<GraphicRaycaster>(); // clicks on this window must not reach the game's window below it
        if (background != null && background.sprite != null)
        {
            _background.sprite = background.sprite;
            _background.type = background.type;
            _background.color = background.color;
            _background.pixelsPerUnitMultiplier = background.pixelsPerUnitMultiplier;
            // Same frame thickness as the game's window.
            var gameCanvas = window.gameObject.GetComponentInParent(Il2CppType.Of<Canvas>(), true)?.TryCast<Canvas>();
            var own = _canvas.GetComponent(Il2CppType.Of<Canvas>()).Cast<Canvas>();
            if (gameCanvas != null) own.referencePixelsPerUnit = gameCanvas.rootCanvas.referencePixelsPerUnit;
        }
        else _background.color = new Color(0.10f, 0.09f, 0.11f, 0.95f);
        _highlight = NewImage("Highlight", new Color(1f, 0.85f, 0.5f, 0.16f));
        _tabMark = NewImage("Tab", new Color(1f, 0.80f, 0.32f, 1f));
        _lineTop = NewImage("Line", new Color(1f, 0.85f, 0.5f, 0.30f));
        _lineBottom = NewImage("Line", new Color(1f, 0.85f, 0.5f, 0.30f));
        _catcher = Ui.NewObject("Controller", _canvas.transform);
        var font = window.gameObject.GetComponentInChildren(Il2CppType.Of<Text>(), true)?.TryCast<Text>()?.font;

        NewPage("Display");
        Switch("Unit counter", Plugin.ShowUnits, "Shows how many workers, archers, farmers and so on you have on this island.");
        Switch("Count beggars too", Plugin.ShowBeggars, "Adds beggars you have not recruited yet to the unit counter.");
        Switch("Coins next to the bag", Plugin.ShowCoins, "Shows the exact number of coins in your bag.");
        Switch("Days until red moon", Plugin.ShowRedMoon, "Shows how many days are left until the next red moon.");
        Switch("Days until winter", Plugin.ShowWinter, "Shows how many days are left until winter, and in winter until it ends.");
        Switch("Stamina and cooldowns", Plugin.ShowStaminaBar, "Shows the stamina of your mount, and the cooldowns of mount and weapon.");
        Switch("Portal health", Plugin.ShowPortalHealth, "Shows a small health bar above every Greed portal.");
        Add(new Row { Label = "Show / hide key", Value = () => WaitingForKey ? "press a key" : Plugin.ToggleKey.Value.ToString(), IsButton = true, Change = _ => WaitingForKey = true,
            Hint = "The key that shows or hides everything this mod displays." });

        NewPage("Size");
        Number("Icon size", Plugin.IconSize, 0.5f, 2f, 10f, "Size of the icons and numbers at the top of the screen.");
        Number("Distance from top", Plugin.TopOffset, 0.5f, 0f, 20f, "How far the icons are away from the top of the screen.");
        Number("Stamina bar width", Plugin.BarWidth, 5f, 10f, 60f, "Width of the stamina bar.");
        Number("Stamina bar height", Plugin.BarBottomOffset, 1f, 0f, 30f, "How far the stamina bar is away from the bottom of the screen.");

        NewPage("Gameplay");
        Add(new Row { Label = "Coin limit on an island", Value = UnlimitedGold.LimitText, Change = UnlimitedGold.ChangeLimit,
            Hint = "The most coins you can carry on an island. One bag is the normal game." });
        Add(new Row { Label = "Taken when sailing", Value = UnlimitedGold.TakeAlongText, Change = UnlimitedGold.ChangeTakeAlong,
            Hint = "The most coins that come along to the next island. The rest is gone." });
        Switch("Skip days", Plugin.SkipTime, "Tap " + Plugin.SkipKey.Value + " four times quickly to skip a day, each further tap adds one. Only on islands where the Greed is defeated.");

        NewPage("Greed");
        Switch("Greed cycle", Plugin.GreedCycle, "Attacks grow until the peak day, then fall back and grow again. Off is the normal game.");
        Add(new Row { Label = "Greed peak day", Value = () => "day " + GreedStrength.Peak, Change = GreedStrength.ChangePeak,
            Hint = "When attacks reach the strength of this day, they fall back." });
        Add(new Row { Label = "Falls back to", Value = () => "day " + GreedStrength.FallBack, Change = GreedStrength.ChangeFallBack,
            Hint = "Attacks fall back to the strength of this day and grow again from there." });
        Add(new Row { Label = "Attack strength now", Value = GreedStrength.StatusText });
        Add(new Row { Label = "Next fall back", Value = GreedStrength.NextDropText });
        Add(new Row { Label = "Fall back early", Value = () => "RESET NOW", IsOn = () => GreedStrength.CanReset, IsButton = true, Change = _ => GreedStrength.Reset(),
            Hint = "Falls back right now, for example before a big fight. The cycle goes on from there." });

        _tabs = new Row { Label = "", Value = () => "", Change = d => OpenPage(_page + d), Hint = "Left and right open another page." };
        _back = new Row { Label = "", Value = () => "BACK", IsButton = true, Change = _ => _closing = true, Hint = "Back to the menu." };

        _title = NewText(font, TextAnchor.MiddleCenter);
        _title.text = "Mod Settings";
        _title.color = Gold;
        _hint = NewText(font, TextAnchor.MiddleCenter);
        _hint.horizontalOverflow = HorizontalWrapMode.Wrap;
        _hint.color = Plain;
        _keys = NewText(font, TextAnchor.MiddleLeft);
        _keys.color = Dim;
        foreach (var page in _pages)
        {
            page.NameText = NewText(font, TextAnchor.MiddleCenter);
            page.NameText.text = page.Name;
            foreach (var row in page.Rows) MakeTexts(row, font);
        }
        MakeTexts(_back, font);
        OpenPage(0);
    }

    [HideFromIl2Cpp]
    private void MakeTexts(Row row, Font font)
    {
        if (row.IsButton) row.Box = NewImage("Box", new Color(1f, 0.85f, 0.5f, 0.14f));
        row.LabelText = NewText(font, TextAnchor.MiddleLeft);
        row.LabelText.text = row.Label;
        row.ValueText = NewText(font, TextAnchor.MiddleCenter);
        if (!row.HasArrows) return;
        row.Less = NewText(font, TextAnchor.MiddleCenter);
        row.Less.text = "<";
        row.More = NewText(font, TextAnchor.MiddleCenter);
        row.More.text = ">";
    }

    [HideFromIl2Cpp]
    private Image NewImage(string name, Color color)
    {
        var image = Ui.NewObject(name, _canvas.transform).AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    [HideFromIl2Cpp]
    private Text NewText(Font font, TextAnchor anchor)
    {
        var text = Ui.NewText(_canvas.transform, anchor);
        if (font != null) { text.font = font; text.fontStyle = FontStyle.Normal; }
        var outline = text.gameObject.GetComponent(Il2CppType.Of<Outline>())?.TryCast<Outline>();
        if (outline != null) outline.enabled = false; // dark background: the plain letters are sharper
        return text;
    }

    [HideFromIl2Cpp]
    private void NewPage(string name) => _pages.Add(new Page { Name = name });

    [HideFromIl2Cpp]
    private void Add(Row row) => _pages[_pages.Count - 1].Rows.Add(row);

    [HideFromIl2Cpp]
    private void Switch(string label, ConfigEntry<bool> entry, string hint) =>
        Add(new Row { Label = label, Hint = hint, IsOn = () => entry.Value, Value = () => entry.Value ? "ON" : "OFF", Change = _ => entry.Value = !entry.Value });

    [HideFromIl2Cpp]
    private void Number(string label, ConfigEntry<float> entry, float step, float min, float max, string hint) => Add(new Row
    {
        Label = label, Hint = hint, Value = () => entry.Value.ToString("0.#", CultureInfo.InvariantCulture) + " %",
        Change = d => entry.Value = Math.Clamp(entry.Value + d * step, min, max),
    });

    // ---- drawing ----

    private const float ValueWidth = 0.44f;                                   // part of a row taken up by the value
    private const float TitleRows = 1.3f, TabRows = 1.1f, GapRows = 0.2f, HintRows = 1.5f, BackRows = 1.1f; // heights, in rows
    private const int PageRows = 8;                                           // rows of the longest page

    [HideFromIl2Cpp]
    private void Layout()
    {
        // Pixels of the screen per unit of the game's menu.
        var list = _button.transform.parent.Cast<RectTransform>();
        var canvas = list.gameObject.GetComponentInParent(Il2CppType.Of<Canvas>(), true)?.TryCast<Canvas>();
        var root = canvas == null ? null : canvas.rootCanvas;
        var camera = root == null || root.renderMode == RenderMode.ScreenSpaceOverlay ? null : root.worldCamera;
        var scale = (ToScreen(list, camera, new Vector3(100f, 0f, 0f)).x - ToScreen(list, camera, Vector3.zero).x) / 100f;
        if (!(scale > 0.1f && scale < 100f)) scale = Screen.height / 260f;

        float height = Screen.height * 0.92f, width = Math.Min(Screen.height * 1.10f, Screen.width * 0.94f);
        float left = (Screen.width - width) / 2f, top = (Screen.height - height) / 2f;

        // Scaled like the game's window, so that the frame has equally big pixels.
        _background.transform.localScale = new Vector3(scale, scale, 1f);
        Ui.Place(_background.gameObject, left, top, width / scale, height / scale);

        var margin = 12f * scale;
        float x = left + margin, inner = width - 2f * margin;
        var unit = (height - 2f * margin) / (TitleRows + TabRows + PageRows + 2f * GapRows + HintRows + BackRows);
        var grid = Math.Max(1, (int)Math.Round(Math.Min(unit * 0.55f, inner * 0.038f) / 16f));
        if (_title.font.name == "Kingdom") grid++; // the game's thin font has smaller letters than its bold one
        int fontSize = grid * 16, small = Math.Max(1, Math.Max(grid - 1, (int)Math.Ceiling(grid * 0.6f))) * 16;
        var line = Math.Max(2f, Screen.height / 720f);
        var y = top + margin;

        _title.fontSize = fontSize + 16;
        Ui.Place(_title.gameObject, x, y, inner, unit * TitleRows);
        y += unit * TitleRows;

        // Tabs
        _tabs.Area = new Rect(x, y, inner, unit * TabRows);
        var tab = inner / _pages.Count;
        for (var i = 0; i < _pages.Count; i++)
        {
            var page = _pages[i];
            page.Area = new Rect(x + i * tab, y, tab, unit * TabRows);
            page.NameText.fontSize = fontSize;
            page.NameText.color = i == _page ? Gold : !_useRow && page.Area.Contains(_mouse) ? Color.white : Dim;
            Ui.Place(page.NameText.gameObject, page.Area.x, y, tab, page.Area.height);
        }
        y += unit * TabRows;
        Ui.Place(_lineTop.gameObject, x, y, inner, line);
        Ui.Place(_tabMark.gameObject, x + _page * tab, y - line, tab, 3f * line);
        y += unit * GapRows;

        // Rows
        Row marked = null;
        for (var i = 0; i < _rows.Count; i++)
        {
            var row = _rows[i];
            if (row == _back) row.Area = new Rect(x, top + height - margin - unit * BackRows, inner, unit * BackRows);
            else if (row != _tabs) row.Area = new Rect(x, y + (i - 1) * unit, inner, unit);
            var hover = _useRow ? i == _focusRow : row.Change != null && row.Area.Contains(_mouse);
            if (hover) marked = row;
            if (row != _tabs) DrawRow(row, hover, fontSize, line);
        }
        y += PageRows * unit + unit * GapRows;

        // Explanation of the marked row, and the keys
        Ui.Place(_lineBottom.gameObject, x, y, inner, line);
        var hint = marked == null ? "" : marked.Hint;
        if (_hint.text != hint) _hint.text = hint;
        _hint.fontSize = small;
        Ui.Place(_hint.gameObject, x, y, inner, unit * HintRows);
        var keys = _controller ? "LB / RB  page     B  back" : "Esc  back";
        if (_keys.text != keys) _keys.text = keys;
        _keys.fontSize = small;
        Ui.Place(_keys.gameObject, x + fontSize * 0.3f, _back.Area.y, inner * (1f - ValueWidth), _back.Area.height);

        if (_highlight.enabled != (marked != null)) _highlight.enabled = marked != null;
        if (marked != null)
        {
            var area = marked == _tabs ? _pages[_page].Area : marked.Area;
            Ui.Place(_highlight.gameObject, area.x, area.y, area.width, area.height);
        }
        if (_loggedErrors.Add("layout")) Plugin.Logger.LogInfo($"Settings window at {left:0},{top:0} size {width:0}x{height:0}, scale {scale:0.##}, row {unit:0}, font {fontSize}/{small}, '{_title.font.name}'");
    }

    [HideFromIl2Cpp]
    private static void DrawRow(Row row, bool hover, int fontSize, float line)
    {
        var area = row.Area;
        float pad = fontSize * 0.3f, column = area.width * ValueWidth, start = area.x + area.width - column;
        row.LabelText.fontSize = fontSize;
        row.LabelText.color = hover ? Color.white : Plain;
        Ui.Place(row.LabelText.gameObject, area.x + pad, area.y, area.width - column - pad, area.height);

        var value = row.Value();
        if (row.ValueText.text != value) row.ValueText.text = value;
        row.ValueText.fontSize = fontSize;
        row.ValueText.color = row.IsOn != null && !row.IsOn() ? Dim : row.Change == null ? Plain : Gold;
        Ui.Place(row.ValueText.gameObject, start, area.y, column, area.height);
        if (row.Box != null) Ui.Place(row.Box.gameObject, start + pad, area.y + 3f * line, column - 2f * pad, area.height - 6f * line);
        if (row.Less == null) return;
        row.Less.fontSize = row.More.fontSize = fontSize;
        row.Less.color = row.More.color = hover ? Color.white : Dim;
        Ui.Place(row.Less.gameObject, start, area.y, fontSize, area.height);
        Ui.Place(row.More.gameObject, start + column - fontSize, area.y, fontSize, area.height);
    }

    [HideFromIl2Cpp]
    private static Vector2 ToScreen(RectTransform window, Camera camera, Vector3 corner)
    {
        var p = window.TransformPoint(corner);
        if (camera == null) return new Vector2(p.x, Screen.height - p.y);
        p = camera.WorldToScreenPoint(p);
        return new Vector2(p.x / camera.pixelWidth * Screen.width, (1f - p.y / camera.pixelHeight) * Screen.height);
    }
}
