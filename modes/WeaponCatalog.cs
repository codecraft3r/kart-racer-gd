using System;
using System.Collections.Generic;
using System.Text.Json;

/// <summary>
/// Pure-C# craftable Special weapon definitions, Mk.II upgrade costs, and stats
/// shared between Godot and WASM. Zero Godot dependency.
/// </summary>
public static class WeaponCatalog
{
    public const int AmmoReloadCost = 60;
    public const int HarborFareNeonCells = 15;
    public const int HarborPickupNeonCells = 10;
    public const int BoostPickupNeonCells = 5;
    public const int HighwayBoostNeonCells = 6;
    public const int HighwayWaterfrontNeonBonus = 20;
    public const int GunnerTechDrop = 15;
    public const int InterceptorTechDrop = 30;
    public const int RingwayFareTech = 20;
    public const int Shift3ClearTech = 25;
    public const int HighwayMilestoneTech = 25;
    public const int HarpoonCashBountyMk1 = 75;
    public const int HarpoonCashBountyMk2 = 110;
    public const int HarpoonScrapBounty = 15;

    public readonly record struct WeaponDef(
        string Id,
        string Name,
        string DropHint,
        int CraftScrap,
        int CraftNeon,
        int CraftTech,
        int UpgradeScrap,
        int UpgradeNeon,
        int UpgradeTech,
        int AmmoMk1,
        int AmmoMk2,
        int DamageMk1,
        int DamageMk2,
        float Range,
        float CooldownSeconds);

    public static readonly WeaponDef[] Craftables =
    {
        new("oil_slick", "OIL SLICK DROPPER", "Scrap: Enforcers/Docks  /  Neon: Harbor", 100, 40, 0, 150, 0, 60, 4, 6, 20, 25, 3.2f, 0.45f),
        new("emp_horn", "EMP HORN", "Scrap: Docks  /  Neon: Harbor/Highway", 80, 90, 0, 0, 120, 80, 3, 4, 30, 35, 11.0f, 0.55f),
        new("side_flak", "CURBSIDE SPECIAL", "Scrap: Docks  /  Tech: Gunners/Ringway", 140, 0, 60, 200, 0, 120, 6, 9, 35, 45, 24.0f, 0.35f),
        new("magnet_harpoon", "BOUNTY HARPOON", "Neon: Harbor  /  Tech: Gunners/Interceptors", 0, 100, 100, 0, 160, 160, 3, 4, 25, 35, 32.0f, 0.50f),
    };

    // Canonical IDs for the eight design weapons/gadgets (section 5) plus legacy aliases.
    public const string RattleMg = "rattle_mg";
    public const string ProblemRpg = "problem_rpg";
    public const string SideFlak = "side_flak";
    public const string PinballGl = "pinball_gl";
    public const string MagnetHarpoon = "magnet_harpoon";
    public const string EmpHorn = "emp_horn";
    public const string OilSlick = "oil_slick";
    public const string EmpShunt = "emp_shunt";

    private static readonly string[] CanonicalIds =
    {
        RattleMg,
        ProblemRpg,
        SideFlak,
        PinballGl,
        MagnetHarpoon,
        EmpHorn,
        OilSlick,
        EmpShunt,
    };

    public static IReadOnlyList<string> GetCanonicalIds() => CanonicalIds;

    public static string CanonicalId(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return string.Empty;

        string normalized = id.Trim().ToLowerInvariant();
        return normalized switch
        {
            "rocket" => ProblemRpg,
            "assault" => RattleMg,
            _ => normalized,
        };
    }

