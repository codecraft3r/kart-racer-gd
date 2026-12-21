using Godot;
using System;
using System.Collections.Generic;
using Slot = CosmeticCatalog.CosmeticSlot;

public partial class RetroNeonCabShell
{
    private Control _fleetScreen;
    private MenuCab _fleetPreview;
    private Label _fleetCab, _fleetBadge, _fleetHint, _fleetStatus;
    private Button _fleetBack, _damagePreview;
    private bool _showDamage;
    private static readonly string[] SlotLabels = { "PAINT", "ROOF", "UNDERGLOW", "DRIFT TRAIL", "DRIVER BADGE" };
    private readonly Dictionary<Slot, (Label Name, ColorRect Swatch, Button Prev, Button Next)> _styleRows = new();

    private Control BuildFleetScreen()
    {
        var screen = FullRectControl("FleetScreen");
        screen.AddChild(FullRectColor("FleetBackdrop", Hex("06091aee")));
        var panel = AddScrollablePanel(screen, "FleetWorkshop", 1510, 866);
        var layout = new HBoxContainer();
        layout.AddThemeConstantOverride("separation", 40);
        panel.AddChild(layout);
        var stage = new VBoxContainer { CustomMinimumSize = new Vector2(656, 0),
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, Alignment = BoxContainer.AlignmentMode.Center };
        stage.AddThemeConstantOverride("separation", 12);
        layout.AddChild(stage);
        _workshopWallet = MakeLabel("", _arcade, 34, Hex("ffcd41"), HorizontalAlignment.Center);
        _workshopWallet.AddThemeColorOverride("font_outline_color", Hex("120a20"));
        _workshopWallet.AddThemeConstantOverride("outline_size", 5);
        stage.AddChild(_workshopWallet);
        var selector = new HBoxContainer();
        stage.AddChild(selector);
        selector.AddChild(CabArrow(-1));
        _fleetCab = MakeLabel("", _arcade, 44, Hex("fff8e5"), HorizontalAlignment.Center);
        _fleetCab.AddThemeColorOverride("font_outline_color", Hex("120a20"));
        _fleetCab.AddThemeConstantOverride("outline_size", 6);
        _fleetCab.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        selector.AddChild(_fleetCab);
        selector.AddChild(CabArrow(1));
        _fleetPreview = new MenuCab { Name = "WorkshopPreview", CloseUp = true, CustomMinimumSize = new Vector2(0, 355) };
        stage.AddChild(_fleetPreview);
        var inspection = new HBoxContainer();
        inspection.AddThemeConstantOverride("separation", 12);
        stage.AddChild(inspection);
        var spin = MakePixelButton("ROTATE   /   DRAG", false, 288, 57);
        spin.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        spin.Name = "RotatePreview";
        spin.Pressed += () => _fleetPreview.Turn(Mathf.Pi / 2f);
        inspection.AddChild(spin);
        _damagePreview = MakePixelButton("VIEW DAMAGE", false, 286, 57);
        _damagePreview.Name = "DamagePreview";
        _damagePreview.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _damagePreview.TooltipText = "Preview panel damage without affecting your cab";
        _damagePreview.Pressed += () =>
        {
            _showDamage = !_showDamage;
            RefreshInspection();
        };
        inspection.AddChild(_damagePreview);
        _fleetBadge = MakeLabel("", _condensed, 29, Hex("ffcd41"), HorizontalAlignment.Center);
        stage.AddChild(_fleetBadge);
        _fleetHint = MakeLabel("", _fontBody, 25, Hex("b7ccee"), HorizontalAlignment.Center);
        _fleetHint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        _fleetHint.CustomMinimumSize = new Vector2(0, 60);
        stage.AddChild(_fleetHint);

        var options = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center,
            CustomMinimumSize = new Vector2(610, 0) };
        options.AddThemeConstantOverride("separation", 14);
        layout.AddChild(options);
        var tabs = new HBoxContainer();
        tabs.AddThemeConstantOverride("separation", 10);
        options.AddChild(tabs);
        _styleTab = WorkshopTab("STYLE", false);
        _upgradeTab = WorkshopTab("UPGRADES", true);
        tabs.AddChild(_styleTab);
        tabs.AddChild(_upgradeTab);
        foreach (var tab in new[] { _styleTab, _upgradeTab })
        {
            tab.AddThemeFontOverride("font", _arcade);
            tab.AddThemeFontSizeOverride("font_size", 34);
        }
        _styleChoices = new VBoxContainer();
        _styleChoices.AddThemeConstantOverride("separation", 10);
        options.AddChild(_styleChoices);
        options.AddChild(BuildUpgrades());
        foreach (var slot in Enum.GetValues<Slot>())
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 15);
            var previous = StyleArrow(slot, -1);
            var next = StyleArrow(slot, 1);
            row.AddChild(previous);
            var swatch = new ColorRect { CustomMinimumSize = new Vector2(9, 0) };
            row.AddChild(swatch);
            var words = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            words.AddThemeConstantOverride("separation", 0);
            words.AddChild(MakeLabel(SlotLabels[(int)slot], _arcade, 26, Hex("ffcd41"), HorizontalAlignment.Left));
            var name = MakeLabel("", _fontBody, 31, Colors.White, HorizontalAlignment.Left);
            name.Name = slot + "Choice";
            words.AddChild(name);
            row.AddChild(words);
            row.AddChild(next);
            _styleChoices.AddChild(WrapDarkBox(slot + "Row", row));
            _styleRows[slot] = (name, swatch, previous, next);
        }
        _fleetStatus = MakeLabel("", _condensed, 24, Hex("79f5fa"), HorizontalAlignment.Center);
        options.AddChild(_fleetStatus);
        _fleetBack = MakePixelButton("BACK TO MENU", false, 350, 65);
        _fleetBack.Name = "FleetBackButton";
        StyleAction(_fleetBack, false, 41);
        _fleetBack.Pressed += () => ShowScreen(ShellScreen.Main);
        options.AddChild(_fleetBack);
        return screen;
    }

    private Button StyleArrow(Slot slot, int direction)
    {
        var button = MakePixelButton(direction < 0 ? "<" : ">", false, 70, 66);
        button.Name = slot + (direction < 0 ? "Previous" : "Next");
        button.TooltipText = (direction < 0 ? "Previous " : "Next ") + SlotLabels[(int)slot].ToLowerInvariant();
        button.Pressed += () =>
        {
            CycleStyle(slot, direction);
            if (button.HasFocus()) EnsureFocusedControlVisible(button);
        };
        return button;
    }

    private static List<string> StyleChoices(RunRecordManager.RunRecordData data, Slot slot)
    {
        var choices = new List<string> { "" };
        foreach (var item in CosmeticCatalog.All)
            if (item.Slot == slot && RunRecordManager.HasCosmetic(data, item.Id)) choices.Add(item.Id);
        return choices;
    }

    private void CycleStyle(Slot slot, int direction)
    {
        var data = RunRecordManager.Load();
        int cab = _kart.VehicleOption;
        if (slot == Slot.Paint && cab == 5)
        {
            SelectCrownPaint(_kart.CrownPaintIndex + direction);
            RefreshFleet(data);
            return;
        }
        var choices = StyleChoices(data, slot);
        int index = choices.IndexOf(CabLoadout.Selected(data, cab, slot));
        string id = choices[Mathf.PosMod(index + direction, choices.Count)];
        if (!CabLoadout.Equip(data, cab, slot, id)) return;
        bool saved = RunRecordManager.TrySave(data);
        if (saved)
        {
            RefreshFleet(data);
            AudioManager.Instance?.PlayLocal(AudioManager.Cue.UiConfirm, -7f);
        }
        _fleetStatus.Text = saved ? "SAVED   /   " + SlotLabels[(int)slot] : "SAVE FAILED";
        _fleetStatus.AddThemeColorOverride("font_color", Hex(saved ? "79f5fa" : "ff4567"));
    }

    private void RefreshInspection()
    {
        _fleetPreview.ShowCar(_kart, _showDamage);
        _damagePreview.Text = _showDamage ? "VIEW INTACT" : "VIEW DAMAGE";
    }

    private void RefreshFleet(RunRecordManager.RunRecordData data)
    {
        int cab = _kart.VehicleOption;
        _kart.ApplyLocalStyle(data);
        _fleetCab.Text = _kart.VehicleName.ToUpperInvariant();
        RefreshInspection();
        _fleetStatus.Text = "CHANGES SAVE AUTOMATICALLY";
        _fleetStatus.AddThemeColorOverride("font_color", Hex("79f5fa"));
        foreach (var entry in _styleRows)
        {
            var slot = entry.Key;
            var row = entry.Value;
            string id = CabLoadout.Selected(data, cab, slot);
            if (slot == Slot.Paint && cab == 5)
                id = new[] { "taxi_yellow", "midnight_blue", "ivory" }[_kart.CrownPaintIndex];
            var item = CosmeticCatalog.Find(id);
            row.Name.Text = item?.Name.ToUpperInvariant() ?? "FACTORY";
            row.Swatch.Color = item.HasValue ? Color.FromString(item.Value.HexColor, Colors.White) : Hex("39476b");
            if (slot == Slot.Badge)
            {
                _fleetBadge.Text = $"{item?.Name ?? ""}  DISPATCH RANK {data.DispatchRank}".Trim();
                _fleetBadge.AddThemeColorOverride("font_color", item.HasValue ? row.Swatch.Color : Hex("fcd34d"));
            }
        }
        int price = CabUpgradeRules.NextCost(data, cab);
        _fleetHint.Text = "Earn finishes from achievements and Golden Fares.";
        if (price > 0)
            _fleetHint.Text += data.Scrap >= price ? "\nOpen Upgrades to fit a part." :
                $"\nSolo upgrades from {price} Scrap. Earn Scrap on shifts.";
        UpdateUpgradeRows(data);
    }
}
