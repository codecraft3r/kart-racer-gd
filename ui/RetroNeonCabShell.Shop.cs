using Godot;
using System;
using System.Collections.Generic;

public partial class RetroNeonCabShell
{
    private Control BuildChopShopScreen()
    {
        Control screen = FullRectControl("ChopShopScreen");
        screen.MouseFilter = Control.MouseFilterEnum.Stop;
        screen.AddChild(FullRectColor("ChopShopBackdrop", new Color(0.03f, 0.02f, 0.12f, 0.96f)));

        var vbox = new VBoxContainer
        {
            Name = "ChopShopColumn",
            AnchorLeft = 0.08f,
            AnchorRight = 0.92f,
            AnchorTop = 0.08f,
            AnchorBottom = 0.92f
        };
        vbox.AddThemeConstantOverride("separation", 12);
        screen.AddChild(vbox);

        vbox.AddChild(MakeLabel("GARAGE CHOP-SHOP", _fontOrbitron, 38, Hex("ff6187"), HorizontalAlignment.Center));
        _chopShopResourceLabel = MakeLabel("SCRAP: 0  •  NEON: 0  •  TECH: 0", _fontBody, 24, Hex("f5c451"), HorizontalAlignment.Center);
        _chopShopResourceLabel.Name = "ChopShopResourceLabel";
        vbox.AddChild(_chopShopResourceLabel);

        _chopShopFeedbackLabel = MakeLabel("", _fontBody, 20, Hex("ff6b8a"), HorizontalAlignment.Center);
        _chopShopFeedbackLabel.Name = "ChopShopFeedbackLabel";
        _chopShopFeedbackLabel.Visible = false;
        vbox.AddChild(_chopShopFeedbackLabel);

        var scroll = new ScrollContainer { Name = "ChopShopScroll", SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        vbox.AddChild(scroll);
        var list = new VBoxContainer { Name = "ChopShopList", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 10);
        scroll.AddChild(list);

        foreach (WeaponCatalog.WeaponDef def in WeaponCatalog.Craftables)
        {
            var card = new PanelContainer { Name = $"ChopCard_{def.Id}" };
            card.AddThemeStyleboxOverride("panel", MakePillStyle(Hex("ff6187")));
            var row = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", 12);
            card.AddChild(row);

            var info = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            info.AddChild(MakeLabel(def.Name, _fontOrbitron, 21, Colors.White, HorizontalAlignment.Left));
            info.AddChild(MakeLabel(def.DropHint, _fontBody, 17, Hex("9ad9ff"), HorizontalAlignment.Left));
            Label status = MakeLabel("", _fontBody, 18, Hex("fcd34d"), HorizontalAlignment.Left);
            _chopShopStatusLabels[def.Id] = status;
            info.AddChild(status);
            row.AddChild(info);

            string id = def.Id;
            Button craftBtn = MakePixelButton("CRAFT", false, 170.0f, 52.0f);
            craftBtn.Name = $"CraftButton_{id}";
            craftBtn.Pressed += () => TryCraftWeapon(id);
            _chopShopButtons[id] = craftBtn;
            row.AddChild(craftBtn);

            Button equipBtn = MakePixelButton("EQUIP", false, 140.0f, 52.0f);
            equipBtn.Name = $"EquipStartButton_{id}";
            equipBtn.Pressed += () => TryEquipStartingWeapon(id);
            _chopShopEquipButtons[id] = equipBtn;
            row.AddChild(equipBtn);

            list.AddChild(card);
        }

        Button back = MakePixelButton("BACK", false, 200.0f, 56.0f);
        back.Name = "ChopShopBackButton";
        back.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        back.Pressed += () => ShowScreen(ShellScreen.Main);
        vbox.AddChild(back);
        return screen;
    }

    private void RefreshChopShopScreen()
    {
        var records = RunRecordManager.Load();
        if (_chopShopResourceLabel != null)
            _chopShopResourceLabel.Text = $"SCRAP: {records.Scrap}  •  NEON: {records.NeonCells}  •  TECH: {records.ContrabandTech}";

        foreach (WeaponCatalog.WeaponDef def in WeaponCatalog.Craftables)
        {
            int tier = RunRecordManager.GetWeaponTier(records, def.Id);
            bool canAct = WeaponCatalog.CanCraftOrUpgrade(def.Id, tier, records.Scrap, records.NeonCells, records.ContrabandTech);
            if (_chopShopStatusLabels.TryGetValue(def.Id, out Label status))
            {
                status.Text = tier >= 2
                    ? $"MK.II MAX  •  AMMO {def.AmmoMk2}  •  DMG {def.DamageMk2}"
                    : tier == 1
                        ? $"MK.I OWNED  •  UPGRADE: {def.UpgradeScrap}S / {def.UpgradeNeon}N / {def.UpgradeTech}T"
                        : $"CRAFT MK.I: {def.CraftScrap}S / {def.CraftNeon}N / {def.CraftTech}T";
            }
            if (_chopShopButtons.TryGetValue(def.Id, out Button btn))
            {
                btn.Text = tier >= 2 ? "MAXED" : tier == 1 ? "UPGRADE MK.II" : "CRAFT MK.I";
                btn.Disabled = !canAct;
            }
            if (_chopShopEquipButtons.TryGetValue(def.Id, out Button eq))
            {
                bool equipped = string.Equals(records.EquippedStartingWeaponId, def.Id, StringComparison.Ordinal);
                eq.Text = equipped ? "EQUIPPED" : "EQUIP START";
                eq.Disabled = tier < 1 || equipped;
            }
        }
    }

    private static void ShowShopTransactionFeedback(Label label, string message)
    {
        if (label == null)
            return;
        label.Text = message;
        label.Visible = !string.IsNullOrWhiteSpace(message);
        label.AddThemeColorOverride("font_color", Hex("ff6b8a"));
    }

    private static void ClearShopTransactionFeedback(Label label)
    {
        if (label == null)
            return;
        label.Text = string.Empty;
        label.Visible = false;
    }

    public bool TryCraftWeapon(string weaponId)
    {
        bool ok = RunRecordManager.TryCraftOrUpgradeWeapon(weaponId);
        if (!ok)
            ShowShopTransactionFeedback(_chopShopFeedbackLabel, "CRAFT FAILED — NO CHANGES SAVED");
        else
            ClearShopTransactionFeedback(_chopShopFeedbackLabel);
        RefreshDispatchRankLabel();
        RefreshChopShopScreen();
        return ok;
    }

    public bool TryEquipStartingWeapon(string weaponId)
    {
        bool ok = RunRecordManager.TryEquipStartingWeapon(weaponId);
        if (!ok)
            ShowShopTransactionFeedback(_chopShopFeedbackLabel, "EQUIP FAILED — NO CHANGES SAVED");
        else
            ClearShopTransactionFeedback(_chopShopFeedbackLabel);
        RefreshChopShopScreen();
        return ok;
    }

    private Control BuildPermitsScreen()
    {
        Control screen = FullRectControl("PermitsScreen");
        screen.MouseFilter = Control.MouseFilterEnum.Stop;
        screen.AddChild(FullRectColor("PermitsBackdrop", new Color(0.02f, 0.04f, 0.14f, 0.96f)));

        var vbox = new VBoxContainer
        {
            Name = "PermitsColumn",
            AnchorLeft = 0.1f,
            AnchorRight = 0.9f,
            AnchorTop = 0.08f,
            AnchorBottom = 0.92f
        };
        vbox.AddThemeConstantOverride("separation", 14);
        screen.AddChild(vbox);

        Label title = MakeLabel("DISPATCHER PERMITS", _fontOrbitron, 38, Hex("79f5fa"), HorizontalAlignment.Center);
        vbox.AddChild(title);

        _permitsScrapLabel = MakeLabel("SCRAP: 0   •   RANK: 1", _fontBody, 24, Hex("f5c451"), HorizontalAlignment.Center);
        _permitsScrapLabel.Name = "PermitsScrapLabel";
        vbox.AddChild(_permitsScrapLabel);

        _permitsFeedbackLabel = MakeLabel("", _fontBody, 20, Hex("ff6b8a"), HorizontalAlignment.Center);
        _permitsFeedbackLabel.Name = "PermitsFeedbackLabel";
        _permitsFeedbackLabel.Visible = false;
        vbox.AddChild(_permitsFeedbackLabel);

        var scroll = new ScrollContainer { Name = "PermitsScroll", SizeFlagsVertical = Control.SizeFlags.ExpandFill, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled };
        vbox.AddChild(scroll);

        var list = new VBoxContainer { Name = "PermitsList", SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        list.AddThemeConstantOverride("separation", 12);
        scroll.AddChild(list);

        foreach (PermitCatalog.PermitDef permit in PermitCatalog.All)
        {
            var card = new PanelContainer { Name = $"PermitCard_{permit.Id}" };
            card.AddThemeStyleboxOverride("panel", MakePillStyle(Hex("35e7f2")));
            var row = new HBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            row.AddThemeConstantOverride("separation", 16);
            card.AddChild(row);

            var info = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            info.AddChild(MakeLabel(permit.Name.ToUpperInvariant(), _fontOrbitron, 22, Colors.White, HorizontalAlignment.Left));
            if (permit.DistrictIndex == 1)
                info.AddChild(MakeLabel("Harbor courier  /  $200 fare pays $240 with permit", _fontBody, 18, FareYellow, HorizontalAlignment.Left));
            info.AddChild(MakeLabel(permit.Description, _fontBody, 18, Hex("9ad9ff"), HorizontalAlignment.Left));
            Label status = MakeLabel($"RANK {permit.RequiredRank}  •  {permit.ScrapCost} SCRAP", _fontBody, 18, Hex("fcd34d"), HorizontalAlignment.Left);
            _permitStatusLabels[permit.Id] = status;
            info.AddChild(status);
            row.AddChild(info);

            string id = permit.Id;
            Button btn = MakePixelButton("UNLOCK", false, 180.0f, 54.0f);
            btn.Name = $"PermitButton_{id}";
            btn.Pressed += () => TryPurchasePermit(id);
            _permitButtons[id] = btn;
            row.AddChild(btn);

            list.AddChild(card);
        }

        Button back = MakePixelButton("BACK", false, 200.0f, 56.0f);
        back.Name = "PermitsBackButton";
        back.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        back.Pressed += () => ShowScreen(ShellScreen.Main);
        vbox.AddChild(back);

        return screen;
    }

    private void RefreshPermitsScreen()
    {
        RunRecordManager.RunRecordData records = RunRecordManager.Load();
        if (_permitsScrapLabel != null)
            _permitsScrapLabel.Text = $"SCRAP: {records.Scrap}   •   RANK: {records.DispatchRank}";

        foreach (PermitCatalog.PermitDef permit in PermitCatalog.All)
        {
            bool owned = RunRecordManager.HasPermit(records, permit.Id);
            bool canBuy = PermitCatalog.CanUnlock(permit.Id, records.DispatchRank, records.Scrap, records.UnlockedPermits);
            if (_permitStatusLabels.TryGetValue(permit.Id, out Label status))
            {
                status.Text = owned
                    ? "PERMIT ACTIVE"
                    : $"REQ RANK {permit.RequiredRank}  •  {permit.ScrapCost} SCRAP";
                status.AddThemeColorOverride("font_color", owned ? Hex("66ff99") : canBuy ? Hex("fcd34d") : Hex("ff77a2"));
            }
            if (_permitButtons.TryGetValue(permit.Id, out Button btn))
            {
                btn.Text = owned ? "OWNED" : $"BUY ({permit.ScrapCost})";
                btn.Disabled = !canBuy;
            }
        }
    }

    public bool TryPurchasePermit(string permitId)
    {
        bool ok = RunRecordManager.TryUnlockPermit(permitId);
        if (ok)
        {
            TaxiMode.Instance?.RefreshPermitCache();
            RefreshDispatchRankLabel();
            ClearShopTransactionFeedback(_permitsFeedbackLabel);
        }
        else
        {
            ShowShopTransactionFeedback(_permitsFeedbackLabel, "PERMIT FAILED — NO CHANGES SAVED");
        }
        RefreshPermitsScreen();
        return ok;
    }
}
