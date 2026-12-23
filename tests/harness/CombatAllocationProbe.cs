using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Focused managed-allocation regressions for the combat/AI hot paths. Uses the
/// same GC counter as PerfProbe without changing PerfProbe semantics.
/// </summary>
public partial class CombatAllocationProbe : RefCounted
{
    private const int Iterations = 2000;

    public string[] CheckWeaponStatsCacheReuse()
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (!ok)
                failures.Add(label);
        }

        var cache = new WeaponStatsCache();
        ResolvedWeaponStats first = cache.Resolve("rattle_mg", 1, out string canonical);
        Check(first != null && canonical == WeaponCatalog.RattleMg, "stats cache resolves canonical Rattle Can");

        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < Iterations; i++)
            cache.Resolve("rattle_mg", 1, out _);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(bytes == 0, $"stats cache steady reuse allocates 0 bytes (actual {bytes})");
        Check(ReferenceEquals(cache.Resolve("rattle_mg", 1, out _), first), "stats cache reuses the same snapshot");

        string equalCopy = new string("rattle_mg".ToCharArray());
        start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < Iterations; i++)
            cache.Resolve(equalCopy, 1, out _);
        bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(bytes == 0, $"stats cache matches equal id instances without allocating (actual {bytes})");

        ResolvedWeaponStats mk2 = cache.Resolve("rattle_mg", 2, out _);
        Check(mk2 != null && mk2.Tier == 2 && !ReferenceEquals(mk2, first), "stats cache rebuilds on tier change");
        ResolvedWeaponStats flak = cache.Resolve("side_flak", 1, out canonical);
        Check(flak != null && canonical == WeaponCatalog.SideFlak && !ReferenceEquals(flak, mk2),
            "stats cache rebuilds on weapon change");
        return failures.ToArray();
    }

    public string[] CheckRegisteredIdReuse(GameManager game)
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (!ok)
                failures.Add(label);
        }

        if (game == null)
        {
            failures.Add("registered id reuse needs a live GameManager");
            return failures.ToArray();
        }

        int[] expected = game.GetRegisteredPlayerIds();
        var buffer = new List<int>(expected.Length + 2) { 777, -1 };
        game.FillRegisteredPlayerIds(buffer);
        bool matches = buffer.Count == expected.Length;
        for (int i = 0; matches && i < expected.Length; i++)
            matches = buffer[i] == expected[i];
        Check(matches, "fill iteration clears stale ids and matches the sorted registry");

        game.FillRegisteredPlayerIds(buffer); // warm capacity and the sort comparer
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < Iterations; i++)
            game.FillRegisteredPlayerIds(buffer);
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(bytes == 0, $"fill iteration steady reuse allocates 0 bytes (actual {bytes})");
        return failures.ToArray();
    }

    /// <summary>Steady-state bytes/call for the Rival street-route A* solve.</summary>
    public long MeasureStreetRouteReuse(TrackBuilder track, Vector3 from, Vector3 to, int iterations = 100)
    {
        if (track == null || !GodotObject.IsInstanceValid(track) || iterations <= 0)
            return -1;
        var route = new List<Vector3>(64);
        track.FillStreetRoute(from, to, route); // warm scratch capacities and JIT
        track.FillStreetRoute(to, from, route);
        long start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < iterations; i++)
            track.FillStreetRoute(i % 2 == 0 ? from : to, i % 2 == 0 ? to : from, route);
        return (GC.GetAllocatedBytesForCurrentThread() - start) / iterations;
    }
}
