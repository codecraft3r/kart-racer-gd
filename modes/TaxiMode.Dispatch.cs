using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// A quote travels with its rider, including in the trunk. Never reroll a destination at the curb.
internal sealed record FareOffer(Vector3 Origin, Vector3 Destination, Vector3[] Route, float Metres,
    int Turns, int Price, string Rider, string Request, string Stop, string Beat, bool Fixed)
{
    internal bool Priority => Beat.Length > 0;
    internal string Prompt => Request switch
    {
        "RUSH" => "Panic below 25",
        "COFFEE" => "Smooth turn",
        "STOP" => "Stop dead centre",
        "SLIDE" => "Drift, then grip",
        "GEAR" => "Protect the gear",
        "CAKE" => "Keep cake intact",
        "QUIET" => "No weapons",
        _ => "Stay under 25"
    };
    internal int Tip => Beat == "local" ? 0 : 40;
    internal int Seconds => Mathf.CeilToInt(Metres / 19f + Turns * 1.8f + 3f);
    internal GameManager.CustomerDistance Band => Metres < 350 ? GameManager.CustomerDistance.Near
        : Metres < 750 ? GameManager.CustomerDistance.Moderate : GameManager.CustomerDistance.Far;
}

public partial class TaxiMode
{
    public bool DispatchEnabled => _endlessRunActive && TrackBuilder.Instance?.UseVancouverMap == true
        && (!Multiplayer.HasMultiplayerPeer() || Multiplayer.MultiplayerPeer is OfflineMultiplayerPeer);
    private static Vector3 Curb(float x, float z) => new(x, 0.1f, z);
    private static readonly Vector3 Burrard = Curb(16.77f,-399.65f), Harbour = Curb(444.65f,-119.82f),
        Drums = Curb(517.1f,-188.02f), Clock = Curb(672.79f,-148.68f), Lens = Curb(373.12f,-48.63f),
        Library = Curb(279.72f,331.92f), Gear = Curb(647.79f,-59.64f), Press = Curb(350.18f,401.68f),
        Arena = Curb(608.38f,611.55f);
    private static readonly Vector3[] ShowStops = { Burrard, Harbour, Drums, Clock, Lens, Library, Gear, Press, Arena };
    private readonly List<Vector3> _offerRoute = new();
    private readonly HashSet<Vector3> _queuedStops = new();
    private FareOffer _ride;
    private float _hailDelay, _emptySeconds;
    private Vector3 _nextHail;
    private int _rivalWithFare;
    public bool RushPending { get; private set; }
    public const int RushSurcharge = 150;
    public const int RushDeadline = 35;
    public int RushSecondsLeft => Mathf.Max(0, RushDeadline - (int)Math.Max(0, _fareSeconds));
    public int NextQuota => WinningCashTarget + _shiftNumber * EndlessQuotaStep;
    public bool RainShift => DispatchEnabled && _shiftNumber == 3;
    public string PursuitName => _rivalWithFare == 0 ? "" : _rivalWithFare switch
    {
        100 => "Roxy", 101 => "Ace", 102 => "Jet", 103 => "Finn", 104 => "Max", _ => "Bea"
    };

    internal Vector3? RivalSignal
    {
        get
        {
            if (_rivalWithFare == 0) return null;
            var kart = GameManager.Instance?.GetKart(_rivalWithFare);
            return IsInstanceValid(kart) && kart.ActivePassenger.HasValue ? kart.GlobalPosition : null;
        }
    }

    internal Vector3? AlternateHail(Vector3 primary)
    {
        if (!DispatchEnabled || _ride != null) return null;
        foreach (var z in _activeZones)
            if (IsInstanceValid(z) && !z.IsQueuedForDeletion() && z.Offer?.Priority == true &&
                z.GlobalPosition.DistanceSquaredTo(primary) > 4) return z.GlobalPosition;
        return null;
    }

