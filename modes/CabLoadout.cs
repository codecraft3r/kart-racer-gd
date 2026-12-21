using System;
using System.Collections.Generic;
using System.Globalization;

/// <summary>
/// Pure-C# cab cosmetic loadout. It reads and writes only the in-memory run record;
/// persistence stays in RunRecordManager. Storage matches TryEquipCosmetic: cab keys
/// are invariant integers, slot keys are lowercase enum names, and badges are global.
/// </summary>
public static class CabLoadout
{
    /// <summary>
    /// Returns the equipped cosmetic for a slot, or an empty string when nothing valid
    /// is equipped and the caller should use its factory appearance. The cab is ignored
    /// for badges because they are global.
    /// </summary>
    public static string Selected(RunRecordManager.RunRecordData data, int cab, CosmeticCatalog.CosmeticSlot slot)
    {
        if (data == null || !IsValidSlot(slot))
            return string.Empty;

        if (slot == CosmeticCatalog.CosmeticSlot.Badge)
            return Resolve(data, data.EquippedBadgeId, slot);

        if (!IsValidCab(cab) || data.EquippedCosmeticsByCab == null
            || !data.EquippedCosmeticsByCab.TryGetValue(CabKey(cab), out Dictionary<string, string> slots)
            || slots == null || !slots.TryGetValue(SlotKey(slot), out string id))
            return string.Empty;

        return Resolve(data, id, slot);
    }

    /// <summary>
    /// Equips an owned cosmetic, or clears the slot when <paramref name="id"/> is empty
    /// so the factory appearance is used. Badges are stored globally; every other slot
    /// is stored per cab. Unknown ids, wrong slots, unowned cosmetics and invalid slots
    /// are refused without mutating the record, as are out-of-range cabs for cab-bound slots.
    /// </summary>
    public static bool Equip(RunRecordManager.RunRecordData data, int cab, CosmeticCatalog.CosmeticSlot slot, string id)
    {
        if (data == null || !IsValidSlot(slot))
            return false;

        bool reset = string.IsNullOrWhiteSpace(id);
        CosmeticCatalog.CosmeticDef found = default;
        if (!reset)
        {
            CosmeticCatalog.CosmeticDef? match = CosmeticCatalog.Find(id);
            if (match == null || match.Value.Slot != slot || !RunRecordManager.HasCosmetic(data, match.Value.Id))
                return false;
            found = match.Value;
        }

        if (slot == CosmeticCatalog.CosmeticSlot.Badge)
        {
            data.EquippedBadgeId = reset ? string.Empty : found.Id;
            return true;
        }

        if (!IsValidCab(cab))
            return false;

        string cabKey = CabKey(cab);
        if (reset)
        {
            if (data.EquippedCosmeticsByCab != null
                && data.EquippedCosmeticsByCab.TryGetValue(cabKey, out Dictionary<string, string> existing)
                && existing != null)
                existing.Remove(SlotKey(slot));
            return true;
        }

        data.EquippedCosmeticsByCab ??= new Dictionary<string, Dictionary<string, string>>();
        if (!data.EquippedCosmeticsByCab.TryGetValue(cabKey, out Dictionary<string, string> slots) || slots == null)
        {
            slots = new Dictionary<string, string>(StringComparer.Ordinal);
            data.EquippedCosmeticsByCab[cabKey] = slots;
        }
        slots[SlotKey(slot)] = found.Id;
        return true;
    }

    private static string Resolve(RunRecordManager.RunRecordData data, string id, CosmeticCatalog.CosmeticSlot slot)
    {
        CosmeticCatalog.CosmeticDef? found = CosmeticCatalog.Find(id);
        if (found == null || found.Value.Slot != slot || !RunRecordManager.HasCosmetic(data, found.Value.Id))
            return string.Empty;
        return found.Value.Id;
    }

    private static bool IsValidSlot(CosmeticCatalog.CosmeticSlot slot)
        => Enum.IsDefined(typeof(CosmeticCatalog.CosmeticSlot), slot);

    private static bool IsValidCab(int cab) => cab >= 0 && cab < CabPerkRules.VehicleCount;

    private static string CabKey(int cab) => cab.ToString(CultureInfo.InvariantCulture);

    private static string SlotKey(CosmeticCatalog.CosmeticSlot slot) => slot.ToString().ToLowerInvariant();
}
