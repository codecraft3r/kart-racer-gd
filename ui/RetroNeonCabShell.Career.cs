using Godot;
using System;
using System.Globalization;

public partial class RetroNeonCabShell
{
    private static readonly string[] CareerCabNames =
    {
        "NEON CAB",
        "CITY TAXI",
        "SPORT SEDAN",
        "FUTURE RACER",
        "LUXURY SUV",
        "CROWN VIC"
    };

    private static readonly string[] UpgradeTrackNames = { "ENG", "TIRE", "ARMOR" };

    internal string CareerTip(int vehicle, bool highway)
    {
        RunRecordManager.RunRecordData records = RunRecordManager.Load();
        ProgressionRules.RunProgressionSummary summary = highway
            ? EndlessRoadMode.Instance?.LastProgressionSummary ?? default
            : TaxiMode.Instance?.LastProgressionSummary ?? default;

        if (records.TrackedKit >= 0 && records.TrackedKit < CabPerkRules.VehicleCount * CabUpgradeRules.TrackCount)
        {
            int cab = records.TrackedKit / CabUpgradeRules.TrackCount;
            int part = records.TrackedKit % CabUpgradeRules.TrackCount;
            int need = CabUpgradeRules.Cost(CabUpgradeRules.Level(records, cab, part)) - records.Scrap;
            string name = $"{CabName(cab)} {UpgradeTrackNames[part]}";
            return need <= 0 ? $"{name} READY  /  FIT IN GARAGE"
                : $"{name}  /  {need} SCRAP LEFT  •  {need * 40:N0} m ON ROAD";
        }

        string unlockedCab = JustUnlockedCabTip(vehicle, records, summary);
        if (!string.IsNullOrEmpty(unlockedCab))
            return TrimTip(unlockedCab);

        string affordablePart = NextAffordablePartTip(vehicle, records);
        if (!string.IsNullOrEmpty(affordablePart))
            return TrimTip(affordablePart);

        if (!highway && records.Scrap < 30) return "TRY 1,200 M ON ROAD FOR YOUR FIRST PART";
        string permitTarget = PermitTargetTip(records);
        if (!string.IsNullOrEmpty(permitTarget))
            return TrimTip(permitTarget);

        string cabTarget = NextCabTargetTip(records);
        if (!string.IsNullOrEmpty(cabTarget))
            return TrimTip(cabTarget);

        return TrimTip("MAXED OUT. CHASE A CLEANER RUN.");
    }

    private static string JustUnlockedCabTip(int selectedVehicle, RunRecordManager.RunRecordData records, ProgressionRules.RunProgressionSummary summary)
    {
        if (!summary.RankedUp)
            return string.Empty;

        int bestCash = records?.HighestTotalCash ?? 0;
        int bestDist = records?.BestEndlessDistance ?? 0;
        int newRank = summary.NewRank;
        int oldRank = summary.OldRank;
        for (int i = 0; i < CabPerkRules.VehicleCount; i++)
        {
            if (i == Mathf.Clamp(selectedVehicle, 0, CabPerkRules.VehicleCount - 1))
                continue;
            bool now = CabPerkRules.CheckVehicleUnlock(i, bestCash, bestDist, newRank);
            bool before = CabPerkRules.CheckVehicleUnlock(i, bestCash, bestDist, oldRank);
            if (now && !before)
                return $"NEW CAB: {CabName(i)}! {CabPerkRules.GetPerk(i).PerkName}";
        }

        int selected = Mathf.Clamp(selectedVehicle, 0, CabPerkRules.VehicleCount - 1);
        bool selectedNow = CabPerkRules.CheckVehicleUnlock(selected, bestCash, bestDist, newRank);
        bool selectedBefore = CabPerkRules.CheckVehicleUnlock(selected, bestCash, bestDist, oldRank);
        if (selectedNow && !selectedBefore)
            return $"UNLOCKED {CabName(selected)}! {CabPerkRules.GetPerk(selected).PerkName}";

        return string.Empty;
    }

