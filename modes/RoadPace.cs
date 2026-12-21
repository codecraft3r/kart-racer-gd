using System;

/// <summary>
/// Pure-C# pace tracker for the Endless and Daily Road. It owns the running
/// clock, the 250 m checkpoint crossings, and the comparison against the best
/// elapsed time recorded at the same checkpoint on the same seed. It has no
/// Godot dependency and allocates nothing while driving, so it can be unit
/// tested on its own and updated from the physics loop.
/// </summary>
public sealed class RoadPace
{
    /// <summary>Distance between timed checkpoints.</summary>
    public const int SplitLengthMeters = 250;

    /// <summary>
    /// Upper bound on stored splits (1024 x 250 m = 256 km). Keeps the per-seed
    /// record arrays finite even if a run is left driving for hours.
    /// </summary>
    public const int MaxSplits = 1024;

    private readonly float[] _splitSeconds = new float[MaxSplits];
    private readonly float[] _referenceSeconds = new float[MaxSplits];
    private int _referenceCount;
    private int _splitCount;
    private int _nextSplitIndex;
    private float _elapsedSeconds;
    private int _lastSplitIndex = -1;
    private float _lastSplitSeconds;
    private float _lastSplitDelta;
    private bool _hasLastSplitReference;

    /// <summary>Running seconds, excluding countdown, pause and menus.</summary>
    public float ElapsedSeconds => _elapsedSeconds;
    public int SplitCount => _splitCount;
    public bool HasSplits => _splitCount > 0;
    /// <summary>Metres of the checkpoint just crossed; 0 until the first split.</summary>
    public int LastSplitMeters => _lastSplitIndex < 0 ? 0 : (_lastSplitIndex + 1) * SplitLengthMeters;
    public float LastSplitSeconds => _lastSplitSeconds;
    /// <summary>Seconds versus the reference at this checkpoint; negative is faster.</summary>
    public float LastSplitDelta => _lastSplitDelta;
    public bool HasLastSplitReference => _hasLastSplitReference;
    /// <summary>Next checkpoint in metres, or 0 once the bounded split list is full.</summary>
    public int NextSplitMeters => _nextSplitIndex >= MaxSplits ? 0 : (_nextSplitIndex + 1) * SplitLengthMeters;

    public void Reset()
    {
        _referenceCount = 0;
        _splitCount = 0;
        _nextSplitIndex = 0;
        _elapsedSeconds = 0f;
        _lastSplitIndex = -1;
        _lastSplitSeconds = 0f;
        _lastSplitDelta = 0f;
        _hasLastSplitReference = false;
    }

    /// <summary>
    /// Copies the previous best elapsed times for this seed. Missing entries and
    /// entries that are not positive finite times compare as "no reference".
    /// </summary>
    public void SetReference(float[] reference)
    {
        _referenceCount = 0;
        if (reference == null)
            return;

        int count = Math.Min(reference.Length, MaxSplits);
        for (int i = 0; i < count; i++)
            _referenceSeconds[i] = reference[i];
        _referenceCount = count;
    }

    /// <summary>
    /// Advances the running clock and records every 250 m checkpoint reached.
    /// Returns true when at least one new split was crossed. Distance is the
    /// run's forward distance and is treated as monotonic.
    /// </summary>
    public bool Update(float deltaSeconds, float distanceMeters)
    {
        if (deltaSeconds > 0f && float.IsFinite(deltaSeconds))
            _elapsedSeconds += deltaSeconds;

        bool crossed = false;
        while (_nextSplitIndex < MaxSplits &&
               distanceMeters >= (_nextSplitIndex + 1) * SplitLengthMeters)
        {
            int index = _nextSplitIndex++;
            _splitSeconds[index] = _elapsedSeconds;
            if (index + 1 > _splitCount)
                _splitCount = index + 1;

            float reference = index < _referenceCount ? _referenceSeconds[index] : 0f;
            bool hasReference = IsUsableTime(reference);
            _lastSplitIndex = index;
            _lastSplitSeconds = _elapsedSeconds;
            _hasLastSplitReference = hasReference;
            _lastSplitDelta = hasReference ? _elapsedSeconds - reference : 0f;
            crossed = true;
        }
        return crossed;
    }

    public float GetSplitSeconds(int index) =>
        index >= 0 && index < _splitCount ? _splitSeconds[index] : 0f;

    /// <summary>
    /// Merges this run's splits into a persisted best array, keeping only faster
    /// positive finite times. The array grows to the furthest improved
    /// checkpoint and never past <see cref="MaxSplits"/>. Returns true when the
    /// array changed; the caller then owns saving it.
    /// </summary>
    public bool MergeFasterInto(ref float[] best)
    {
        if (_splitCount <= 0)
            return false;

        int currentLength = best?.Length ?? 0;
        int needed = 0;
        for (int i = 0; i < _splitCount && i < MaxSplits; i++)
        {
            float split = _splitSeconds[i];
            if (!IsUsableTime(split))
                continue;
            if (i >= currentLength || !IsUsableTime(best[i]) || split < best[i])
                needed = i + 1;
        }
        if (needed == 0)
            return false;

        if (best == null || best.Length < needed)
            Array.Resize(ref best, needed);

        for (int i = 0; i < _splitCount && i < MaxSplits; i++)
        {
            float split = _splitSeconds[i];
            if (!IsUsableTime(split))
                continue;
            if (!IsUsableTime(best[i]) || split < best[i])
                best[i] = split;
        }
        return true;
    }

    public static bool IsUsableTime(float seconds) =>
        seconds > 0f && float.IsFinite(seconds);
}
