using System;
using System.Collections.Generic;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;
using UnityEngine.UI;

namespace WorkerCounter;

// Tap T four times quickly: the clock runs to the next midnight (0:00). Every further tap while it runs adds one day.
// The key can be changed in the settings file. Keys the game uses (S = pay, K = player two, ...) are not suitable.
// Exception to the read-only rule (docs/DEVELOPMENT.md). The only change to the game is Director.AdvanceTime, which does
// nothing but add hours to the time of day.
//
// Only on islands where the Greed is defeated: there the game still plans waves, but no portal can send them, so no attack
// can start. A red moon still comes, but without Greed, and the skip runs through it. On other islands a wave planned for the night arrives at 1:00, right after a skip.
//
// The clock moves in small steps instead of one jump, so the game sees every hour and does everything itself in its normal
// order: evening, midnight (next day, season), dawn. ClockSpeedModifier is not used because the game saves it: an autosave
// during a skip would keep the time racing after loading.
public class TimeSkip : MonoBehaviour
{
    private const float HoursPerSecond = 8f;
    private const float MaxStep = 0.15f;     // hours per frame
    private const int Taps = 4;
    private const float TapSeconds = 0.6f;  // longest pause between two taps
    private const int MaxDays = 99;
    private const float MessageSeconds = 4f;
    private const float Midnight = 24f;

    private readonly HashSet<string> _loggedErrors = new();
    private GameObject _canvas;
    private Text _text;
    private int _taps, _wanted;
    private float _tapUntil, _messageUntil;
    private bool _held;
    private int _days; // still to skip, 0 = not running
    private int _day;
    private IntPtr _director;

    public TimeSkip(IntPtr ptr) : base(ptr) { }

    private void OnGUI() // only the key presses
    {
        var e = Event.current;
        if (e.type != EventType.KeyDown && e.type != EventType.KeyUp || e.keyCode != Plugin.SkipKey.Value) return;
        var held = _held; // a held key repeats and counts only once
        _held = e.type == EventType.KeyDown;
        if (!_held || held || !Plugin.SkipTime.Value || SettingsPanel.WaitingForKey) return;

        if (_days > 0) { _wanted++; return; }
        if (Time.unscaledTime > _tapUntil) _taps = 0;
        _tapUntil = Time.unscaledTime + TapSeconds;
        if (++_taps < Taps) return;
        _taps = 0;
        _wanted = 1;
    }

    private void Update()
    {
        try
        {
            var wanted = _wanted;
            _wanted = 0;
            if (_days > 0)
            {
                if (wanted > 0) { _days = Math.Min(_days + wanted, MaxDays); ShowDays(); }
                Run();
            }
            else if (wanted > 0) Begin();
        }
        catch (Exception e)
        {
            _days = 0;
            if (_loggedErrors.Add(e.Message)) Plugin.Logger.LogError(e);
        }
        var show = Time.unscaledTime < _messageUntil;
        if (_canvas != null && _canvas.activeSelf != show) _canvas.SetActive(show);
    }

    [HideFromIl2Cpp]
    private void Begin()
    {
        if (!CounterOverlay.TryGetKingdom(out _)) return;
        var managers = Managers._Inst;
        if (managers.game.state != Game.State.Playing) return;
        var director = managers.director;
        var reason = Obstacle(managers);
        if (reason != null)
        {
            Show("No time skip: " + reason);
            Plugin.Logger.LogInfo("Time skip refused: " + reason);
            return;
        }
        _days = 1;
        _day = director.TotalDaysInReign;
        _director = director.Pointer;
        ShowDays();
        Plugin.Logger.LogInfo($"Time skip from day {_day}, {director.currentTime:0.00} h");
    }

    [HideFromIl2Cpp]
    private void Run()
    {
        var managers = Managers._Inst;
        var director = managers == null ? null : managers.director;
        if (director == null || director.Pointer != _director || managers.game == null || managers.game.state != Game.State.Playing)
        {
            End("left the island or opened the menu");
            return;
        }
        var reason = Obstacle(managers);
        if (reason != null) { Show("Time skip ended: " + reason); End(reason); return; }

        // The game has started the next day by itself.
        if (director.TotalDaysInReign != _day)
        {
            _day = director.TotalDaysInReign;
            if (--_days <= 0) { Show("Day " + _day); End("done"); return; }
            ShowDays();
        }
        var left = Midnight - director.currentTime;
        if (left > 0f) Advance(director, Math.Min(Math.Min(Time.deltaTime * HoursPerSecond, MaxStep), left));
    }

    [HideFromIl2Cpp]
    private static void Advance(Director director, float hours) => director.AdvanceTime(hours);

    [HideFromIl2Cpp]
    private void End(string reason)
    {
        _days = 0;
        Plugin.Logger.LogInfo($"Time skip ended on day {_day}: {reason}");
    }

    // ---- when time must not be skipped ----

    [HideFromIl2Cpp]
    private static string Obstacle(Managers managers)
    {
        if (!Plugin.SkipTime.Value) return "switched off";
        if (NetworkBigBoss.IsOnline) return "online game";
        var director = managers.director;
        var enemies = managers.enemies;
        if (director == null || enemies == null) return "not ready";
        if (!GreedDefeated()) return "the Greed is not defeated on this island";
        if (enemies.IsDangerous && enemies._enemies != null && enemies._enemies.Count > 0) return "enemies are attacking"; // not just a red moon
        return !director.playing || director.IsTimePaused ? "the game has stopped the time" : null; // cave, cutscenes
    }

    [HideFromIl2Cpp]
    private static bool GreedDefeated()
    {
        var campaign = CampaignSaveData.current; // only read
        var islands = campaign == null ? null : campaign.securedIslands;
        var land = campaign == null ? -1 : campaign.CurrentLand;
        return islands != null && land >= 0 && land < islands.Length && islands[land];
    }

    // ---- message ----

    [HideFromIl2Cpp]
    private void ShowDays() => Show(_days == 1 ? "Skipping 1 day" : $"Skipping {_days} days");

    [HideFromIl2Cpp]
    private void Show(string message)
    {
        if (_canvas == null)
        {
            _canvas = Ui.NewCanvas("TimeSkipCanvas");
            _text = Ui.NewText(_canvas.transform, TextAnchor.MiddleCenter);
        }
        _text.text = message;
        _text.fontSize = Ui.RowFontSize;
        Ui.Place(_text.gameObject, 0f, Screen.height * 0.16f, Screen.width, Ui.RowSize);
        _messageUntil = Time.unscaledTime + MessageSeconds;
    }
}
