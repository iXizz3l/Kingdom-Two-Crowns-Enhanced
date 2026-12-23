using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.Attributes;
using UnityEngine;

namespace WorkerCounter;

// The ONLY part of this mod that changes the game (exception to the read-only rule in docs/DEVELOPMENT.md):
// it changes the coin limit and the coin count of the rulers' wallets. check/ rejects any other change.
//
// How the game works: a ruler's wallet stores at most TotalCapacity (1000) coins. Long before that, coins roll over the
// edge of the full bag (CurrencyBag.CurrencyFell > Player.CoinFellFromBag), which drops them on the ground.
// When sailing, Game._Run calls CampaignSaveData.PopulateCarryForward to pack the coins for the next island.
// A wallet holds at most a chosen number of full bags (Plugin.BagLimit); 1 = the game's normal behaviour.
public class UnlimitedGold : MonoBehaviour
{
    private const int Unlimited = 999999; // only while a saved game is loading
    internal const int MostBags = 10;
    private const int Samples = 5;
    private const float SampleSeconds = 2f;
    private const float DrainSeconds = 30f;
    private const int UnmeasuredBag = 150; // certainly more than any bag holds

    private static bool _patched;
    private const int NormalCapacity = 1000; // value in the game files
    private static readonly Dictionary<string, List<int>> _measured = new();
    private static readonly Dictionary<IntPtr, Mode> _wallets = new();
    private static readonly Dictionary<IntPtr, (int Coins, float Until)> _drainLimits = new();
    private static float _nextSample;
    private static string _lastBag;   // picture of the bag seen last
    private static float _bagSince;   // when it changed
    private const float SettleSeconds = 30f; // a new bag pours the old coins in; falls in that time say nothing about its size
    private static readonly HashSet<string> _loggedErrors = new();
    private float _nextCheck;

    public UnlimitedGold(IntPtr ptr) : base(ptr) { }

    // Extended: more than one bag fits. Coins already above the limit (it was lowered) stay until they are spent.
    // Draining: switched off or online, but the ruler still has more than a full bag. Those coins are kept until they are
    // spent, but no new ones are added. Otherwise they would rain on the ground and everything above 1000 would be lost.
    private enum Mode { Normal, Extended, Draining }

    // Off in online games, so other players are never affected.
    [HideFromIl2Cpp]
    private static bool Enabled => _patched && Plugin.BagLimit.Value > 1 && !NetworkBigBoss.IsOnline;

    [HideFromIl2Cpp]
    private static bool Keeps(Wallet wallet) => wallet != null && _wallets.TryGetValue(wallet.Pointer, out var mode) && mode != Mode.Normal;

    // All patches or none: with only some of them, coins could get lost.
    [HideFromIl2Cpp]
    internal static void Patch()
    {
        var harmony = new Harmony(Plugin.Guid);
        try
        {
            harmony.CreateClassProcessor(typeof(WalletAwake)).Patch();
            harmony.CreateClassProcessor(typeof(CoinFell)).Patch();
            harmony.CreateClassProcessor(typeof(BagAdd)).Patch();
            harmony.CreateClassProcessor(typeof(Sail)).Patch();
            _patched = true;
            Plugin.Logger.LogInfo("Bigger coin bag ready");
        }
        catch (Exception e)
        {
            harmony.UnpatchSelf();
            Plugin.Logger.LogError("Bigger coin bag is off, the game could not be patched: " + e);
        }
    }

    private void Update() // follows the setting and online games
    {
        if (Time.unscaledTime < _nextCheck) return;
        _nextCheck = Time.unscaledTime + 0.25f;
        Guard(() =>
        {
            if (!CounterOverlay.TryGetKingdom(out var kingdom)) return;
            foreach (var player in new[] { kingdom.playerOne, kingdom.playerTwo })
                if (player != null && player.wallet != null) Follow(player, player.wallet);
        });
    }

    [HideFromIl2Cpp]
    private static void Follow(Player player, Wallet wallet)
    {
        if (!_patched) return;
        var coins = wallet.Coins;
        var full = FullBag(wallet._currencyBag);
        var keep = coins > NormalCapacity || (Keeps(wallet) && coins > full);
        var mode = IsRemote(player) ? Mode.Normal : Enabled ? Mode.Extended : keep ? Mode.Draining : Mode.Normal;
        if (!_wallets.TryGetValue(wallet.Pointer, out var before) || before != mode) Plugin.Logger.LogInfo($"Gold of {player.name}: {mode}, {coins} coins");
        _wallets[wallet.Pointer] = mode;
        if (mode == Mode.Normal)
        {
            _drainLimits.Remove(wallet.Pointer);
            SetCapacity(wallet, NormalCapacity);
            return;
        }
        // Never below what the ruler already has, or coins would be lost. The limit counts for every currency, so also
        // not below the gems.
        var limit = mode == Mode.Extended ? full * Bags : full;
        SetCapacity(wallet, Math.Max(DrainLimit(wallet, coins), Math.Max(wallet.Gems, limit)));
    }

