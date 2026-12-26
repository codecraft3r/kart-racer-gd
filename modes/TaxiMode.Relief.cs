using Godot;
using System.Linq;

public partial class TaxiMode
{
    private PickupZone _reliefZone;
    private float _reliefGraceSeconds;
    private bool _reliefPlacedThisShift;
    private const float ReliefGraceRequiredSeconds = 5.0f;
    private const float ReliefNearbyJobRadius = 200.0f;
    private const float ReliefOriginRadius = 180.0f;
    private const int ReliefPayout = 120;

    public bool ReliefAvailable => IsInstanceValid(_reliefZone) && !_reliefZone.IsQueuedForDeletion();

    private void ResetRelief()
    {
        _reliefZone = null;
        _reliefGraceSeconds = 0.0f;
        _reliefPlacedThisShift = false;
    }

    private void TickRelief(float dt)
    {
        if (_reliefPlacedThisShift || !DispatchEnabled) return;
        var gm = GameManager.Instance;
        var kart = gm?.GetKart(1);
        int health = gm?.GetPlayerHealth(1) ?? 0;
        if (health <= 0 || health >= 40 || !IsInstanceValid(kart) || gm.GetPlayerMoney(1) >= 100 ||
            kart.HasPassenger() || HasAccessibleNearbyReliefJob(kart, health))
        {
            _reliefGraceSeconds = 0;
            return;
        }
        _reliefGraceSeconds += dt;
        if (_reliefGraceSeconds < ReliefGraceRequiredSeconds) return;
        _reliefGraceSeconds = 0;
        _reliefPlacedThisShift = TryPlaceReliefFare(kart);
    }

    private bool HasAccessibleNearbyReliefJob(Kart kart, int health)
    {
        foreach (var zone in _activeZones)
        {
            if (!IsInstanceValid(zone) || zone.IsQueuedForDeletion())
                continue;
            if (health < DailyCityRules.MinimumHealth(zone.MaxAcceptableDamage))
                continue;
            if (kart.GlobalPosition.DistanceTo(zone.GlobalPosition) <= ReliefNearbyJobRadius)
                return true;
        }
        return false;
    }

    private bool TryPlaceReliefFare(Kart kart)
    {
        if (TrackBuilder.Instance == null)
            return false;

        // Bound route solves even on a crowded board. Never replace a protected hail.
        var intersections = TrackBuilder.Instance.IntersectionPositions;
        var origin = kart.GlobalPosition;
        var nearby = intersections.Where(p => p.DistanceSquaredTo(origin) <= ReliefOriginRadius * ReliefOriginRadius)
            .OrderBy(p => p.DistanceSquaredTo(origin));
        int solves = 0;
        foreach (var from in nearby)
        {
            if (from.DistanceSquaredTo(origin) < 100 || IsStopOccupied(from)) continue;
            if (++solves > 10) break;
            if (RouteOffer(origin, from, 0, "", "", "", "").Metres > 215) continue;
            foreach (var to in intersections)
            {
                float distance = from.DistanceSquaredTo(to);
                if (distance < 80*80 || distance > 220*220 || IsStopOccupied(to)) continue;
                if (++solves > 10) return false;
                float length = RouteOffer(from, to, 0, "", "", "", "").Metres;
                if (length < 80 || length > 230) continue;
                PlaceOffer(from, to, ReliefPayout, "SAM", "STOP", "Repair run", "relief");
                _reliefZone = _activeZones.Find(z => z.Offer?.Beat == "relief");
                return ReliefAvailable;
            }
        }
        return false;
    }
}