    private void RivalClaimed(int peer)
    {
        if (peer < 100 || !DispatchEnabled || (_shiftNumber < 4 && !GameManager.Instance.HasSkill(1, "bounty_scanner"))) return;
        if (RivalSignal != null) return;
        _rivalWithFare = peer;
        AlertBannerRequested?.Invoke($"{PursuitName} took a hail  •  Wreck for 1.25x rescue");
    }
    public int RequestsMade { get; private set; }
    public int RequestsTaken { get; private set; }
    public bool BackstagePass { get; private set; }
    private bool _savedCoffee;
    public bool PhotoStamp { get; private set; }
    public string DispatchReceipt { get; private set; } = "";
    public string DispatchCall { get; private set; } = "";
    public string RequestState { get; private set; } = "";
    public float RequestAmount { get; private set; }
    public Vector3 RequestTurn { get; private set; }
    public string ActiveRequest => _ride?.Request ?? "";
    internal FareOffer Ride => _ride;

    private void ResetDispatch()
    {
        _ride = null;
        ResetRelief();
        ClearRainRoute();
        RushPending = false;
        _queuedStops.Clear();
        _rivalWithFare = 0;
        RequestsTaken = RequestsMade = 0;
        PhotoStamp = false;
        DispatchReceipt = DispatchCall = RequestState = "";
        _emptySeconds = _hailDelay = 0;
        if (_shiftNumber <= 1) BackstagePass = _savedCoffee = false;
        if (!DispatchEnabled) return;
        if (_shiftNumber == 1)
            PlaceOffer(Burrard, Harbour, 220, "MINA", "COFFEE", "Harbour Centre", "coffee");
        else
        {
            RushPending = GameManager.Instance.ConsumeRush(1);
            if (RushPending) _currentCashQuota = WinningCashTarget + (_shiftNumber - 1) * EndlessQuotaStep + RushSurcharge;
            bool booked = GameManager.Instance.ConsumeReservation(1);
            bool slide = GameManager.Instance.HasSkill(1, "drift_capacitor");
            bool velvet = GameManager.Instance.HasSkill(1, "velvet_suspension");
            bool rain = RainShift;
            string kind = booked || velvet ? "CAKE" : slide ? "SLIDE" : rain ? "QUIET" : "STOP";
            if (RushPending)
                PlaceOffer(Burrard, Harbour, 260, "NICO", "RUSH", "Harbour Centre", "rush");
            else
                PlaceOffer(Burrard, Harbour, booked ? 280 : 240, booked ? "IVY" : "MINA", kind,
                    "Harbour Centre", booked ? "booked" : "regular", booked);
            PlaceOffer(Drums, Arena, 350, "RO", rain ? "GEAR" : "ESCAPE", "Arena", "gold", true);
            DispatchCall = RushPending ? "RUSH  •  35s after pickup  /  Panic below 25"
                : booked ? "IVY  •  Reserved gold ride  /  Keep the cake intact"
                : rain ? "RAIN  •  Covered stop or express +$65"
                : _shiftNumber >= 4 ? "LOCKDOWN  •  Hunt a stolen fare or take Mina"
                : "MIDNIGHT  •  Mina nearby or gold to the arena";
        }
    }

    private bool ReservedStop(Vector3 pos)
    {
        if (!DispatchEnabled) return false;
        foreach (Vector3 p in ShowStops)
            if (p.DistanceSquaredTo(pos) < 144) return true;
        foreach (Vector3 p in _queuedStops)
            if (p.DistanceSquaredTo(pos) < 144) return true;
        return false;
    }

