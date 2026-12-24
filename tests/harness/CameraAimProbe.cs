using Godot;
using System;
using System.Collections.Generic;

public partial class CameraAimProbe : RefCounted
{
    private Node3D _host;
    private Node3D _target;
    private Node3D _visual;
    private TrackCamera _camera;

    public TrackCamera Camera => _camera;

    public string[] Setup(Node host)
    {
        var failures = new List<string>();
        try
        {
            _host = new Node3D { Name = "CameraAimHost" };
            host.AddChild(_host);

            _target = new Node3D { Name = "TargetVehicle" };
            _host.AddChild(_target);
            _target.GlobalPosition = new Vector3(10f, 0f, 20f);

            _visual = new Node3D { Name = "VisualContainer" };
            _target.AddChild(_visual);

            _camera = new TrackCamera { Name = "TrackCamera" };
            _host.AddChild(_camera);
            _camera.SetTarget(_target);

            // Force an initial snap.
            _camera.GlobalPosition = _target.GlobalPosition + new Vector3(0f, 3f, -8f);
        }
        catch (Exception ex)
        {
            failures.Add(ex.ToString());
        }

        return failures.ToArray();
    }

    public void SetGunOut(Vector3 aimDirection)
    {
        Vector3 anchor = _target.GlobalPosition + Vector3.Up * 1.15f;
        _camera.SetCombatView(true, aimDirection, anchor, streetStance: false);
    }

    public void SetStreetStance(Vector3 aimDirection)
    {
        Vector3 anchor = _target.GlobalPosition + new Vector3(-1.2f, 0f, 0.2f) + Vector3.Up * 1.35f;
        _camera.SetCombatView(true, aimDirection, anchor, streetStance: true);
    }

    public void ClearCombat()
    {
        _camera.SetCombatView(false, Vector3.Forward, _target.GlobalPosition, streetStance: false);
    }

    public void NudgeTarget(Vector3 delta)
    {
        _target.GlobalPosition += delta;
    }

