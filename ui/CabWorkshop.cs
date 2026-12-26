using Godot;

public partial class RetroNeonCabShell
{
    private Label _workshopWallet;
    private Button _upgradeTab, _styleTab;
    private VBoxContainer _styleChoices, _mechanic;
    private static readonly string[] KitName = { "ENGINE", "TIRES", "ARMOR" };
    private static readonly string[] Benefit = { "acceleration", "steering", "damage taken" };
    private static readonly int[] Percent = { 5, 4, -6 };
    private readonly Label[] _kitProgress = new Label[3];
    private readonly Label[] _kitValue = new Label[3];
    private readonly Button[] _kitBuy = new Button[3];
    private readonly ColorRect[,] _kitLevels = new ColorRect[3, CabUpgradeRules.MaxLevel];

    private Button CabArrow(int direction)
    {
        var button = MakePixelButton(direction < 0 ? "<" : ">", false, 64, 61);
        button.Name = direction < 0 ? "WorkshopPrevious" : "WorkshopNext";
        button.TooltipText = direction < 0 ? "Previous cab" : "Next cab";
        button.Pressed += () =>
        {
            CycleVehicle(direction);
            RefreshFleet(RunRecordManager.Load());
            ConfigureScreenFocus(_fleetScreen, refresh: true);
        };
        return button;
    }

    private Button WorkshopTab(string caption, bool upgrading)
    {
        var button = MakePixelButton(caption, false, 280, 68);
        button.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        button.Name = upgrading ? "UpgradesTab" : "StyleTab";
        button.Pressed += () => SwitchWorkshop(upgrading);
        return button;
    }

    private void SwitchWorkshop(bool upgrading, RunRecordManager.RunRecordData data = null)
    {
        _styleChoices.Visible = !upgrading;
        _mechanic.Visible = upgrading;
        ApplyPixelButtonStyle(_styleTab, !upgrading);
        ApplyPixelButtonStyle(_upgradeTab, upgrading);
        RefreshFleet(data ?? RunRecordManager.Load());
        ConfigureScreenFocus(_fleetScreen, refresh: true);
    }

    private readonly Button[] _kitTrack = new Button[CabUpgradeRules.TrackCount];

    private void TrackKit(int track)
    {
        if (_currentScreen != ShellScreen.Fleet || !_mechanic.Visible) return;
        var data = RunRecordManager.Load();
        int slot = _kart.VehicleOption * CabUpgradeRules.TrackCount + track;
        data.TrackedKit = data.TrackedKit == slot ? -1 : slot;
        if (RunRecordManager.TrySave(data)) UpdateUpgradeRows(data);
        else _fleetStatus.Text = "GOAL COULD NOT BE SAVED";
    }