    public static bool IsKnown(string id)
    {
        string canonical = CanonicalId(id);
        for (int i = 0; i < CanonicalIds.Length; i++)
        {
            if (string.Equals(CanonicalIds[i], canonical, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    public static WeaponDef? Find(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
            return null;

        string normalized = CanonicalId(id);
        for (int i = 0; i < Craftables.Length; i++)
        {
            if (string.Equals(Craftables[i].Id, normalized, StringComparison.Ordinal))
                return Craftables[i];
        }

        // Non-craftable canonical weapons still resolve for catalog lookups.
        if (string.Equals(normalized, EmpShunt, StringComparison.Ordinal))
            return new WeaponDef(EmpShunt, "EMP SHUNT", "Pickup", 0, 0, 0, 0, 0, 0, 1, 1, 25, 25, 8.5f, 0.0f);
        if (string.Equals(normalized, RattleMg, StringComparison.Ordinal))
            return new WeaponDef(RattleMg, "RATTLE CAN", "Pickup", 0, 0, 0, 0, 0, 0, 36, 48, 6, 6, 55.0f, 0.1f);
        if (string.Equals(normalized, ProblemRpg, StringComparison.Ordinal))
            return new WeaponDef(ProblemRpg, "PROBLEM SOLVER", "Pickup", 0, 0, 0, 0, 0, 0, 1, 1, 95, 95, 120.0f, 1.75f);
        if (string.Equals(normalized, PinballGl, StringComparison.Ordinal))
            return new WeaponDef(PinballGl, "PINBALL", "Pickup", 0, 0, 0, 0, 0, 0, 4, 4, 65, 65, 40.0f, 0.95f);

        return null;
    }

    public static bool CanCraftOrUpgrade(string id, int currentTier, int scrap, int neon, int tech)
    {
        WeaponDef? def = Find(id);
        if (def == null || currentTier >= 2)
            return false;

        // Only the original craftables have an economy path.
        bool craftable = false;
        for (int i = 0; i < Craftables.Length; i++)
        {
            if (string.Equals(Craftables[i].Id, def.Value.Id, StringComparison.Ordinal))
            {
                craftable = true;
                break;
            }
        }
        if (!craftable)
            return false;

        if (currentTier <= 0)
            return scrap >= def.Value.CraftScrap && neon >= def.Value.CraftNeon && tech >= def.Value.CraftTech;

        return scrap >= def.Value.UpgradeScrap && neon >= def.Value.UpgradeNeon && tech >= def.Value.UpgradeTech;
    }

    public static int GetAmmo(string id, int tier)
    {
        WeaponDef? def = Find(id);
        if (def == null) return 0;
        return tier >= 2 ? def.Value.AmmoMk2 : def.Value.AmmoMk1;
    }

    public static int GetDamage(string id, int tier)
    {
        WeaponDef? def = Find(id);
        if (def == null) return 0;
        return tier >= 2 ? def.Value.DamageMk2 : def.Value.DamageMk1;
    }

    public static string GetShortLabel(string id)
    {
        string canonical = CanonicalId(id);
        return canonical switch
        {
            "oil_slick" => "OIL SLICK",
            "emp_horn" => "EMP HORN",
            "side_flak" => "CURBSIDE SPECIAL",
            "magnet_harpoon" => "HARPOON",
            "emp_shunt" => "EMP SHUNT",
            "rattle_mg" => "RATTLE CAN",
            "problem_rpg" => "PROBLEM SOLVER",
            "pinball_gl" => "PINBALL",
            _ => (id ?? "READY").ToUpperInvariant()
        };
    }

    public static string WeaponStatsJson(string id, int tier)
    {
        WeaponDef? def = Find(id);
        if (def == null)
            return "{}";

        bool mk2 = tier >= 2;
        return JsonSerializer.Serialize(new
        {
            id = def.Value.Id,
            name = def.Value.Name,
            ammo = mk2 ? def.Value.AmmoMk2 : def.Value.AmmoMk1,
            damage = mk2 ? def.Value.DamageMk2 : def.Value.DamageMk1,
            range = def.Value.Range,
            cooldown = def.Value.CooldownSeconds,
            tier = mk2 ? 2 : 1
        });
    }
}
