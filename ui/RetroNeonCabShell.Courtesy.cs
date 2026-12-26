using System;
using System.Collections.Generic;

public partial class RetroNeonCabShell
{
    private string _courtesyKey;
    private int _ordinaryRides;
    // Follow the passenger across retries and shifts in this session.
    private static readonly Dictionary<string, int> CourtesyVisits = new();
    private static readonly Dictionary<string, string[]> CourtesyLines = new()
    {
        ["coffee"] = new[]
        {
            "Easy on the coffee. Mina, sound crew.|Courtesy paid for tonight's show.|It's a benefit for their drivers.",
            "Steady. Coffee for the benefit.|We raised enough for six funerals.|Seven if we skip the opening act.",
            "Mina again. Don't spill this.|We got the drivers a dressing room.|First bathroom break since March."
        },
        ["regular"] = new[]
        {
            "Mina again. Last train's due.|Courtesy bought the naming rights.|It's the Courtesy Final Notice.",
            "Last train. Step on it.|They offered me a ride home.|I'd have to take two fares on the way."
        },
        ["photo"] = new[]
        {
            "Jo here. Slide for the camera.|I drive nights. I shoot days.|Mostly the same intersection.",
            "One slide. Get the billboard in.|That's my brother up there.|They still use his referral code.",
            "Slide here. That's Lee up ahead.|We got my brother's ad taken down.|Mum kept the bit with his smile."
        },
        ["drums"] = new[]
        {
            "Kit. Stop dead at the Steam Clock.|I'm recording a minute of silence.|Courtesy asked if I could do it in ten.",
            "Steam Clock. Stop on the mark.|They played my silence at the vigil.|Put a mattress ad halfway through."
        },
        ["local"] = new[]
        {
            "Sam here. I drive for Courtesy too.|My cab's in the shop.|They sent me a photo of it working.",
            "It's Sam. Got my cab back.|There's a little urn in the glove box.|I'm afraid to rate the last driver.",
            "Sam again. Found the urn's owner.|He's fine. Those were his brakes.|We split a cab to the hearing.",
            "Sam. We won the brake case.|Courtesy's paying for new pads.|You just have to stop by Thursday."
        }
    };

    private static string[] CourtesyStory(string key) =>
        key != null && CourtesyLines.TryGetValue(key, out var arc)
            ? arc[CourtesyVisits.GetValueOrDefault(key)].Split('|') : null;

    private static void AdvanceCourtesy(string key) =>
        CourtesyVisits[key] = (CourtesyVisits.GetValueOrDefault(key) + 1) % CourtesyLines[key].Length;

    private static string CourtesyReceipt(TaxiMode mode, bool cleared)
    {
        static string Clock(int seconds) => $"{seconds / 60:00}:{seconds % 60:00}";
        int shift = (int)(mode?.CourtesyShiftSeconds ?? 0);
        int aboard = (int)(mode?.CourtesyOccupiedSeconds ?? 0);
        int gap = shift - aboard;
        int variant = ((mode?.ShiftNumber ?? 1) - 1 + shift + aboard) % 3;
        string note = (cleared, gap >= 10, variant) switch
        {
            (true, true, 0) => $"Your {Clock(gap)} of freedom has been deducted from your life.",
            (true, true, 1) => $"We've logged {Clock(gap)} of family time. Say hi for us.",
            (true, true, _) => $"Your {Clock(gap)} break was split into convenient pieces.",
            (false, true, 1) => $"Your {Clock(gap)} search for work counts as a hobby.",
            (false, true, 2) => $"Bereavement leave used: {Clock(gap)}. Our condolences.",
            (false, true, _) => $"You took {Clock(gap)} of personal time. We hope it helped.",
            (true, false, _) => "You met your quota. We've corrected the quota.",
            _ => "Your appeal has been received and deeply regretted."
        };
        return $"COURTESY   /   SHIFT {Clock(shift)}   /   RIDER ABOARD {Clock(aboard)}\n{note}";
    }
}
