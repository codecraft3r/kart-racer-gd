using Godot;
using System;
using System.Collections.Generic;

public partial class CityMilestoneProbe : RefCounted
{
    private static GameManager.CustomerData Fare(
        GameManager.CustomerDistance distance,
        GameManager.CustomerWealth wealth,
        GameManager.CustomerArchetype archetype,
        int districtIndex)
    {
        return new GameManager.CustomerData
        {
            Distance = distance,
            Wealth = wealth,
            Archetype = archetype,
            MaxAcceptableDamage = 100,
            GroupSize = 1,
            LoadTime = 0.5f,
            IsGolden = false,
            RescuedMultiplier = 0f,
            DistrictIndex = districtIndex
        };
    }

    private static void Check(List<string> failures, bool ok, string label)
    {
        if (ok)
            GD.Print("PASS: " + label);
        else
            failures.Add(label);
    }

    private static bool HasAchievement(string id)
    {
        var data = RunRecordManager.Load();
        return data.UnlockedAchievements != null && data.UnlockedAchievements.Contains(id);
    }

    private static int DispatchXp() => RunRecordManager.Load().DispatchXp;
    private static int Scrap() => RunRecordManager.Load().Scrap;

    private static TaxiMode FindMode(Node scene) => scene.FindChild("TaxiMode", true, false) as TaxiMode;
    private static GameManager FindManager(Node scene) => scene.FindChild("GameManager", true, false) as GameManager;
    private static Kart FindKart(Node scene) => scene.FindChild("Kart", true, false) as Kart;

    private static void DeliverFareViaPayout(TaxiMode mode, GameManager gm, Kart kart, GameManager.CustomerData customer)
    {
        // Real game methods: board passenger, register active fare timer/destination, then award payout.
        kart.BoardPassenger(customer);
        mode.OnPassengerBoarded(1, customer);
        gm.AwardFarePayout(1);
        mode.ClearActiveFare(1, false);
    }

    private static void CompleteShift(TaxiMode mode)
    {
        mode.AddCashScore(1, Math.Max(1, mode.CurrentCashQuota - mode.GetScore(1)));
    }

