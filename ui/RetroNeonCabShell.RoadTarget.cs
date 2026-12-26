using Godot;
using System;
using System.Globalization;
using System.Collections.Generic;

public partial class RetroNeonCabShell
{
    private int _sharedSplitSeed;
    private int _sharedSplitMeters;
    private float _sharedSplitSeconds;
    private bool _hasSharedSplit;

    private float[] _roadReference;
    private int _targetPoints;
    private int _lastTargetCrossed = -1;
    private float _targetSeconds;
    private string _roadTargetText = "";
    public int TargetSplitMeters { get; private set; }

    private void SetSharedSplit(string shareText)
    {
        _hasSharedSplit = false;
        _sharedSplitSeed = 0;
        _sharedSplitMeters = 0;
        _sharedSplitSeconds = 0f;

        if (TryParseSharedSplit(shareText, out int seed, out int meters, out float seconds))
        {
            _hasSharedSplit = true;
            _sharedSplitSeed = seed;
            _sharedSplitMeters = meters;
            _sharedSplitSeconds = seconds;
        }
    }

    private void ResetRoadTarget(EndlessRoadMode road)
    {
        if (_sharedSplitSeed != road.RunSeed) SetSharedSplit("");
        var records = RunRecordManager.Load();
        string key = RunRecordManager.RoadKey(road.RunSeed);
        records.EndlessSplitsBySeed.TryGetValue(key, out _roadReference);
        _targetPoints = _friendPoints > 0 ? _friendPoints : records.BestRoadScoreBySeed.GetValueOrDefault(key);
        _lastTargetCrossed = -1;
        TargetSplitMeters = 0;
        _targetSeconds = 0;
        _roadTargetText = "";
    }

    private string RoadTargetText(EndlessRoadMode road)
    {
        int crossed = road.SplitMeters;
        if (_lastTargetCrossed == crossed) return _roadTargetText;
        _lastTargetCrossed = crossed;
        string lead = crossed == TargetSplitMeters && _targetSeconds > 0 &&
            road.SplitSeconds < _targetSeconds ? "AHEAD  •  " : "";
        TargetSplitMeters = 0;
        _targetSeconds = 0;
        if (_hasSharedSplit && crossed < _sharedSplitMeters)
        {
            TargetSplitMeters = _sharedSplitMeters;
            _targetSeconds = _sharedSplitSeconds;
            return _roadTargetText = $"FRIEND  •  {TargetSplitMeters} m / {_targetSeconds:0.00}s";
        }
        if (_hasSharedSplit && crossed == _sharedSplitMeters)
        {
            TargetSplitMeters = crossed;
            float delta = road.SplitSeconds - _sharedSplitSeconds;
            return _roadTargetText = $"FRIEND  •  {crossed} m / {delta:+0.00;-0.00;0.00}s";
        }
        int step = RoadPace.SplitLengthMeters;
        if (_friendPoints <= 0 && _roadReference != null)
        {
            for (int i = crossed / step; i < Math.Min(_roadReference.Length, RoadPace.MaxSplits); i++)
            {
                if (!RoadPace.IsUsableTime(_roadReference[i])) continue;
                TargetSplitMeters = (i + 1) * step;
                _targetSeconds = _roadReference[i];
                return _roadTargetText = $"{lead}BEAT {TargetSplitMeters} m / {_targetSeconds:0.00}s";
            }
        }
        if (_targetPoints > 0)
            return _roadTargetText = (_friendPoints > 0 ? "STOCK CHALLENGE" : "PERSONAL BEST") + $" / {_targetPoints:N0} PTS";
        TargetSplitMeters = crossed + step;
        return _roadTargetText = $"{lead}NEXT SPLIT  /  {TargetSplitMeters:N0} m";
    }

    private static bool TryParseSharedSplit(string shareText, out int seed, out int meters, out float seconds)
    {
        seed = 0;
        meters = 0;
        seconds = 0f;

        if (string.IsNullOrWhiteSpace(shareText))
            return false;

        if (!TryParseSharedRoadSeed(shareText, out seed) || seed <= 0)
            return false;

        int splitIndex = shareText.IndexOf("split", StringComparison.OrdinalIgnoreCase);
        if (splitIndex < 0)
            return false;

        string tail = shareText.Substring(splitIndex + "split".Length);
        int i = 0;
        while (i < tail.Length && char.IsWhiteSpace(tail[i]))
            i++;

        int meterStart = i;
        while (i < tail.Length && char.IsDigit(tail[i]))
            i++;
        if (i == meterStart || i >= tail.Length || (tail[i] != 'm' && tail[i] != 'M'))
            return false;

        if (!int.TryParse(tail.Substring(meterStart, i - meterStart), NumberStyles.Integer, CultureInfo.InvariantCulture, out meters))
            return false;

        i++; // skip m
        while (i < tail.Length && char.IsWhiteSpace(tail[i]))
            i++;

        int secStart = i;
        while (i < tail.Length && (char.IsDigit(tail[i]) || tail[i] == '.'))
            i++;
        if (i == secStart || i >= tail.Length || (tail[i] != 's' && tail[i] != 'S'))
            return false;

        string secToken = tail.Substring(secStart, i - secStart);
        if (!float.TryParse(secToken, NumberStyles.Float, CultureInfo.InvariantCulture, out seconds))
            return false;

        if (meters <= 0 || !float.IsFinite(seconds) || seconds <= 0f)
            return false;

        if (meters < RoadPace.SplitLengthMeters ||
            meters > RoadPace.MaxSplits * RoadPace.SplitLengthMeters ||
            meters % RoadPace.SplitLengthMeters != 0)
            return false;

        if (seconds > 1000000f)
            return false;

        return true;
    }
}