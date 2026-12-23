using System;
using System.Collections.Generic;
using HarmonyLib;

namespace WorkerCounter;

// The greed cycle: attacks grow with the days as usual until the peak day, then they fall back to an earlier day and grow
// again, over and over. "Reset now" in the settings falls back early; the cycle goes on from there.
// Exception to the read-only rule (docs/DEVELOPMENT.md). The calendar of the game is not touched.
//
// How the game works: the size of every attack comes from curves over the total day number, read only in
// EnemyManager.GetEnemies(wave, targetDay, ...). The patch lowers targetDay there and nothing else. The curves end at day
// 250. Retaliation waves use the number of earlier retaliations instead of the day, so they are left alone.
// The cycle is calculated from the day alone, so it needs no memory. Only "Reset now" is kept in the mod's own settings
// file, for the campaign and reign in which it was pressed.
internal static class GreedStrength
{
    private static readonly HashSet<string> _loggedErrors = new();
    private static bool _patched;

    // Own Harmony id, so that a failure here never removes the gold patches.
    internal static void Patch()
    {
        var harmony = new Harmony(Plugin.Guid + ".greed");
        try
        {
            harmony.CreateClassProcessor(typeof(AttackSize)).Patch();
            _patched = true;
            Plugin.Logger.LogInfo("Greed strength ready");
        }
        catch (Exception e)
        {
            harmony.UnpatchSelf();
            Plugin.Logger.LogError("Greed strength is off, the game could not be patched: " + e);
        }
    }

    // ---- settings window ----

    internal static string StatusText()
    {
        if (!_patched) return "not available";
        if (NetworkBigBoss.IsOnline) return "off (online)";
        var today = Today();
        if (today < 0) return "-";
        var day = SizedFor(today);
        return day == today ? $"day {today}" : $"day {day} (real {today})";
    }

    internal static string NextDropText()
    {
        var today = Today();
        if (!On || today < 0) return "-";
        var days = Peak - SizedFor(today);
        return days == 1 ? "tomorrow" : $"in {days} days";
    }

    internal static void ChangePeak(int direction) => Plugin.GreedPeakDay.Value = Step(Peak, direction, FallBack + Season, 256);
    internal static void ChangeFallBack(int direction) => Plugin.GreedFallBackDay.Value = Step(FallBack, direction, Season, Peak - Season);

    // Whole seasons of 16 days.
    private static int Step(int day, int direction, int min, int max) =>
        Math.Clamp((direction > 0 ? day / Season + 1 : (day - 1) / Season) * Season, min, Math.Max(min, max));

    internal static bool CanReset => On && Today() is var today && today >= 0 && SizedFor(today) > FallBack;

    internal static void Reset()
    {
        if (!CanReset) return; // never makes attacks stronger
        var today = Today();
        Plugin.GreedCampaign.Value = Campaign();
        Plugin.GreedPressedOn.Value = today;
        Plugin.GreedSizedFor.Value = FallBack;
        Plugin.Logger.LogInfo($"Greed cycle: day {today} now counts as day {FallBack}");
    }

    // ---- calculation ----

    private const int Season = 16;
    internal static int FallBack => Math.Clamp(Plugin.GreedFallBackDay.Value, 1, 240);
    internal static int Peak => Math.Max(Plugin.GreedPeakDay.Value, FallBack + 1);
    private static bool On => _patched && Plugin.GreedCycle.Value && !NetworkBigBoss.IsOnline;

    private static int Today()
    {
        if (!CounterOverlay.TryGetKingdom(out _)) return -1;
        var director = Managers._Inst.director;
        return director == null ? -1 : director.TotalDaysInReign;
    }

    private static int SizedFor(int day)
    {
        if (!On) return day;
        // "Reset now", unless it belongs to another campaign or an older save was loaded.
        var shift = Plugin.GreedPressedOn.Value - Plugin.GreedSizedFor.Value;
        var pressed = shift > 0 && Plugin.GreedCampaign.Value != "" && day >= Plugin.GreedPressedOn.Value && Plugin.GreedCampaign.Value == Campaign();
        return Cycle(pressed ? Math.Max(1, day - shift) : day, FallBack, Peak);
    }

    // With 64 and 128: 1..127 stay, 128 counts as 64, 191 as 127, 192 as 64 again. Never more than the day itself.
    internal static int Cycle(int day, int fallBack, int peak) => day < peak ? day : fallBack + (day - fallBack) % (peak - fallBack);

    private static string Campaign()
    {
        var save = GlobalSaveData.loaded; // only read
        var campaign = CampaignSaveData.current;
        if (save == null || campaign == null) return "?";
        return $"{(save.InChallenge ? "challenge " + save.currentChallenge : "campaign " + save.currentCampaign)}, world {campaign.BiomeIndex}, start {campaign.realStartDateTime}, reign {campaign.reign}";
    }

    [HarmonyPatch(typeof(EnemyManager), nameof(EnemyManager.GetEnemies), typeof(Wave), typeof(int), typeof(int), typeof(int), typeof(bool))]
    private static class AttackSize
    {
        private static void Prefix(Wave wave, ref int targetDay)
        {
            try
            {
                if (wave == null || wave.type == WaveType.Retaliation) return;
                var day = SizedFor(targetDay);
                if (day == targetDay) return;
                Plugin.Logger.LogInfo($"Attack ({wave.type}) of day {targetDay} sized for day {day}");
                targetDay = day;
            }
            catch (Exception e) { if (_loggedErrors.Add(e.Message)) Plugin.Logger.LogError(e); }
        }
    }
}
