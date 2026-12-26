using Godot;
using System;

public partial class TaxiMode
{
    private Vector3 _previousVelocity, _entryHeading;
    private float _lastPanic, _peakPanic, _stress, _meterCooldown, _bestProgress;
    private int _lastHealth, _nextTick, _turnIndex, _missedTurns;
    private bool _firstTap, _secondTap, _gearRattle;
    private bool _approached, _reversed, _driftHeld, _released, _enteredTurn, _resolved;

    internal void QueueStop(FareOffer offer)
    {
        if (offer != null) _queuedStops.Add(offer.Destination);
    }

    private void BeginService(FareOffer offer)
    {
        _ride = offer;
        if (offer == null) return;
        _queuedStops.Remove(offer.Destination);
        if (offer.Beat is "drums" or "photo")
            foreach (var z in _activeZones)
                if (z.Offer?.Beat is "drums" or "photo") z.QueueFree();
        _resolved = _approached = _reversed = _driftHeld = _released = _enteredTurn = false;
        _stress = _lastPanic = _peakPanic = _meterCooldown = _bestProgress = RequestAmount = 0f;
        _firstTap = _secondTap = _gearRattle = false;
        _nextTick = 50;
        _missedTurns = 0;
        _lastHealth = GameManager.Instance.GetPlayerHealth(1);
        _previousVelocity = Vector3.Zero;
        RequestState = "OFFERED";
        DispatchCall = "";
        if (offer.Tip > 0) RequestsTaken++;
        ChooseTurn(0);
        SetupRainRoute(offer);
        AudioManager.Instance?.CurbLatch(false);
        GD.Print($"Dispatch board {offer.Beat}/{offer.Request} empty={_emptySeconds:F2}s");
        _emptySeconds = 0;
    }

    private void ChooseTurn(int from)
    {
        RequestTurn = Vector3.Zero;
        if (_ride.Request is not ("COFFEE" or "SLIDE")) return;
        var path = _ride.Route;
        for (int i = from; i + 1 < path.Length; i++)
        {
            Vector3 a = path[i] - (i == 0 ? _ride.Origin : path[i - 1]);
            Vector3 b = path[i + 1] - path[i];
            if (a.LengthSquared() < 4 || b.LengthSquared() < 4 || a.Normalized().Dot(b.Normalized()) >= 0.84f) continue;
            RequestTurn = path[i];
            _turnIndex = i;
            break;
        }
    }

    internal void FiredInCab()
    {
        if (_ride?.Request == "QUIET") ResolveRequest(false);
    }

    private void ResolveRequest(bool success)
    {
        if (RequestState != "OFFERED" || _ride == null || _ride.Tip == 0) return;
        RequestState = success ? "EARNED" : "MISSED";
        RequestTurn = Vector3.Zero;
        if (success) RequestAmount = 1;
        if (success && _ride.Request == "SLIDE")
        {
            AudioManager.Instance?.RiderDetail("SLIDE");
            RetroNeonCabShell.Instance?.KeepRidePhoto(_ride.Rider);
        }
        else AudioManager.Instance?.RequestAccent(success);
    }