    [HideFromIl2Cpp]
    private static int Bags => Math.Clamp(Plugin.BagLimit.Value, 1, MostBags);

    // Follows the coins downwards with a delay, so that coins dropped by accident can be picked up again.
    [HideFromIl2Cpp]
    private static int DrainLimit(Wallet wallet, int coins)
    {
        if (!_drainLimits.TryGetValue(wallet.Pointer, out var limit)) limit = (coins, Time.unscaledTime + DrainSeconds);
        else if (Time.unscaledTime >= limit.Until) limit = (Math.Min(limit.Coins, coins), Time.unscaledTime + DrainSeconds);
        _drainLimits[wallet.Pointer] = limit;
        return Math.Max(limit.Coins, coins);
    }

    // The other player in an online game: never touch their gold.
    [HideFromIl2Cpp]
    private static bool IsRemote(Player player) => NetworkBigBoss.IsOnline && !player.hasLocalAuthority;

    [HideFromIl2Cpp]
    private static void SetCapacity(Wallet wallet, int wanted)
    {
        if (wallet.TotalCapacity != wanted) wallet.TotalCapacity = wanted;
    }

    // ---- how much a full bag holds ----

    // The bags have different sizes; their picture tells them apart (coinbag, hermes, hathor, basket).
    [HideFromIl2Cpp]
    private static string BagName(CurrencyBag bag)
    {
        var sprite = bag == null || bag._front == null ? null : bag._front.sprite;
        return sprite == null ? null : sprite.name;
    }

    [HideFromIl2Cpp]
    private static int FullBag(CurrencyBag bag)
    {
        var name = Track(BagName(bag));
        var measured = name == null ? 0 : Plugin.FullBag(name).Value;
        return measured > 0 ? measured : UnmeasuredBag;
    }

    // A coin rolled out, so the bag is full: count everything in it, because gems take up space too. The median of a few
    // counts over some seconds ignores a lucky bounce.
    [HideFromIl2Cpp]
    private static void Measure(CurrencyBag bag)
    {
        var name = Track(BagName(bag));
        if (name == null || Plugin.FullBag(name).Value > 0 || Time.unscaledTime < _nextSample || Time.unscaledTime < _bagSince + SettleSeconds) return;
        _nextSample = Time.unscaledTime + SampleSeconds;
        if (!_measured.TryGetValue(name, out var list)) _measured[name] = list = new List<int>();
        list.Add(bag._currencyObjects.Count);
        if (list.Count < Samples) return;
        Plugin.FullBag(name).Value = Math.Max(1, list.OrderBy(x => x).ElementAt(Samples / 2));
        Plugin.Logger.LogInfo($"Full bag '{name}' holds {Plugin.FullBag(name).Value} coins (counted {string.Join(", ", list)})");
    }

    // Notices when the bag changes (bag upgrade): its old coins tumble into the new bag and some fall out, which is no overflow.
    [HideFromIl2Cpp]
    private static string Track(string name)
    {
        if (name == null || name == _lastBag) return name;
        if (_lastBag != null) Plugin.Logger.LogInfo($"Coin bag changed from '{_lastBag}' to '{name}': not measuring for {SettleSeconds:0} s");
        _lastBag = name;
        _bagSince = Time.unscaledTime;
        _measured.Remove(name);
        return name;
    }

    // Coins that may be taken to another island.
    [HideFromIl2Cpp]
    private static int TakeAlong(CurrencyBag bag) => Plugin.TakeAlong.Value > 0 ? Plugin.TakeAlong.Value : FullBag(bag);

    // For the boat row: the player's coins and the most that come along when sailing (the take-along setting while
    // the mod keeps the wallet, else one full bag, which the normal game cannot exceed anyway). Most = 0 while the
    // bag has not been measured yet, so the row never asks for a made-up number.
    // The sailing price is paid before the boat leaves, so it comes on top (user's request, 1.12.2), but never more than
    // the wallet can hold: with the normal bag a full bag is already the best possible.
    [HideFromIl2Cpp]
    internal static (int Have, int Wanted) SailingGold(Player player, int sailPrice)
    {
        var wallet = player == null ? null : player.wallet;
        if (wallet == null) return (0, 0);
        var name = BagName(wallet._currencyBag);
        var full = name == null ? 0 : Plugin.FullBag(name).Value;
        if (full <= 0) return (wallet.Coins, 0);
        var keeps = Keeps(wallet);
        var most = keeps && Plugin.TakeAlong.Value > 0 ? Plugin.TakeAlong.Value : full;
        var holds = keeps ? Math.Max(full * Bags, most) : full;
        return (wallet.Coins, Math.Min(most + Math.Max(0, sailPrice), holds));
    }