    public string[] RunCityMilestoneChecks(Node scene)
    {
        var failures = new List<string>();
        TaxiMode mode = FindMode(scene);
        GameManager gm = FindManager(scene);
        Kart kart = FindKart(scene);

        Check(failures, mode != null, "TaxiMode found");
        Check(failures, gm != null, "GameManager found");
        Check(failures, kart != null, "player kart found");
        if (mode == null || gm == null || kart == null)
            return failures.ToArray();

        // Run was started by the GDScript harness (isolated profile, countdown 0).
        Check(failures, mode.EndlessRunActive, "endless run active");
        Check(failures, mode.Phase == TaxiMode.MatchPhase.Active, "shift 1 active");
        Check(failures, mode.ShiftNumber == 1, "shift 1 number");
        Check(failures, mode.MatchActive, "match active");

        // Rookie shift 1: no unwanted awards before/after a plain shift clear.
        string[] cityRunAwards = {
            "white_glove", "zero_pit_ironman", "drift_king", "speed_demon",
            "demolition_dispatch", "bounty_hunter", "cop_breaker", "window_justice",
            "district_tour", "shift_five_legend"
        };
        foreach (string id in cityRunAwards)
            Check(failures, !HasAchievement(id), $"rookie start: {id} not unlocked");

        // A normal non-VIP near fare (district 0) should not unlock city milestones.
        DeliverFareViaPayout(mode, gm, kart, Fare(
            GameManager.CustomerDistance.Near,
            GameManager.CustomerWealth.Low,
            GameManager.CustomerArchetype.Standard,
            (int)DistrictRules.DistrictId.Downtown));
        Check(failures, !HasAchievement("white_glove"), "plain fare does not unlock white_glove");
        Check(failures, !HasAchievement("speed_demon"), "plain near fare does not unlock speed_demon");
        Check(failures, !HasAchievement("district_tour"), "single district does not unlock district_tour");

        // Complete shift 1 with no repairs. zero_pit_ironman requires 3 cleared shifts.
        CompleteShift(mode);
        Check(failures, mode.Phase == TaxiMode.MatchPhase.Intermission, "shift 1 cleared to intermission");
        Check(failures, mode.ShiftNumber == 1, "intermission reports cleared shift 1");
        foreach (string id in cityRunAwards)
            Check(failures, !HasAchievement(id), $"after shift 1: {id} still locked");

        // Shift 2: prove strict white-glove threshold and district tour.
        gm.ContinueSoloSession();
        Check(failures, mode.Phase == TaxiMode.MatchPhase.Active, "shift 2 active");
        Check(failures, mode.ShiftNumber == 2, "shift 2 number");

        // Clean VIP #1 (panic 0 via BoardPassenger) in Downtown.
        DeliverFareViaPayout(mode, gm, kart, Fare(
            GameManager.CustomerDistance.Near,
            GameManager.CustomerWealth.High,
            GameManager.CustomerArchetype.VIP,
            (int)DistrictRules.DistrictId.Downtown));

        // Negative threshold: VIP with panic exactly 10.0 is NOT < 10.0, so it must not count
        // toward white_glove. (It does count as a "clean VIP" stat since panic < 25.)
        var borderlineVip = Fare(
            GameManager.CustomerDistance.Moderate,
            GameManager.CustomerWealth.High,
            GameManager.CustomerArchetype.VIP,
            (int)DistrictRules.DistrictId.Downtown);
        mode.RecordFareDelivered(1, borderlineVip, default, 10.0f);
        Check(failures, !HasAchievement("white_glove"), "VIP with panic 10.0 does not unlock white_glove");

        // Negative speed case: Far fare but no active fare timer (-1) should not award speed_demon.
        var farNoTimer = Fare(
            GameManager.CustomerDistance.Far,
            GameManager.CustomerWealth.High,
            GameManager.CustomerArchetype.Standard,
            (int)DistrictRules.DistrictId.Harbor);
        mode.RecordFareDelivered(1, farNoTimer, default, 0.0f);
        Check(failures, !HasAchievement("speed_demon"), "far fare without active timer does not unlock speed_demon");

        // Speed demon positive: Far fare with active timer (OnPassengerBoarded sets timer to 0).
        // Delivered immediately via payout path, so elapsed time is < 22s.
        DeliverFareViaPayout(mode, gm, kart, Fare(
            GameManager.CustomerDistance.Far,
            GameManager.CustomerWealth.High,
            GameManager.CustomerArchetype.VIP,
            (int)DistrictRules.DistrictId.Harbor));

        // District coverage + clean VIP #2 (Docks) and #3 (Ringway).
        DeliverFareViaPayout(mode, gm, kart, Fare(
            GameManager.CustomerDistance.Moderate,
            GameManager.CustomerWealth.High,
            GameManager.CustomerArchetype.VIP,
            (int)DistrictRules.DistrictId.Docks));
        Check(failures, !HasAchievement("white_glove"), "2 clean VIPs still below white_glove threshold");

        DeliverFareViaPayout(mode, gm, kart, Fare(
            GameManager.CustomerDistance.Moderate,
            GameManager.CustomerWealth.High,
            GameManager.CustomerArchetype.VIP,
            (int)DistrictRules.DistrictId.Ringway));

        // Complete shift 2 (no repairs). This banks progression and evaluates city achievements.
        CompleteShift(mode);
        Check(failures, mode.Phase == TaxiMode.MatchPhase.Intermission, "shift 2 cleared to intermission");
        Check(failures, HasAchievement("white_glove"), "3 clean VIPs unlock white_glove");
        Check(failures, HasAchievement("district_tour"), "all 4 districts unlock district_tour");
        Check(failures, HasAchievement("speed_demon"), "fast far fare unlocks speed_demon");
        Check(failures, !HasAchievement("zero_pit_ironman"), "2 shifts without repairs do not unlock zero_pit_ironman");
        Check(failures, !HasAchievement("shift_five_legend"), "2 shifts do not unlock shift_five_legend");

        // Shift 3: clear without repairs => zero_pit_ironman.
        gm.ContinueSoloSession();
        Check(failures, mode.ShiftNumber == 3, "shift 3 number");
        CompleteShift(mode);
        Check(failures, mode.Phase == TaxiMode.MatchPhase.Intermission, "shift 3 cleared to intermission");
        Check(failures, HasAchievement("zero_pit_ironman"), "3 shifts without repairs unlock zero_pit_ironman");

        // Shifts 4-5: prove 5-shift legend and no double XP on flush.
        gm.ContinueSoloSession();
        Check(failures, mode.ShiftNumber == 4, "shift 4 number");
        CompleteShift(mode);
        Check(failures, mode.Phase == TaxiMode.MatchPhase.Intermission, "shift 4 cleared");
        Check(failures, !HasAchievement("shift_five_legend"), "4 shifts do not unlock shift_five_legend");

        gm.ContinueSoloSession();
        Check(failures, mode.ShiftNumber == 5, "shift 5 number");
        CompleteShift(mode);
        Check(failures, mode.Phase == TaxiMode.MatchPhase.Intermission, "shift 5 cleared");
        Check(failures, HasAchievement("shift_five_legend"), "5 shifts unlock shift_five_legend");

        int xpAfterShift5 = DispatchXp();
        int scrapAfterShift5 = Scrap();
        mode.FlushRunProgressionOnExit();
        int xpAfterFlush1 = DispatchXp();
        int scrapAfterFlush1 = Scrap();
        mode.FlushRunProgressionOnExit();
        int xpAfterFlush2 = DispatchXp();
        int scrapAfterFlush2 = Scrap();

        Check(failures, xpAfterFlush1 == xpAfterShift5, "first flush after banked shifts does not double XP");
        Check(failures, scrapAfterFlush1 == scrapAfterShift5, "first flush after banked shifts does not double scrap");
        Check(failures, xpAfterFlush2 == xpAfterFlush1, "second flush does not double XP");
        Check(failures, scrapAfterFlush2 == scrapAfterFlush1, "second flush does not double scrap");

        // Sanity: achievements remain unlocked (no accidental removal / dedupe issues).
        Check(failures, HasAchievement("white_glove"), "white_glove remains unlocked");
        Check(failures, HasAchievement("district_tour"), "district_tour remains unlocked");
        Check(failures, HasAchievement("speed_demon"), "speed_demon remains unlocked");
        Check(failures, HasAchievement("zero_pit_ironman"), "zero_pit_ironman remains unlocked");
        Check(failures, HasAchievement("shift_five_legend"), "shift_five_legend remains unlocked");

        return failures.ToArray();
    }

