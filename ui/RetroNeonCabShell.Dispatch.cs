using Godot;
using System;

public partial class RetroNeonCabShell
{
    private ServiceMeter _service;
    private Label _dispatchLine, _receipt, _goal;
    private ProgressBar _chainArc;
    private ColorRect _panicLimit;
    private Button _rush, _reserve, _nitro, _copyRoad, _finishRoad;
    private OptionButton _replace;
    private FareOffer _focusedRide;
    private FareOffer _promptOffer;
    private int _promptMetres;
    private string _servicePrompt;
    private int _drawnShift = -1, _drawnReroll = -1, _shownRejoins;
    private float _rejoinUntil;
    private bool _retiring;
    private bool _stockRoad;
    private int _friendPoints;
    private Label _receiptHeading;

    private void BuildDispatchHud(Control screen)
    {
        _service = new ServiceMeter { Name = "ServiceMeter", Visible = false, MouseFilter = Control.MouseFilterEnum.Ignore };
        AnchorTopRight(_service, 24, 201, 408, 88);
        screen.AddChild(_service);
        _dispatchLine = MakeLabel("", _fontBody, 23, FareYellow, HorizontalAlignment.Right);
        _dispatchLine.Name = "DispatchCall";
        _dispatchLine.AddThemeColorOverride("font_outline_color", Hex("090717"));
        _dispatchLine.AddThemeConstantOverride("outline_size", 6);
        _dispatchLine.MouseFilter = Control.MouseFilterEnum.Ignore;
        AnchorTopRight(_dispatchLine, 24, 291, 550, 44);
        screen.AddChild(_dispatchLine);
        _chainArc = new ProgressBar { Name = "ChainGrace", Visible = false, ShowPercentage = false, MaxValue = 1, Step = 0.01 };
        _chainArc.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = FareYellow });
        AnchorTopRight(_chainArc, 28, 102, 240, 7);
        screen.AddChild(_chainArc);
        _panicLimit = new ColorRect { Name = "CleanThreshold", Color = FareYellow, Visible = false,
            AnchorLeft = 0.25f, AnchorRight = 0.25f, OffsetRight = 3, AnchorBottom = 1, MouseFilter = Control.MouseFilterEnum.Ignore };
        _panicBar.AddChild(_panicLimit);
    }

    private void UpdateDispatchHud(TaxiMode mode, TaxiMode.ObjectiveTarget target)
    {
        var plan = _focusedRide = target.Pickup?.Offer ?? mode.Ride;
        bool active = mode.Ride != null;
        _service.Visible = plan?.Tip > 0;
        _dispatchLine.Visible = plan != null;
        if (plan == null) return;
        int metres = !active ? -2 : mode.RequestTurn == Vector3.Zero ? -1 :
            Mathf.RoundToInt(_kart.GlobalPosition.DistanceTo(mode.RequestTurn));
        if (!ReferenceEquals(_promptOffer, plan) || _promptMetres != metres)
        {
            _promptOffer = plan;
            _promptMetres = metres;
            _servicePrompt = metres switch
            {
                -2 => $"{plan.Prompt}  •  ~{plan.Seconds}s",
                -1 => plan.Prompt,
                _ => $"{plan.Prompt}  •  {metres} m"
            };
        }
        _service.SetService(plan.Request, _servicePrompt, active ? mode.RequestState : "OFFERED",
            active ? mode.RequestAmount : 0, plan.Tip, mode.RequestsMade, _fontBody);
        string call = "";
        if (!active)
        {
            int hustle = _kart.VehicleOption == 0 ? Mathf.CeilToInt(GameManager.Instance.HustleSecondsLeft(1)) : 0;
            if (plan.Beat is "drums" or "photo")
                call = plan.Beat == "drums" ? "▶ DRUMMER $160    /    PHOTO $270" : "DRUMMER $160    /    ▶ PHOTO $270";
            else if (plan.Beat == "coffee") call = "COURTESY  /  MINA  •  Harbour Centre";
            else if (plan.Beat == "relief") call = "REPAIRS  •  $120 local ride";
            else if (plan.Beat is "rush" or "regular" or "gold" or "booked")
                call = mode.DispatchCall;
            else call = plan.Stop.Length > 0 ? $"{plan.Rider}  •  {plan.Stop}" : $"{plan.Band}  /  {plan.Metres:F0} m";
            if (hustle > 0) call += $"   +15%  {hustle}s";
        }
        else if (plan.Beat == "rush")
            call = mode.RequestState == "MISSED" ? "MISSED  •  +$150 quota" : $"RUSH  •  {mode.RushSecondsLeft}s left to waive $150";
        else if (mode.RainHint.Length > 0) call = mode.RainHint;
        else if (plan.Beat == "coffee" && target.Distance < 38)
            call = "NEXT  •  Drummer $160   /   Photo $270";
        else if (!plan.Fixed)
            call = _kart.PanicMeter < 25 ? "CLEAN TIP  •  STAY BELOW 25" : "ABOVE 25  •  CALM YOUR RIDER";
        else if (_kart.HasMeterHustleActive) call = "METER HUSTLE  •  +15% INCLUDED";
        else if (mode.BackstagePass) call = "★  BACKSTAGE PASS";
        if (!active && !mode.RushPending && target.Distance > 20 && mode.RivalSignal != null)
            call = $"{mode.PursuitName}  •  RED PIN  /  RESCUE 1.25x";
        _dispatchLine.Text = call;
    }

    private void AddPitActions(VBoxContainer column, GridContainer grid)
    {
        _nitro = MakePixelButton("NITROUS  $150", false, 200, 44);
        _nitro.Name = "PitNitrous";
        _nitro.Pressed += () => { GameManager.Instance.TryPurchaseSkill(1, "nitrous_pack"); RefreshPitStoreButtons(); };
        grid.AddChild(_nitro);
        _reserve = MakePixelButton("RESERVE  $250", false, 200, 44);
        _reserve.Name = "PitReserve";
        _reserve.Pressed += () => { GameManager.Instance.ReserveNextFare(1); RefreshPitStoreButtons(); };
        grid.AddChild(_reserve);
        _rush = MakePixelButton("TAKE RUSH  /  UNLOCK SECOND SLOT\n35s  •  Panic below 25  •  Miss adds $150 to quota", false, 200, 54);
        _rush.Name = "PitRush";
        _rush.Visible = false;
        _rush.Pressed += () =>
        {
            if (!GameManager.Instance.TryAcceptRush(1)) return;
            RefreshPitStoreButtons();
            Button next = Array.Find(_pitSkillButtons, b => !b.Disabled);
            if (next != null) next.GrabFocus();
        };
        column.AddChild(_rush);
        _replace = new OptionButton { Name = "ReplacePassive", Visible = false };
        column.AddChild(_replace);
        _copyRoad = MakePixelButton("COPY ROAD CHALLENGE", false, 240, 44);
        _copyRoad.Name = "CopyRoadChallenge";
        _copyRoad.Pressed += () =>
        {
            if (!DisplayServer.HasFeature(DisplayServer.Feature.Clipboard)) return;
            DisplayServer.ClipboardSet(RoadChallengeText(EndlessRoadMode.Instance));
            _copyRoad.Text = "COPIED   /   PASTE ON TITLE SCREEN";
        };
        column.AddChild(_copyRoad);
    }

    private void SetPitActions(bool pit, bool road)
    {
        _rush.Visible = false;
        _reserve.Visible = pit && TaxiMode.Instance.DispatchEnabled;
        _nitro.Visible = pit;
        _replace.Visible = false;
        _copyRoad.Visible = road;
        if (!pit) return;
        var gm = GameManager.Instance;
        int cash = gm.GetPlayerMoney(1);
        _reserve.Disabled = gm.HasReservation(1) || gm.HasRush(1) || cash < 250;
        _reserve.Text = gm.HasRush(1) ? "RUSH  •  NICO TO HARBOUR" : gm.HasReservation(1) ? "IVY  •  RESERVED" : "RESERVE GOLD  $250\nIvy • Harbour • Fragile cake";
        _nitro.Disabled = gm.GetNitrousCharges(1) >= 3 || cash < 150;
        _nitro.Text = gm.GetNitrousCharges(1) >= 3 ? "NITROUS FULL" : "NITROUS x3  $150";
        if (gm.GetPassiveSkillCount(1) >= SkillCatalog.MaxPassiveSkillsPerRun && gm.CanInstallPassive(1))
        {
            _replace.Clear();
            foreach (string id in gm.GetActiveSkills(1))
            {
                _replace.AddItem("REPLACE  /  " + SkillCatalog.Find(id)?.Name);
                _replace.SetItemMetadata(_replace.ItemCount - 1, id);
            }
            _replace.Visible = true;
        }
    }

    private void ShowDispatchResults(TaxiMode mode, bool clear)
    {
        _receipt.Text = mode?.DispatchReceipt ?? "";
        ShowRidePhoto(mode?.DispatchEnabled == true && mode.PhotoStamp);
        if (mode?.DispatchEnabled == true)
        {
            if (clear)
            {
                int n = mode.RequestsMade;
                bool all = n == mode.RequestsTaken;
                string grade = n >= 3 && all && mode.TimeRemaining >= 20 ? "S" : n >= 2 ? "A" : n == 1 ? "B" : "C";
                _resultGradeLabel.Text = $"GRADE {grade}    {n}/{mode.RequestsTaken}";
                _resultGradeLabel.AddThemeColorOverride("font_color", grade == "S" ? FareYellow : FareCyan);
            }
            if (mode.PhotoStamp && !HasRidePhoto) _receipt.Text += "\n[ PHOTO ]  CLEAN SLIDE";
            if (mode.BackstagePass) _receipt.Text += "\n★  MINA'S BACKSTAGE PASS";
        }
        _goal.Text = CareerTip(_kart?.VehicleOption ?? 0, false);
        _drawnShift = -1;
    }
}
