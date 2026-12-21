using System;

/// <summary>
/// Spending rules for persistent cab performance upgrades.
/// Tracks: Engine (0), Tires (1), Armor (2). Three ranks per track, 18 slots total (vehicle * 3 + track).
/// </summary>
public static class CabUpgradeRules
{
    public const int MaxLevel = 3;
    public const int TrackCount = 3;
    public const int Engine = 0;
    public const int Tires = 1;
    public const int Armor = 2;

    private static readonly int[] CostsByLevel = { 30, 70, 130 };

    public static int UpgradeCount => CabPerkRules.VehicleCount * TrackCount;

    private static bool IsValidSlot(int vehicle, int track)
        => vehicle >= 0 && vehicle < CabPerkRules.VehicleCount && track >= 0 && track < TrackCount;

    private static int Index(int vehicle, int track) => vehicle * TrackCount + track;

    public static int[] Normalize(int[] raw)
    {
        int size = Math.Max(UpgradeCount, raw?.Length ?? 0);
        int[] result = new int[size];
        if (raw == null)
            return result;

        for (int i = 0; i < raw.Length; i++)
            result[i] = Math.Clamp(raw[i], 0, MaxLevel);

        return result;
    }

    public static int Level(RunRecordManager.RunRecordData data, int vehicle, int track)
    {
        if (data?.CabUpgrades == null || !IsValidSlot(vehicle, track))
            return 0;

        int index = Index(vehicle, track);
        if ((uint)index >= (uint)data.CabUpgrades.Length)
            return 0;

        return Math.Clamp(data.CabUpgrades[index], 0, MaxLevel);
    }

    public static int Cost(int level)
    {
        if (level < 0 || level >= MaxLevel)
            return 0;

        return CostsByLevel[level];
    }

    /// <summary>Zero when all three tracks are complete or the vehicle is unknown.</summary>
    public static int NextCost(RunRecordManager.RunRecordData data, int vehicle)
    {
        if (data == null || !IsValidSlot(vehicle, 0)) return 0;
        int lowest = MaxLevel;
        for (int track = 0; track < TrackCount; track++)
            lowest = Math.Min(lowest, Level(data, vehicle, track));
        return Cost(lowest);
    }

    public static bool TryBuy(RunRecordManager.RunRecordData data, int vehicle, int track)
    {
        if (data == null || !IsValidSlot(vehicle, track))
            return false;

        int index = Index(vehicle, track);
        int level = Level(data, vehicle, track);
        int cost = Cost(level);
        if (cost <= 0 || data.Scrap < cost)
            return false;

        data.CabUpgrades = Normalize(data.CabUpgrades);
        data.Scrap -= cost;
        data.CabUpgrades[index] = level + 1;
        return true;
    }
}