    private static string NextAffordablePartTip(int vehicle, RunRecordManager.RunRecordData records)
    {
        if (records == null)
            return string.Empty;
        int cab = Mathf.Clamp(vehicle, 0, CabPerkRules.VehicleCount - 1);
        int bestTrack = -1;
        int bestCost = int.MaxValue;
        int bestLevel = 0;
        for (int track = 0; track < CabUpgradeRules.TrackCount; track++)
        {
            int level = CabUpgradeRules.Level(records, cab, track);
            int cost = CabUpgradeRules.Cost(level);
            if (cost <= 0 || records.Scrap < cost)
                continue;
            if (cost < bestCost)
            {
                bestCost = cost;
                bestTrack = track;
                bestLevel = level;
            }
        }

        if (bestTrack < 0)
            return string.Empty;

        return $"BUY {UpgradeTrackNames[bestTrack]} MK{bestLevel + 1}  /  {bestCost} SCRAP";
    }

    private static string PermitTargetTip(RunRecordManager.RunRecordData records)
    {
        if (records == null)
            return string.Empty;

        PermitCatalog.PermitDef? affordable = null;
        PermitCatalog.PermitDef? rankLocked = null;
        PermitCatalog.PermitDef? scrapLocked = null;
        foreach (PermitCatalog.PermitDef permit in PermitCatalog.All)
        {
            if (RunRecordManager.HasPermit(records, permit.Id))
                continue;
            if (PermitCatalog.CanUnlock(permit.Id, records.DispatchRank, records.Scrap, records.UnlockedPermits))
            {
                affordable = permit;
                break;
            }
            if (records.DispatchRank < permit.RequiredRank)
            {
                rankLocked ??= permit;
            }
            else if (records.Scrap < permit.ScrapCost)
            {
                scrapLocked ??= permit;
            }
        }

        if (affordable.HasValue)
        {
            PermitCatalog.PermitDef p = affordable.Value;
            return $"BUY {PermitShortName(p)} {p.ScrapCost}S {PermitEffect(p)}";
        }
        if (scrapLocked.HasValue)
        {
            PermitCatalog.PermitDef p = scrapLocked.Value;
            int need = Math.Max(0, p.ScrapCost - records.Scrap);
            return $"SAVE {need}S FOR {PermitShortName(p)} {PermitEffect(p)}";
        }
        if (rankLocked.HasValue)
        {
            PermitCatalog.PermitDef p = rankLocked.Value;
            return $"RANK {p.RequiredRank} FOR {PermitShortName(p)} {PermitEffect(p)}";
        }

        return string.Empty;
    }

    private static string NextCabTargetTip(RunRecordManager.RunRecordData records)
    {
        if (records == null)
            return string.Empty;
        int next = VehicleUnlocks.NextLocked(records);
        if (next < 0)
            return string.Empty;

        var rule = CabPerkRules.GetUnlockRule(next);
        string req = rule.RequiredRank > 1 && (rule.RequiredCash > 0 || rule.RequiredEndlessDistance > 0)
            ? rule.Description
            : rule.RequiredRank > 1
                ? $"RANK {rule.RequiredRank}"
                : rule.RequiredEndlessDistance > 0
                    ? $"{rule.RequiredEndlessDistance}M ROAD"
                    : $"${rule.RequiredCash:N0}";
        return $"GOAL {CabName(next)}: {req}";
    }