    // Negative case: a paid repair during a 3-shift clear must block zero_pit_ironman.
    public string[] RunPaidRepairBlocksIronman(Node scene)
    {
        var failures = new List<string>();
        TaxiMode mode = FindMode(scene);
        GameManager gm = FindManager(scene);
        Kart kart = FindKart(scene);
        if (mode == null || gm == null || kart == null)
        {
            failures.Add("scene missing TaxiMode/GameManager/Kart");
            return failures.ToArray();
        }

        Check(failures, mode.EndlessRunActive && mode.Phase == TaxiMode.MatchPhase.Active, "repair-negative run active");
        Check(failures, !HasAchievement("zero_pit_ironman"), "zero_pit_ironman locked before repair-negative run");

        // Shift 1 clear.
        CompleteShift(mode);
        Check(failures, mode.Phase == TaxiMode.MatchPhase.Intermission, "repair-negative shift 1 cleared");
        gm.ContinueSoloSession();

        // Record a real paid repair event (existing game method) during shift 2.
        mode.RecordPaidRepair(1);
        CompleteShift(mode);
        Check(failures, mode.Phase == TaxiMode.MatchPhase.Intermission, "repair-negative shift 2 cleared");
        gm.ContinueSoloSession();

        // Shift 3 clear with repair already used.
        CompleteShift(mode);
        Check(failures, mode.Phase == TaxiMode.MatchPhase.Intermission, "repair-negative shift 3 cleared");
        Check(failures, !HasAchievement("zero_pit_ironman"), "paid repair blocks zero_pit_ironman");

        return failures.ToArray();
    }
}