    public string[] CheckRestState()
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (ok) GD.Print("PASS: " + label);
            else failures.Add(label);
        }

        Check(Mathf.IsEqualApprox(_camera.CombatBlend, 0.0f), "rest combat blend is zero");
        Check(Mathf.IsEqualApprox(_camera.RecoilAmount, 0.0f), "rest recoil is zero");
        Check(!_camera.CombatViewActive, "rest combat view inactive");
        Check(Mathf.Abs(_camera.Fov - _camera.MinFov) < 1.5f, $"rest FOV near MinFov ({_camera.Fov:0.00} vs {_camera.MinFov:0.00})");
        return failures.ToArray();
    }

    public string[] CheckGunOutBlended()
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (ok) GD.Print("PASS: " + label);
            else failures.Add(label);
        }

        Vector3 aim = new Vector3(0f, 0f, 1f);
        Vector3 aimRight = Vector3.Up.Cross(aim).Normalized(); // (-1,0,0)
        Vector3 camPos = _camera.GlobalPosition;
        Vector3 vehiclePos = _target.GlobalPosition;

        Check(_camera.CombatBlend > 0.95f, $"gun-out blend settles high ({_camera.CombatBlend:0.000})");
        Check(_camera.CombatViewActive, "gun-out view active");
        Check(!_camera.CombatStreetStance, "gun-out not street stance");

        float lateral = (camPos - vehiclePos).Dot(aimRight);
        Check(lateral > 0.70f && lateral < 1.15f, $"gun-out shoulder offset toward driver side ({lateral:0.00}m)");

        float height = camPos.Y - vehiclePos.Y;
        float expectedHeight = (_camera.BaseHeight + 0.15f) - _camera.CombatHeightDrop;
        Check(Mathf.Abs(height - expectedHeight) < 0.35f, $"gun-out camera height lowered ({height:0.00}m vs expected ~{expectedHeight:0.00}m)");

        float expectedFov = _camera.MinFov - _camera.CombatFovPull;
        Check(Mathf.Abs(_camera.Fov - expectedFov) < 1.2f, $"gun-out FOV pulled by ~{_camera.CombatFovPull:0.0}deg ({_camera.Fov:0.00} vs {expectedFov:0.00})");

        // Camera should be behind the vehicle relative to aim direction.
        float behind = (vehiclePos - camPos).Dot(aim);
        Check(behind > 3.0f, $"gun-out camera stays behind aim ({behind:0.00}m)");

        // Look should point generally toward aim direction (target).
        Vector3 forward = -_camera.GlobalBasis.Z;
        Check(forward.Dot(aim) > 0.95f, $"gun-out camera looks toward aim ({forward.Dot(aim):0.000})");

        return failures.ToArray();
    }

    public string[] CheckStreetStanceBlended()
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (ok) GD.Print("PASS: " + label);
            else failures.Add(label);
        }

        Vector3 aim = new Vector3(0f, 0f, 1f);
        Vector3 aimRight = Vector3.Up.Cross(aim).Normalized();
        Vector3 anchor = _target.GlobalPosition + new Vector3(-1.2f, 0f, 0.2f) + Vector3.Up * 1.35f;
        Vector3 camPos = _camera.GlobalPosition;

        Check(_camera.CombatBlend > 0.95f, $"street-stance blend settles high ({_camera.CombatBlend:0.000})");
        Check(_camera.CombatViewActive && _camera.CombatStreetStance, "street-stance flags active");

        float lateral = (camPos - anchor).Dot(aimRight);
        Check(lateral > 0.70f && lateral < 1.15f, $"street-stance shoulder offset toward driver side ({lateral:0.00}m)");

        float behind = (anchor - camPos).Dot(aim);
        Check(behind > 1.8f && behind < 4.0f, $"street-stance camera behind driver anchor ({behind:0.00}m)");

        // Lower than the anchor eye line for a grounded over-the-shoulder feel.
        Check(camPos.Y < anchor.Y + 0.4f, $"street-stance camera height controlled ({camPos.Y:0.00}m anchorY={anchor.Y:0.00}m)");

        Vector3 forward = -_camera.GlobalBasis.Z;
        Check(forward.Dot(aim) > 0.95f, $"street-stance camera looks toward aim ({forward.Dot(aim):0.000})");

        return failures.ToArray();
    }

    public string[] CheckReset()
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (ok) GD.Print("PASS: " + label);
            else failures.Add(label);
        }

        Check(_camera.CombatBlend < 0.05f, $"combat blend resets low ({_camera.CombatBlend:0.000})");
        Check(!_camera.CombatViewActive, "combat view inactive after reset");
        Check(Mathf.Abs(_camera.Fov - _camera.MinFov) < 1.5f, $"FOV returns near MinFov ({_camera.Fov:0.00})");
        return failures.ToArray();
    }

    public string[] CheckRecoil()
    {
        var failures = new List<string>();
        void Check(bool ok, string label)
        {
            if (ok) GD.Print("PASS: " + label);
            else failures.Add(label);
        }

        float before = _camera.RecoilAmount;
        _camera.AddRecoil(0.4f);
        float after = _camera.RecoilAmount;
        Check(after > before && after <= 1.0f, $"AddRecoil increases bounded amount ({before:0.00}->{after:0.00})");

        _camera.AddRecoil(10.0f);
        Check(_camera.RecoilAmount <= 1.0f, $"AddRecoil clamps to 1.0 ({_camera.RecoilAmount:0.00})");
        return failures.ToArray();
    }

    public string[] CheckRecoilDecayed()
    {
        var failures = new List<string>();
        if (_camera.RecoilAmount >= 0.05f)
            failures.Add($"recoil did not decay ({_camera.RecoilAmount:0.000})");
        else
            GD.Print($"PASS: recoil decayed ({_camera.RecoilAmount:0.000})");
        return failures.ToArray();
    }

    public void Cleanup()
    {
        if (GodotObject.IsInstanceValid(_host))
            _host.QueueFree();
    }
}