    private Control BuildUpgrades()
    {
        _mechanic = new VBoxContainer { Name = "Upgrades", Visible = false };
        _mechanic.AddThemeConstantOverride("separation", 15);
        for (int i = 0; i < KitName.Length; i++)
        {
            int track = i;
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 20);
            var stats = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            stats.AddThemeConstantOverride("separation", 13);
            row.AddChild(stats);
            _kitProgress[i] = MakeLabel("", _fontBody, 33, Colors.White, HorizontalAlignment.Left);
            stats.AddChild(_kitProgress[i]);
            var level = new HBoxContainer();
            level.AddThemeConstantOverride("separation", 7);
            stats.AddChild(level);
            for (int j = 0; j < CabUpgradeRules.MaxLevel; j++)
            {
                _kitLevels[i, j] = new ColorRect
                {
                    CustomMinimumSize = new Vector2(0, 10),
                    SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
                };
                level.AddChild(_kitLevels[i, j]);
            }
            _kitValue[i] = MakeLabel("", _fontBody, 26, Hex("79f5fa"), HorizontalAlignment.Left);
            _kitValue[i].AutowrapMode = TextServer.AutowrapMode.WordSmart;
            stats.AddChild(_kitValue[i]);
            var pin = MakePixelButton("TRACK", false, 115, 54);
            pin.Name = "TrackUpgrade" + i;
            pin.Pressed += () => TrackKit(track);
            _kitTrack[i] = pin;
            row.AddChild(pin);
            var buy = MakePixelButton("", false, 211, 109);
            buy.Name = "BuyUpgrade" + i;
            buy.Pressed += () => PurchaseKit(track);
            _kitBuy[i] = buy;
            row.AddChild(buy);
            _mechanic.AddChild(WrapDarkBox("Upgrade" + i, row));
        }
        return _mechanic;
    }

    private static string KitPct(int track, int rank)
    {
        int change = Percent[track] * rank;
        return $"{(change > 0 ? "+" : "")}{change}%";
    }

    private static string KitEffect(int track, int rank)
    {
        return $"{KitPct(track, rank)} {Benefit[track]}";
    }

    private void UpdateUpgradeRows(RunRecordManager.RunRecordData data)
    {
        _workshopWallet.Text = $"CAB GARAGE     /     {data.Scrap:N0} SCRAP";
        if (!_mechanic.Visible) return;
        int cab = _kart.VehicleOption;
        int cheapest = CabUpgradeRules.NextCost(data, cab);
        for (int i = 0; i < KitName.Length; i++)
        {
            int level = CabUpgradeRules.Level(data, cab, i);
            int price = CabUpgradeRules.Cost(level);
            bool full = level == CabUpgradeRules.MaxLevel;
            _kitProgress[i].Text = $"{KitName[i]}    {level} / {CabUpgradeRules.MaxLevel}";
            _kitValue[i].Text = full
                ? KitEffect(i, level)
                : $"Now {KitPct(i, level)} / Next {KitPct(i, level + 1)} {Benefit[i]}";
            _kitBuy[i].Text = full ? "MAXED" : price > data.Scrap
                ? $"{price} SCRAP\n{price - data.Scrap} SHORT"
                : $"FIT\n{price} SCRAP";
            _kitTrack[i].Disabled = full;
            _kitTrack[i].Text = data.TrackedKit == cab * CabUpgradeRules.TrackCount + i ? "UNPIN" : "TRACK";
            _kitBuy[i].Disabled = full || price > data.Scrap;
            _kitBuy[i].TooltipText = full ? "Fully upgraded" : price > data.Scrap ?
                $"Earn {price - data.Scrap} more Scrap" : $"Fit {KitName[i].ToLowerInvariant()} level {level + 1}";
            ApplyPixelButtonStyle(_kitBuy[i], !_kitBuy[i].Disabled);
            _kitBuy[i].AddThemeColorOverride("font_disabled_color", Hex(full ? "fcd34d" : "a7b9d1"));
            for (int j = 0; j < CabUpgradeRules.MaxLevel; j++)
                _kitLevels[i,j].Color = Hex(j < level ? "ffcd41" : "293956");
        }
        _fleetStatus.Text = cheapest == 0 ? "FULLY UPGRADED" :
            cheapest > data.Scrap ? $"EARN {cheapest - data.Scrap} MORE SCRAP FOR THE NEXT PART" : "UPGRADES STAY WITH THIS CAB";
        _fleetHint.Text = cheapest == CabUpgradeRules.Cost(0) && data.Scrap < cheapest
            ? "Clear Shift 1 for 30 Scrap. Fit parts here for solo runs."
            : "Smash crates or finish shifts for Scrap. Upgrades apply in solo play.";
    }

    private void PurchaseKit(int track)
    {
        if (_currentScreen != ShellScreen.Fleet || !_mechanic.Visible) return;
        int cab = _kart.VehicleOption;
        var data = RunRecordManager.Load();
        if (!CabUpgradeRules.TryBuy(data, cab, track)) return;
        if (data.TrackedKit == cab * CabUpgradeRules.TrackCount + track) data.TrackedKit = -1;
        if (!RunRecordManager.TrySave(data))
        {
            _fleetStatus.Text = "SAVE FAILED   /   NO PART FITTED";
            _fleetStatus.AddThemeColorOverride("font_color", Hex("ff4567"));
            return;
        }
        // RefreshFleet can disable the pressed Buy (maxed or out of Scrap) and may
        // release its focus, so remember the focus owner before the rows rebuild.
        Control focused = GetViewport()?.GuiGetFocusOwner();
        RefreshFleet(data);
        int level = CabUpgradeRules.Level(data, cab, track);
        _fleetStatus.Text = $"{KitName[track]} {level} FITTED    /    {KitEffect(track, level).ToUpperInvariant()}";
        ConfigureScreenFocus(_fleetScreen, refresh: true);
        if (_kitBuy[track].Disabled || focused is BaseButton { Disabled: true })
            _upgradeTab.GrabFocus();
        AudioManager.Instance?.PlayLocal(AudioManager.Cue.Cash, -7f);
    }
}