    private FareOffer RouteOffer(Vector3 from, Vector3 to, int price, string rider, string kind, string stop, string beat)
    {
        TrackBuilder.Instance.FillStreetRoute(from, to, _offerRoute);
        Vector3 prev = from, heading = Vector3.Zero;
        float length = 0;
        int turns = 0;
        foreach (Vector3 p in _offerRoute)
        {
            Vector3 d = p - prev;
            if (d.LengthSquared() < 1) continue;
            length += d.Length();
            if (heading != Vector3.Zero && heading.Dot(d.Normalized()) < 0.84f) turns++;
            heading = d.Normalized();
            prev = p;
        }
        length += prev.DistanceTo(to);
        if (kind == "SLIDE" && turns == 0) kind = "STOP";
        return new(from, to, _offerRoute.ToArray(), length, turns, price, rider, kind, stop, beat, _shiftNumber == 1 || beat == "relief");
    }

    private bool ForceVip => IsBlackoutShift || DailyCityRules.Has("all_vips");

    private void PlaceOffer(Vector3 at, Vector3 to, int price, string rider, string kind, string stop, string beat, bool golden = false)
    {
        _activeZones.RemoveAll(z => !IsInstanceValid(z) || z.IsQueuedForDeletion());
        if (_activeZones.Count >= MaxActiveCustomers)
        {
            var remove = _activeZones.Where(z => z.Offer?.Priority != true && !z.IsRescuedFare && !z.BeingClaimed)
                .MaxBy(z => z.GlobalPosition.DistanceSquaredTo(at));
            if (remove != null) { _activeZones.Remove(remove); remove.QueueFree(); }
        }
        if (DailyCityRules.Has("golden_rush")) golden |= FareRoll() < .45f;
        var offer = RouteOffer(at, to, price, rider, kind, stop, beat);
        var district = (int)DistrictRules.Classify(at.X, at.Z, TrackBuilder.Instance.MaxHalfX, TrackBuilder.Instance.MaxHalfZ);
        var zone = new PickupZone
        {
            Name = $"PickupZone_{_pickupZoneCounter++}", Position = at, Offer = offer,
            Distance = offer.Band, Wealth = golden ? GameManager.CustomerWealth.High : GameManager.CustomerWealth.Medium,
            Archetype = ForceVip ? GameManager.CustomerArchetype.VIP : offer.Request == "SLIDE" ? GameManager.CustomerArchetype.ThrillSeeker :
                offer.Request == "CAKE" ? GameManager.CustomerArchetype.VIP : GameManager.CustomerArchetype.Standard,
            MaxAcceptableDamage = ForceVip ? 25 : 100, LoadTime = 1.0f, IsGolden = golden, DistrictIndex = district,
            RequiresPermitBadge = district > 0 && !HasLocalPermitForDistrict(district)
        };
        AddChild(zone);
        _activeZones.Add(zone);
        if (RainShift && at == Burrard && !RushPending)
        {
            var shelter = new MeshInstance3D
            {
                Name = "RainAwning", Position = new Vector3(0, 4.8f, 0),
                Mesh = new BoxMesh { Size = new Vector3(8, 0.13f, 5) },
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(0.06f,0.32f,0.4f),
                    EmissionEnabled = true, Emission = new Color(0.02f,0.28f,0.36f) }
            };
            zone.AddChild(shelter);
        }
        if (at == Burrard) _openingPickupZone = zone;
        if (_hailDelay <= 0) { _nextHail = at; _hailDelay = 1.15f; }
        LogOffer(offer);
    }

    private static void LogOffer(FareOffer fare) => GD.Print($"Dispatch offer {fare.Beat}/{fare.Request} {fare.Origin} -> {fare.Destination} {fare.Band} {fare.Metres:F0}m {fare.Turns} turns ~{fare.Seconds}s rate={fare.Price}");

    private void PlanStreetFare(PickupZone zone, List<Vector3> available)
    {
        Vector3 from = zone.Position;
        int target = 0;
        while (target < 3 && _activeZones.Any(z => (int)z.Distance == target)) target++;
        if (target == 3) target = FareRange(0, 2);
        int start = FareRange(0, available.Count - 1);
        FareOffer selected = null;
        float closest = float.MaxValue;
        // Screen cheap straight-line candidates before running the street router.
        for (int i = 0, tried = 0; i < available.Count && tried < 8; i++)
        {
            Vector3 to = available[(start + i) % available.Count] + Vector3.Up * 0.1f;
            float d = to.DistanceTo(from);
            if (d < 75 || (target == 0 && d > 330) || (target == 1 && (d < 255 || d > 735))
                || (target == 2 && (d < 565 || d > 1150))) continue;
            tried++;
            var fare = RouteOffer(from, to, 0, "", "STOP", "", "");
            float gap = Mathf.Abs(fare.Metres - (target == 0 ? 220 : target == 1 ? 525 : 960));
            if (gap < closest) { closest = gap; selected = fare; }
            if ((int)fare.Band == target) { selected = fare; break; }
        }
        selected ??= RouteOffer(from, available.MaxBy(p => p.DistanceSquaredTo(from)), 0, "", "STOP", "", "");
        zone.Distance = selected.Band;
        zone.Wealth = (GameManager.CustomerWealth)(int)zone.Distance;
        bool shortJob = (int)zone.Distance == 0;
        int roll = FareRange(0, 3);
        zone.Archetype = ForceVip ? GameManager.CustomerArchetype.VIP : shortJob ? GameManager.CustomerArchetype.Standard : (GameManager.CustomerArchetype)roll;
        bool vip = zone.Archetype == GameManager.CustomerArchetype.VIP;
        zone.MaxAcceptableDamage = vip ? 25 : shortJob ? 100 : 80;
        zone.GroupSize = zone.Archetype == GameManager.CustomerArchetype.Commuter ? 2 : 1;
        zone.LoadTime = 0.85f + zone.GroupSize * 0.35f;
        string kind = vip ? "CAKE" : zone.Archetype == GameManager.CustomerArchetype.ThrillSeeker && selected.Turns > 0
            ? "SLIDE" : new[] { "STOP", "GEAR", "QUIET", "ESCAPE" }[FareRange(0,3)];
        int price = Math.Clamp(75 + 5 * selected.Seconds + 20 * (zone.GroupSize - 1), 120, _shiftNumber == 1 ? 340 : 520);
        zone.Offer = selected with { Price = price, Request = kind };
        LogOffer(zone.Offer);
    }

    private void AdvanceStory(FareOffer fare, int total)
    {
        if (fare.Beat == "coffee") _savedCoffee = RequestState == "EARNED";
        if (fare.Beat is "case" or "press")
        {
            BackstagePass = _savedCoffee;
            DispatchCall = BackstagePass ? "MINA  •  Coffee survived. You're backstage!" : "MINA  •  Just in time for soundcheck!";
        }
        if (GetScore(1) + total >= CurrentCashQuota) return;
        switch (fare.Beat)
        {
            case "coffee":
                DispatchCall = "STEER  •  Drummer $160  /  Photographer $270";
                PlaceOffer(Drums, Clock, 160, "KIT", "STOP", "Steam Clock", "drums");
                PlaceOffer(Lens, Library, 270, "JO", "SLIDE", "Library", "photo");
                break;
            case "drums":
                DispatchCall = "KIT  •  Ro's got the gear. Take the case to the arena!";
                PlaceOffer(Gear, Arena, 340, "RO", "GEAR", "Arena", "case");
                break;
            case "photo":
                DispatchCall = "JO  •  Pick up Lee by the library. Last shot!";
                PlaceOffer(Press, Arena, 230, "LEE", "STOP", "Arena", "press");
                break;
            case "case": case "press":
                var local = TrackBuilder.Instance.IntersectionPositions.Where(p => !IsStopOccupied(p))
                    .OrderBy(p => p.DistanceSquaredTo(Arena)).Take(2).ToArray();
                if (local.Length == 2) PlaceOffer(local[0], local[1], 60, "SAM", "STOP", "Local", "local");
                break;
        }
    }
}
