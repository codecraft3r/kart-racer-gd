using Godot;

public partial class AudioManager
{
    private float _meterTickCooldown;
    private float _curbLatchAt;
    private float _hailAt;
    private float _accentAt;


    internal void MeterTick()
    {
        if (!_gameplayMix || _audioReleased || Radio == null)
            return;
        if (GetTree().Paused)
            return;

        float now = (float)Time.GetTicksMsec() * 0.001f;
        if (now < _meterTickCooldown)
            return;

        _meterTickCooldown = now + 0.55f;

        // Subtle radio lift for sustained successful driving; respects radio state/volumes downstream.
        if (Radio.Selected != RadioDial.Off)
            Radio.Reward(0.012f);

        // The route only reports new 50 m milestones. Never compete with a spoken warning.
        if (MeterAudible) PlayLocal(Cue.BoardingTick, -26.0f, 0.84f);
    }

    internal void CurbLatch(bool perfect)
    {
        if (!_gameplayMix || _audioReleased || Radio == null)
            return;
        if (GetTree().Paused)
            return;

        float now = (float)Time.GetTicksMsec() * 0.001f;
        if (now - _curbLatchAt < 0.45f)
            return;
        _curbLatchAt = now;

        if (perfect)
        {
            Radio.Reward(0.10f);
            if (Radio.Selected != RadioDial.Off && Radio.Volume > 0.001f)
                PlayLocal(Cue.PickupEnter, -11.0f, 1.08f);
        }
        else
        {
            Radio.Reward(0.04f);
            if (Radio.Selected != RadioDial.Off && Radio.Volume > 0.001f)
                PlayLocal(Cue.PickupEnter, -15.0f, 0.96f);
        }
    }

    internal void HailFrom(Vector3 position)
    {
        if (!_gameplayMix || _audioReleased || Radio == null)
            return;
        if (GetTree().Paused)
            return;

        float now = (float)Time.GetTicksMsec() * 0.001f;
        if (now - _hailAt < 0.9f)
            return;
        _hailAt = now;

        // Both arena hails start about 100 m away. Keep their actual 3D positions.
        if (Radio.Selected != RadioDial.Off && Radio.Volume > 0.001f && _priority <= 0f)
            PlaySpatial(Cue.PickupEnter, position, -8f, 1.35f, 220f, 55f);
    }

    private bool MeterAudible => _gameplayMix && !_audioReleased && Radio != null &&
        Radio.Selected != RadioDial.Off && Radio.Volume > 0.001f && !PassengerSpeaking && _priority <= 0f;

    internal void RiderDetail(string request, bool last = false)
    {
        if (!MeterAudible || GetTree().Paused) return;
        switch (request)
        {
            case "STOP": PlayLocal(Cue.BoardingTick, -11, last ? 1.42f : 1.14f); break;
            case "SLIDE": PlayLocal(Cue.UiToggle, -9, 1.6f); break;
            case "GEAR": PlayLocal(Cue.CollisionLight, -14, 1.32f); break;
        }
    }

    internal void RequestAccent(bool earned)
    {
        if (!_gameplayMix || _audioReleased || Radio == null)
            return;
        if (GetTree().Paused)
            return;

        float now = (float)Time.GetTicksMsec() * 0.001f;
        if (now - _accentAt < (earned ? 1.5f : 3.0f))
            return;
        _accentAt = now;

        if (earned)
        {
            Radio.Reward(0.06f);
            if (Radio.Selected != RadioDial.Off && Radio.Volume > 0.001f && !PassengerSpeaking && _priority <= 0f)
                PlayLocal(Cue.UiConfirm, -18.0f, 1.1f);
        }
        else if (Radio.Selected != RadioDial.Off && Radio.Volume > 0.001f && !PassengerSpeaking && _priority <= 0f)
        {
            PlayLocal(Cue.UiHover, -20.0f, 0.94f);
        }
    }
}
