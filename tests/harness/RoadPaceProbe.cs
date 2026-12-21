using Godot;
using System;
using System.Collections.Generic;

/// <summary>
/// Deterministic checks for RoadPace's split timing and merge rules. Runs without a
/// scene and uses only the public RoadPace API so the persistence refactor can change
/// storage without touching this contract.
/// </summary>
public partial class RoadPaceProbe : RefCounted
{
    public string[] CheckPace()
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (ok) GD.Print("PASS: " + label);
            else failures.Add(label);
        }

        try
        {
            var pace = new RoadPace();

            Check(pace.LastSplitMeters == 0 && pace.LastSplitSeconds == 0f
                && pace.LastSplitDelta == 0f && !pace.HasLastSplitReference
                && !pace.HasSplits && pace.SplitCount == 0
                && pace.NextSplitMeters == RoadPace.SplitLengthMeters
                && pace.ElapsedSeconds == 0f,
                "fresh pace reports zero/unmeasured state");

            // Malformed/missing reference entries must compare as "no reference".
            pace.SetReference(new float[] { 0f, -1f, float.NaN, float.PositiveInfinity, 12.5f });
            pace.Update(2.5f, 260f); // 250m
            Check(pace.HasSplits && pace.SplitCount == 1 && pace.LastSplitMeters == 250
                && Math.Abs(pace.LastSplitSeconds - 2.5f) < 0.0001f
                && !pace.HasLastSplitReference && pace.LastSplitDelta == 0f,
                "missing/zero reference at 250m gives no delta");

            pace.Update(2.5f, 520f); // 500m
            Check(pace.LastSplitMeters == 500 && !pace.HasLastSplitReference
                && pace.LastSplitDelta == 0f,
                "negative reference at 500m gives no delta");

            pace.Update(2.0f, 760f); // 750m, NaN reference
            Check(pace.LastSplitMeters == 750 && !pace.HasLastSplitReference,
                "NaN reference gives no delta");

            pace.Update(2.0f, 1010f); // 1000m, Infinity reference
            Check(pace.LastSplitMeters == 1000 && !pace.HasLastSplitReference,
                "Infinity reference gives no delta");

            pace.Update(3.0f, 1260f); // 1250m, usable reference
            Check(pace.LastSplitMeters == 1250 && pace.HasLastSplitReference
                && Math.Abs(pace.LastSplitSeconds - 12.0f) < 0.0001f
                && Math.Abs(pace.LastSplitDelta - (-0.5f)) < 0.0001f,
                "usable reference after malformed entries produces delta");

            // Missing reference (null / shorter than crossed split).
            var missing = new RoadPace();
            missing.SetReference(null);
            missing.Update(1.0f, 300f);
            Check(missing.LastSplitMeters == 250 && !missing.HasLastSplitReference
                && missing.LastSplitDelta == 0f,
                "null reference is treated as missing");

            var shortRef = new RoadPace();
            shortRef.SetReference(new float[] { 3f });
            shortRef.Update(2f, 300f);
            Check(shortRef.HasLastSplitReference && Math.Abs(shortRef.LastSplitDelta - (-1f)) < 0.0001f,
                "first split compares against short reference");
            shortRef.Update(2f, 600f);
            Check(shortRef.LastSplitMeters == 500 && !shortRef.HasLastSplitReference
                && shortRef.LastSplitDelta == 0f,
                "beyond short reference is treated as missing");

            // Deterministic crossing of 250m then 500m with same-seed reference delta.
            var run = new RoadPace();
            run.SetReference(new float[] { 10f, 20f });
            bool crossed = run.Update(1.0f, 100f);
            Check(!crossed && !run.HasSplits && Math.Abs(run.ElapsedSeconds - 1.0f) < 0.0001f
                && run.NextSplitMeters == 250,
                "update before 250m advances clock without crossing");

            crossed = run.Update(4.0f, 260f);
            Check(crossed && run.SplitCount == 1 && run.LastSplitMeters == 250
                && Math.Abs(run.LastSplitSeconds - 5.0f) < 0.0001f
                && Math.Abs(run.ElapsedSeconds - 5.0f) < 0.0001f
                && run.HasLastSplitReference && Math.Abs(run.LastSplitDelta - (-5.0f)) < 0.0001f,
                "crossing 250m records split and faster same-seed delta");

            crossed = run.Update(3.0f, 520f);
            Check(crossed && run.SplitCount == 2 && run.LastSplitMeters == 500
                && Math.Abs(run.LastSplitSeconds - 8.0f) < 0.0001f
                && Math.Abs(run.ElapsedSeconds - 8.0f) < 0.0001f
                && run.HasLastSplitReference && Math.Abs(run.LastSplitDelta - (-12.0f)) < 0.0001f,
                "crossing 500m records second split and delta");

            Check(Math.Abs(run.GetSplitSeconds(0) - 5.0f) < 0.0001f
                && Math.Abs(run.GetSplitSeconds(1) - 8.0f) < 0.0001f
                && run.GetSplitSeconds(-1) == 0f && run.GetSplitSeconds(2) == 0f,
                "GetSplitSeconds returns recorded values and zero for unmeasured");

            // Invalid delta time is ignored but distance crossing still works.
            var ignoreBadDelta = new RoadPace();
            ignoreBadDelta.Update(-1f, 0f);
            ignoreBadDelta.Update(float.NaN, 0f);
            ignoreBadDelta.Update(float.PositiveInfinity, 0f);
            Check(Math.Abs(ignoreBadDelta.ElapsedSeconds - 0f) < 0.0001f,
                "negative/NaN/Infinity delta does not advance elapsed");
            ignoreBadDelta.Update(2f, 250f);
            Check(Math.Abs(ignoreBadDelta.ElapsedSeconds - 2f) < 0.0001f && ignoreBadDelta.SplitCount == 1,
                "valid delta still advances after ignored bad deltas");

            // Merge: faster wins, slower never overwrites, zero/unmeasured ignored.
            float[] best = null;
            Check(run.MergeFasterInto(ref best), "merge creates best array from measured splits");
            Check(best != null && best.Length == 2
                && Math.Abs(best[0] - 5.0f) < 0.0001f
                && Math.Abs(best[1] - 8.0f) < 0.0001f,
                "merged best contains measured split times");

            var slower = new RoadPace();
            slower.Update(6.0f, 260f);
            slower.Update(4.0f, 520f); // 10s at 500m, slower than 8s
            float[] beforeSlower = (float[])best.Clone();
            Check(!slower.MergeFasterInto(ref best), "slower merge reports no change");
            Check(best.Length == 2
                && Math.Abs(best[0] - beforeSlower[0]) < 0.0001f
                && Math.Abs(best[1] - beforeSlower[1]) < 0.0001f,
                "slower run never overwrites faster split");

            var mixed = new RoadPace();
            mixed.Update(4.0f, 260f);  // faster 250m
            mixed.Update(5.0f, 520f);  // slower 500m
            mixed.Update(3.0f, 760f);  // new 750m
            Check(mixed.MergeFasterInto(ref best), "mixed merge reports change");
            Check(best.Length == 3
                && Math.Abs(best[0] - 4.0f) < 0.0001f
                && Math.Abs(best[1] - 8.0f) < 0.0001f
                && Math.Abs(best[2] - 12.0f) < 0.0001f,
                "mixed merge keeps faster, preserves faster existing, adds new split");

            // Malformed existing best entries are replaced by usable splits.
            float[] malformedBest = new float[] { 0f, -1f, float.NaN, float.PositiveInfinity, 99f };
            var repair = new RoadPace();
            repair.Update(1f, 260f);
            repair.Update(1f, 520f);
            repair.Update(1f, 760f);
            repair.Update(1f, 1010f);
            // only 4 splits measured; index 4 should remain untouched
            Check(repair.MergeFasterInto(ref malformedBest), "merge replaces malformed best entries");
            Check(Math.Abs(malformedBest[0] - 1f) < 0.0001f
                && Math.Abs(malformedBest[1] - 2f) < 0.0001f
                && Math.Abs(malformedBest[2] - 3f) < 0.0001f
                && Math.Abs(malformedBest[3] - 4f) < 0.0001f
                && Math.Abs(malformedBest[4] - 99f) < 0.0001f,
                "malformed/non-positive/non-finite best values are overwritten; unmeasured tail preserved");

            // Zero for unmeasured: no splits means merge does nothing.
            var empty = new RoadPace();
            float[] untouched = new float[] { 7f };
            Check(!empty.MergeFasterInto(ref untouched) && untouched.Length == 1 && Math.Abs(untouched[0] - 7f) < 0.0001f,
                "pace with no measured splits does not merge");

            // Reset clears run state.
            run.Reset();
            Check(run.LastSplitMeters == 0 && run.LastSplitSeconds == 0f
                && run.LastSplitDelta == 0f && !run.HasLastSplitReference
                && !run.HasSplits && run.SplitCount == 0
                && run.ElapsedSeconds == 0f && run.NextSplitMeters == 250,
                "reset clears splits, elapsed, and last-split state");
            // After reset, old reference is gone (SetReference is the only source).
            bool crossedAfterReset = run.Update(1f, 300f);
            Check(crossedAfterReset && run.LastSplitMeters == 250 && !run.HasLastSplitReference
                && run.LastSplitDelta == 0f,
                "reset clears reference so next run has no delta until reference is set");
        }
        catch (Exception ex)
        {
            failures.Add(ex.ToString());
        }

        return failures.ToArray();
    }
}