    internal string RoadChallengeText(EndlessRoadMode road)
    {
        if (road == null)
            return "PAIN TAXI ROAD PTX-0 seed 0";

        int vehicle = _kart != null && GodotObject.IsInstanceValid(_kart)
            ? Mathf.Clamp(_kart.VehicleOption, 0, CabPerkRules.VehicleCount - 1)
            : Mathf.Clamp(_selectedVehicleOption, 0, CabPerkRules.VehicleCount - 1);
        RunRecordManager.RunRecordData records = RunRecordManager.Load();
        string loadout = _stockRoad ? "stock" : BuildLoadoutCode(records, vehicle);
        int meters = Math.Max(0, Mathf.RoundToInt(road.DistanceMeters));
        int points = Math.Max(0, road.Score);
        string split = road.SplitMeters > 0
            ? FormattableString.Invariant($" split {road.SplitMeters}m {road.SplitSeconds:0.00}s{FormatSplitDelta(road)}")
            : string.Empty;

        return $"PAIN TAXI ROAD {BuildRoadShareCode(road.RunSeed)} seed {road.RunSeed} cab {CabName(vehicle)} {loadout} {meters}m {points}pts{split}";
    }

    public bool TryStartSharedRoad(string input)
    {
        if (!TryParseSharedRoadSeed(input, out int seed))
            return false;
        if (IsNetworked() || _currentScreen != ShellScreen.Main)
            return false;

        SetSharedSplit(input);
        _friendPoints = 0;
        foreach (string token in input.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (token.EndsWith("pts", StringComparison.OrdinalIgnoreCase)
                && int.TryParse(token[..^3], out int score) && score > 0) _friendPoints = score;
        _stockRoad = true;
        StartEndlessRoadWithSeed(seed);
        return true;
    }

    internal static string BuildRoadShareCode(int seed)
    {
        int safeSeed = Math.Max(0, seed);
        return "PTX-" + safeSeed.ToString(CultureInfo.InvariantCulture);
    }

    internal static bool TryParseSharedRoadSeed(string input, out int seed)
    {
        seed = 0;
        if (string.IsNullOrWhiteSpace(input))
            return false;

        string trimmed = input.Trim();
        string token = trimmed;
        int ptx = trimmed.IndexOf("PTX-", StringComparison.OrdinalIgnoreCase);
        if (ptx >= 0)
        {
            int start = ptx + 4;
            int end = start;
            while (end < trimmed.Length && char.IsDigit(trimmed[end]))
                end++;
            token = trimmed.Substring(start, end - start);
        }

        if (!int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed) || parsed <= 0)
            return false;

        seed = parsed;
        return true;
    }

    private static string BuildLoadoutCode(RunRecordManager.RunRecordData records, int vehicle)
    {
        if (records == null)
            return "stock";
        int e = CabUpgradeRules.Level(records, vehicle, CabUpgradeRules.Engine);
        int t = CabUpgradeRules.Level(records, vehicle, CabUpgradeRules.Tires);
        int a = CabUpgradeRules.Level(records, vehicle, CabUpgradeRules.Armor);
        if (e == 0 && t == 0 && a == 0)
            return "stock";
        return $"E{e}T{t}A{a}";
    }

    private static string FormatSplitDelta(EndlessRoadMode road)
    {
        if (road == null || !road.HasSplitReference)
            return string.Empty;
        float delta = road.SplitDelta;
        string sign = delta > 0f ? "+" : string.Empty;
        return $" ({sign}{delta:0.00})";
    }

    private static string PermitShortName(PermitCatalog.PermitDef permit)
    {
        return permit.DistrictIndex switch
        {
            1 => "HARBOR",
            2 => "DOCKS",
            3 => "RINGWAY",
            _ => "PERMIT"
        };
    }

    private static string PermitEffect(PermitCatalog.PermitDef permit)
    {
        return permit.DistrictIndex switch
        {
            1 => "+20% fares",
            2 => "+25% fares",
            3 => "+35% fares",
            _ => "fares up"
        };
    }

    private static string CabName(int vehicle)
    {
        int index = Mathf.Clamp(vehicle, 0, CareerCabNames.Length - 1);
        return CareerCabNames[index];
    }

    private static string TrimTip(string tip)
    {
        if (string.IsNullOrWhiteSpace(tip))
            return "KEEP DRIVING.";
        string clean = tip.Trim();
        return clean.Length <= 64 ? clean : clean.Substring(0, 64);
    }
}