    private void UpdateService(float dt)
    {
        if (!DispatchEnabled) return;
        if (_ride == null)
        {
            _emptySeconds += dt;
            if (_hailDelay > 0 && (_hailDelay -= dt) <= 0)
                AudioManager.Instance?.HailFrom(_nextHail);
            return;
        }
        Kart cab = GameManager.Instance?.GetKart(1);
        if (!IsInstanceValid(cab) || !cab.ActivePassenger.HasValue) return;
        if (RainShift) UpdateRainRoute(cab);
        var pos = cab.GlobalPosition;
        var velocity = cab.LinearVelocity;
        Vector3 forward = cab.GlobalBasis.Z.Normalized();
        float along = velocity.Dot(forward);
        float remaining = pos.DistanceTo(_ride.Destination);
        // Project onto the quoted route. Doubling back over a paid segment cannot wind the meter.
        float progress = 0f, nearest = float.MaxValue, covered = 0f;
        Vector3 start = _ride.Origin;
        foreach (var end in _ride.Route)
        {
            Vector3 leg = end - start;
            float length = leg.Length();
            if (length < 0.01f) continue;
            float fraction = Mathf.Clamp((pos - start).Dot(leg) / (length * length), 0, 1);
            float distanceSq = pos.DistanceSquaredTo(start + leg * fraction);
            if (distanceSq < nearest)
            {
                nearest = distanceSq;
                progress = covered + fraction * length;
            }
            covered += length;
            start = end;
        }
        _bestProgress = Math.Max(_bestProgress, progress);
        _meterCooldown -= dt;
        if (_bestProgress >= _nextTick)
        {
            _nextTick = 50 * (1 + (int)(_bestProgress / 50));
            if (_meterCooldown <= 0) { AudioManager.Instance?.MeterTick(); _meterCooldown = 1; }
        }
        _peakPanic = Mathf.Max(_peakPanic, cab.PanicMeter);
        int health = GameManager.Instance.GetPlayerHealth(1);
        bool impact = _lastHealth - health >= 8 || cab.PanicMeter - _lastPanic >= 15f;
        _lastHealth = health;
        _lastPanic = cab.PanicMeter;
        if (RequestState != "OFFERED") return;
        float lateral = Mathf.Abs((velocity - _previousVelocity).Dot(cab.GlobalBasis.X)) / Mathf.Max(dt, 0.001f);
        _previousVelocity = velocity;
        _stress = Mathf.Clamp(_stress + dt * (lateral > 31 && along > 6 ? 1.9f : -0.7f), 0f, 1f);
        switch (_ride.Request)
        {
            case "STOP":
                if (_ride.Beat == "drums" && remaining < 14)
                {
                    if (!_firstTap) { _firstTap = true; AudioManager.Instance?.RiderDetail("STOP"); }
                    else if (!_secondTap && remaining < 5 && along < 7)
                    {
                        _secondTap = true;
                        AudioManager.Instance?.RiderDetail("STOP", true);
                    }
                }
                if (remaining < 12) _approached = true;
                if (_approached && (along < -0.9f || remaining > 15))
                {
                    _reversed = true;
                    ResolveRequest(false);
                }
                RequestAmount = Mathf.Clamp(1 - remaining / 15, 0, 1);
                break;
            case "RUSH":
                RequestAmount = Mathf.Clamp((float)_fareSeconds / RushDeadline, 0, 1);
                if (_peakPanic >= 25 || _fareSeconds > RushDeadline) ResolveRequest(false);
                break;
            case "ESCAPE":
                RequestAmount = _peakPanic / 25f;
                if (_peakPanic >= 25) ResolveRequest(false);
                break;
            case "GEAR": case "CAKE":
                if (!_gearRattle && impact && _ride.Request == "GEAR")
                {
                    _gearRattle = true;
                    AudioManager.Instance?.RiderDetail("GEAR");
                }
                RequestAmount = Mathf.Max(_stress, _peakPanic / 40);
                if (impact || _peakPanic >= 40 || (_ride.Request == "CAKE" && _stress >= 1)) ResolveRequest(false);
                break;
            case "COFFEE": case "SLIDE":
                if (RequestTurn == Vector3.Zero) break;
                float gap = pos.DistanceTo(RequestTurn);
                bool coffee = _ride.Request == "COFFEE";
                RequestAmount = coffee ? _stress : _released ? 0.85f : _driftHeld ? 0.6f : 0;
                if (coffee && (impact || _stress >= 1)) { ResolveRequest(false); break; }
                if (gap < 27 && !_enteredTurn)
                {
                    _enteredTurn = true;
                    _entryHeading = forward;
                }
                if (!_enteredTurn) break;
                if (!_driftHeld && cab.CurrentDriftPhase == Kart.DriftPhase.Holding && along > 4)
                {
                    _driftHeld = true;
                    if (!coffee) RetroNeonCabShell.Instance?.QueueRidePhoto();
                }
                if (_driftHeld && cab.CurrentDriftPhase == Kart.DriftPhase.None) _released = true;
                var exit = (_ride.Route[_turnIndex + 1] - RequestTurn).Normalized();
                if (!impact && (coffee || _released) && (pos - RequestTurn).Dot(exit) > 5
                    && forward.Dot(exit) > 0.78f && forward.Dot(_entryHeading) < 0.91f && along > 3
                    && Mathf.Abs(velocity.Dot(cab.GlobalBasis.X)) < 4 && progress > 10)
                    ResolveRequest(true);
                else if (gap > 43 || impact)
                {
                    _enteredTurn = _driftHeld = _released = false;
                    ChooseTurn(_turnIndex + 1);
                    if (++_missedTurns > 1 || RequestTurn == Vector3.Zero) ResolveRequest(false);
                }
                break;
        }
    }

    internal int SettleService(Kart cab, FareOffer offer)
    {
        if (offer == null || offer != _ride || _resolved || offer.Tip == 0) return 0;
        _resolved = true;
        if (RequestState == "OFFERED")
            ResolveRequest(offer.Request switch
            {
                "STOP" => !_reversed && _approached && cab.GlobalPosition.DistanceTo(offer.Destination) <= 3.2f,
                "COFFEE" or "SLIDE" => false,
                _ => true
            });
        bool earned = RequestState == "EARNED";
        if (offer.Beat == "rush" && RushPending)
        {
            if (earned) _currentCashQuota -= RushSurcharge;
            RushPending = false;
        }
        if (earned) RequestsMade++;
        if (earned && offer.Request == "SLIDE") PhotoStamp = true;
        AudioManager.Instance?.CurbLatch(earned && offer.Request == "STOP");
        return (earned ? offer.Tip : 0) + RainBonus;
    }

    private void PrintDispatchReceipt(FareOffer fare, GameManager.FarePayoutBreakdown pay, float panic)
    {
        if (fare == null || fare != _ride) return;
        int tip = RequestState == "EARNED" ? fare.Tip : 0;
        int extra = pay.FinalPayout - pay.BaseFare - tip - RainBonus;
        string adjustments = extra == 0 ? "" : $"  {extra:+0;-0} net";
        if (RainBonus > 0) adjustments += $"  +${RainBonus} EXPRESS";
        DispatchReceipt = $"Base ${pay.BaseFare}  +${tip} {fare.Request}{adjustments}  =  ${pay.FinalPayout}";
        if (fare.Beat == "rush") DispatchReceipt += tip > 0 ? "\nRUSH MET  •  $150 quota waived" : "\nRUSH MISSED  •  +$150 quota";
        GD.Print($"Dispatch paid {fare.Beat}/{fare.Request} {RequestState} peak={_peakPanic:F1} panic={panic:F1} seconds={_fareSeconds:F2} {DispatchReceipt}");
        AdvanceStory(fare, pay.FinalPayout);
    }
}