    [HideFromIl2Cpp]
    internal static int LocalFullBag() // 0 = unknown
    {
        if (!CounterOverlay.TryGetKingdom(out var kingdom)) return 0;
        var player = CounterOverlay.LocalPlayer(kingdom);
        var name = player == null || player.wallet == null ? null : BagName(player.wallet._currencyBag);
        return name == null ? 0 : Plugin.FullBag(name).Value;
    }

    [HideFromIl2Cpp]
    internal static string LimitText()
    {
        var full = LocalFullBag();
        return Bags == 1 ? "normal bag" : full > 0 ? $"{Bags}x bag ({Bags * full})" : $"{Bags}x bag";
    }

    [HideFromIl2Cpp]
    internal static void ChangeLimit(int direction) => Plugin.BagLimit.Value = Math.Clamp(Bags + direction, 1, MostBags);

    [HideFromIl2Cpp]
    internal static string TakeAlongText()
    {
        if (Plugin.TakeAlong.Value > 0) return Plugin.TakeAlong.Value.ToString();
        var full = LocalFullBag();
        return full > 0 ? $"bag ({full})" : "full bag";
    }

    // "Full bag" is the lowest step; the first step up starts at the size of the bag, not at 5 coins.
    [HideFromIl2Cpp]
    internal static void ChangeTakeAlong(int direction)
    {
        var now = Plugin.TakeAlong.Value;
        if (now == 0 && direction < 0) return;
        var full = LocalFullBag();
        Plugin.TakeAlong.Value = now == 0 ? ((full > 0 ? full : 40) / 5 + 1) * 5 : Math.Clamp(now + direction * 5, 0, NormalCapacity);
    }

    // ---- patches ----

    [HideFromIl2Cpp]
    private static void Guard(Action action)
    {
        try { action(); }
        catch (Exception e) { if (_loggedErrors.Add(e.Message)) Plugin.Logger.LogError(e); }
    }

    // Before a saved game fills the wallet, otherwise it would be cut to the normal limit while loading.
    [HarmonyPatch(typeof(Wallet), nameof(Wallet.Awake))]
    private static class WalletAwake
    {
        private static void Postfix(Wallet __instance) => Guard(() =>
        {
            if (!_patched || __instance.gameObject.GetComponent(Il2CppType.Of<Player>()) == null) return;
            _wallets[__instance.Pointer] = Mode.Extended; // until Follow has seen how many coins were loaded
            _drainLimits.Remove(__instance.Pointer);
            SetCapacity(__instance, Unlimited);
        });
    }

    // A coin that rolls out of the bag stays in the wallet.
    [HarmonyPatch(typeof(Player), nameof(Player.CoinFellFromBag))]
    private static class CoinFell
    {
        private static bool Prefix(Player __instance, CurrencyType currencyType)
        {
            var keep = false;
            Guard(() =>
            {
                if (currencyType != CurrencyType.Coins || IsRemote(__instance) || !Keeps(__instance.wallet)) return;
                keep = true;
                Measure(__instance.wallet._currencyBag);
            });
            return !keep;
        }
    }

    // Show at most a full bag. Without this, all missing coins would rain into the bag again at every pickup.
    [HarmonyPatch(typeof(CurrencyBag), nameof(CurrencyBag.AddCurrency))]
    private static class BagAdd
    {
        private static bool Prefix(CurrencyBag __instance, CurrencyType type, ref int amount)
        {
            var allowed = amount;
            Guard(() =>
            {
                if (type != CurrencyType.Coins || __instance.player == null || IsRemote(__instance.player) || !Keeps(__instance.player.wallet)) return;
                allowed = Math.Min(allowed, FullBag(__instance) - __instance._currentCurrency[CurrencyType.Coins]);
            });
            amount = allowed;
            return allowed > 0;
        }
    }

    // Sailing: only a normal full bag comes along, the rest is gone.
    [HarmonyPatch(typeof(CampaignSaveData), nameof(CampaignSaveData.PopulateCarryForward))]
    private static class Sail
    {
        private static void Prefix() => Guard(() =>
        {
            var kingdom = Managers._Inst.kingdom;
            foreach (var player in new[] { kingdom.playerOne, kingdom.playerTwo })
            {
                if (player == null || IsRemote(player) || !Keeps(player.wallet)) continue;
                var bag = player.wallet._currencyBag;
                if (bag == null && kingdom.playerOne != null) bag = kingdom.playerOne.wallet._currencyBag; // player two has left
                int coins = player.wallet.Coins, limit = TakeAlong(bag);
                if (coins > limit) player.wallet.Coins = limit;
                Plugin.Logger.LogInfo($"Sailing with {player.wallet.Coins} of {coins} coins (limit {limit})");
            }
        });
    }
}
