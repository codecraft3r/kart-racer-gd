using System;

public static class FareRules
{
    public readonly record struct Payout(int Base, int Clean, int Tip, int Penalty, int Total);

    public static Payout Calculate(int distance, int passengers, int tip, float panic, bool vip, bool thrill)
        => Calculate(distance, passengers, tip, panic, vip, thrill, 0, 1.0f);

    public static Payout Calculate(int distance, int passengers, int tip, float panic, bool vip, bool thrill, int brawlEvents, float rescuedMultiplier = 1.0f)
        => CalculateWithModifiers(distance, passengers, tip, panic, vip, thrill, brawlEvents, rescuedMultiplier, 1.0f, 2.0f, 1.0f, 0.0f);

    public static int DriftTip(int tip, bool thrill, float multiplier)
        => thrill ? (int)MathF.Round(tip * MathF.Max(1.0f, multiplier)) : tip;

    // Quote-only base (gross) share: same inputs/multipliers as AwardFarePayout.Base, no side effects.
    public static int QuoteBaseFare(int distance, int passengers, bool vip, bool golden, float rescuedMultiplier, float fareBaseMultiplier, int routePrice = 0)
        => CalculateWithModifiers(distance, passengers, 0, 0f, vip, false, 0, rescuedMultiplier, fareBaseMultiplier, 1.0f, 1.0f, 0.0f, golden, routePrice).Base;

    public static Payout CalculateWithModifiers(
        int distance,
        int passengers,
        int tip,
        float panic,
        bool vip,
        bool thrill,
        int brawlEvents,
        float rescuedMultiplier,
        float fareBaseMultiplier,
        float thrillTipMultiplier,
        float vipCleanBonusMultiplier,
        float battleScarredTipRate,
        bool golden = false, int routePrice = 0)
    {
        float rescuedMult = MathF.Max(1.0f, rescuedMultiplier);
        float baseMult = MathF.Max(0.1f, fareBaseMultiplier);
        int rate = routePrice > 0 ? routePrice : (distance switch { 1 => 150, 2 => 300, _ => 50 }) * passengers;
        int gross = (int)MathF.Round(rate * rescuedMult * baseMult);
        int clean = panic < 25f
            ? (int)MathF.Round(gross * 0.1f * (vip ? MathF.Max(1.0f, vipCleanBonusMultiplier) : 1.0f))
            : 0;
        int deduction = (int)MathF.Round(gross * 0.4f * (panic / 100f));
        if (vip) gross = (int)MathF.Round(gross * 1.5f);
        int brawlTip = thrill ? Math.Clamp(brawlEvents, 0, ProgressionRules.ThrillBrawlMaxEvents) * ProgressionRules.ThrillBrawlTipPerEvent : 0;
        int scaledStyleTip = DriftTip(tip, thrill, thrillTipMultiplier);
        int scarTip = battleScarredTipRate > 0.0f ? (int)MathF.Round(gross * MathF.Max(0.0f, battleScarredTipRate)) : 0;
        int totalTip = scaledStyleTip + brawlTip + scarTip;
        // Double the settled line items, including the minimum, so the receipt always
        // matches exactly twice what this same trip would have paid a regular fare.
        int total = Math.Max(10, gross + clean + totalTip - deduction);
        return golden
            ? new(gross * 2, clean * 2, totalTip * 2, deduction * 2, total * 2)
            : new(gross, clean, totalTip, deduction, total);
    }
}
