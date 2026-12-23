using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime;
using UnityEngine;

namespace WorkerCounter;

// Which units the boats still lack, shown while the player stands at the sailing point. Read-only.
//
// How the game fills its boats (Boat.OnEnable, FleetBoat.OnEnable, Knight, Kingdom.FetchArchersForJob):
//  - Every boat has an Embarkable with a list of seats per unit type (Embarkable._slots). The main boat has seats for
//    its archer positions (4 on the Olympus boat), maxWorkers and maxKnights; pikemen and farmers only in a challenge
//    option (EmbarkableRegistrar.CanPikemenAndFarmersEmbarkMainBoat). Extra boats (Call of Olympus) have seats for
//    _numSquads knights, _numHoplites pikemen, _numFarmers farmers and _numWorkers workers.
//  - A knight takes his own archer squad along as stowaways (Knight.EmbarkArchers, FleetBoat._squadArcherCount), up to
//    Knight._maxArchers (4). He recruits squad archers every 10 s, only free archers near him (FetchArchersForJob). So
//    archers far away at the walls stay behind although his squad has room.
//  - Ringing the bell sets Boat.HasSummonedPassengers and opens boarding (Embarkable._boardingPermissions). Then the
//    registrar gives units a seat: Embarkee._embarkable and _slotId (>= 0; squad archers have -1).
// Before the bell we compare the seats with the units on the island; after it, with the units that really got a seat.
internal static class BoatCrew
{
    internal sealed class Need
    {
        public string Type;   // the game's unit class, e.g. "Archer", "Knight"
        public int Places, Coming;
        public int OnIsland; // units of this type on the island right now
        // Seats of a type the island has no unit of at all (e.g. knight seats on the Pharaoh boat before knights can be
        // made): shown, but never asked for, because the player cannot fill them here.
        public bool Unavailable => OnIsland == 0 && Coming == 0;
        public int Missing => Unavailable ? 0 : Math.Max(0, Places - Coming);
    }

    private sealed class Boarder
    {
        public string Type;
        public Embarkee Embarkee;
        public Knight Knight; // null unless it is a knight or squire
    }

    // Null when nothing should be shown: no boat, or no player on this PC stands at the sailing point.
    internal static List<Need> Check(Kingdom kingdom, IEnumerable<GameObject> units, out bool summoned)
    {
        summoned = false;
        var boat = kingdom.boat;
        if (boat == null) return null;
        var sail = kingdom.boatSailPosition;
        if (sail == null) sail = boat.sailPosition;
        if (sail == null) return null;
        var one = kingdom.playerOne;
        var two = kingdom.playerTwo;
        var atSail = one != null && one.hasLocalAuthority && sail.selectedByP1 || two != null && two.hasLocalAuthority && sail.selectedByP2;
        if (!atSail) return null;

        var after = summoned = boat.HasSummonedPassengers;
        var boats = new List<Embarkable>();
        if (boat._embarkable != null) boats.Add(boat._embarkable);
        var fleet = kingdom._fleetBoats;
        if (fleet != null)
            for (var i = 0; i < fleet.Count; i++)
            {
                var extra = fleet[i];
                if (extra == null || extra._embarkable == null) continue;
                // After the bell only the extra boats that opened boarding sail along; before it the ones at the dock.
                if (after ? AnyBoarding(extra._embarkable) : extra.IsIdling) boats.Add(extra._embarkable);
            }
        if (boats.Count == 0) return null;
        var onBoats = new HashSet<IntPtr>(boats.Select(b => b.Pointer));

        var needs = new Dictionary<string, Need>();
        Need Get(string type) => needs.TryGetValue(type, out var n) ? n : needs[type] = new Need { Type = type };
        foreach (var embarkable in boats)
        {
            var slots = embarkable._slots;
            if (slots == null) continue;
            var closed = after ? Closed(embarkable) : null; // types this boat does not take now
            foreach (var pair in slots)
            {
                if (pair.Key == null || pair.Value == null || closed != null && closed.Contains(pair.Key.Name)) continue;
                Get(pair.Key.Name).Places += pair.Value.Count;
            }
        }
        if (needs.Count == 0) return null;

        var boarders = new List<Boarder>();
        foreach (var go in units)
        {
            var embarkee = go == null ? null : go.GetComponent(Il2CppType.Of<Embarkee>())?.TryCast<Embarkee>();
            var type = embarkee == null ? null : embarkee.UnitType;
            if (type == null) continue;
            boarders.Add(new Boarder { Type = type.Name, Embarkee = embarkee, Knight = go.GetComponent(Il2CppType.Of<Knight>())?.TryCast<Knight>() });
        }

        // Knights that sail along bring their squads: more archer places, and archers that come with them.
        var knightType = boarders.FirstOrDefault(b => b.Knight != null)?.Type;
        var knightPlaces = knightType != null && needs.TryGetValue(knightType, out var kn) ? kn.Places : 0;
        var knights = boarders.Where(b => b.Knight != null && (!after || HasSeat(b, onBoats)))
            .OrderByDescending(b => b.Knight._maxArchers).Take(knightPlaces).ToList();
        var squadPlaces = knights.Sum(b => Math.Max(0, b.Knight._maxArchers));
        var squadArchers = knights.Sum(b => b.Knight._archers == null ? 0 : Math.Min(b.Knight._archers.Count, Math.Max(0, b.Knight._maxArchers)));
        const string archerType = "Archer"; // Archer.UnitType is typeof(Archer)
        if (squadPlaces > 0) Get(archerType).Places += squadPlaces;

        foreach (var b in boarders)
        {
            if (!needs.TryGetValue(b.Type, out var need)) continue;
            need.OnIsland++;
            if (!after) need.Coming++;                                     // every unit of the type could come
            else if (HasSeat(b, onBoats) && b.Embarkee._slotId >= 0) need.Coming++; // has its own seat
        }
        if (after && squadPlaces > 0) Get(archerType).Coming += squadArchers; // squad archers have no seat of their own

        return needs.Values.Where(n => n.Places > 0).ToList();
    }

    // Coins the ruler pays at the sailing point (BoatSailPosition is a Payable; 10 coins in the game files). They are
    // taken before the boat leaves, so they come on top of what should arrive on the next island. 0 if not paid in coins.
    internal static int SailPrice(Kingdom kingdom)
    {
        var sail = kingdom.boatSailPosition;
        if (sail == null && kingdom.boat != null) sail = kingdom.boat.sailPosition;
        return sail != null && sail._currency == CurrencyType.Coins ? Math.Max(0, sail.price) : 0;
    }

    private static bool HasSeat(Boarder b, HashSet<IntPtr> onBoats)
    {
        var e = b.Embarkee._embarkable;
        return e != null && onBoats.Contains(e.Pointer);
    }

    private static bool AnyBoarding(Embarkable embarkable)
    {
        var permissions = embarkable._boardingPermissions;
        if (permissions == null) return false;
        foreach (var pair in permissions) if (pair.Value) return true;
        return false;
    }

    private static HashSet<string> Closed(Embarkable embarkable)
    {
        var closed = new HashSet<string>();
        var permissions = embarkable._boardingPermissions;
        if (permissions != null)
            foreach (var pair in permissions)
                if (pair.Key != null && !pair.Value) closed.Add(pair.Key.Name);
        return closed;
    }
}
