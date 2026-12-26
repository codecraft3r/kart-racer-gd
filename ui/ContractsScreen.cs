using Godot;
using System;
using System.Collections.Generic;

public partial class RetroNeonCabShell
{
    private Control _contractsScreen;
    private Button _contractsButton;
    private Label _contractDate;
    private Label _contractReward;
    private Label _contractHint;
    private readonly Label[] _contractJobs = new Label[3];
    private readonly Label[] _contractCounts = new Label[3];
    private readonly ProgressBar[] _contractMeters = new ProgressBar[3];
    private int _displayedDay;

    private bool _showAchievements;
    private int _achievementPage;
    private Label _contractsTitle;
    private VBoxContainer _dailyJobsBox;
    private VBoxContainer _achievementsBox;
    private Button _contractsViewToggleButton;
    private Label _achievementsPageLabel;
    private Button _achievementsPrevButton;
    private Button _achievementsNextButton;
    private readonly Label[] _achievementTitles = new Label[3];
    private readonly Label[] _achievementStatus = new Label[3];
    private readonly Label[] _achievementHints = new Label[3];
    private readonly Label[] _achievementRewards = new Label[3];

    private Control BuildContractsScreen()
    {
        Control screen = FullRectControl("ContractsScreen");
        screen.AddChild(FullRectColor("ContractsBackdrop", Hex("05091bed")));
        var panel = AddScrollablePanel(screen, "ContractBoard", 965, 705);
        var column = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        column.AddThemeConstantOverride("separation", 20);
        panel.AddChild(column);

        _contractDate = MakeLabel("", _fontBody, 26, Hex("79f5fa"), HorizontalAlignment.Left);
        column.AddChild(_contractDate);
        _contractsTitle = MakeLabel("DAILY CONTRACTS", _fontOrbitron, 45, Colors.White, HorizontalAlignment.Left);
        column.AddChild(_contractsTitle);

        _dailyJobsBox = new VBoxContainer { Name = "DailyJobsBox" };
        _dailyJobsBox.AddThemeConstantOverride("separation", 20);
        column.AddChild(_dailyJobsBox);

        for (int i = 0; i < _contractJobs.Length; i++)
        {
            var job = new VBoxContainer();
            job.AddThemeConstantOverride("separation", 10);
            var row = new HBoxContainer();
            _contractJobs[i] = MakeLabel("", _fontBody, 34, Colors.White, HorizontalAlignment.Left);
            _contractJobs[i].Name = $"ContractJob{i}";
            _contractJobs[i].SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _contractCounts[i] = MakeLabel("", _fontBody, 32, Hex("fcd34d"), HorizontalAlignment.Right);
            row.AddChild(_contractJobs[i]);
            row.AddChild(_contractCounts[i]);
            job.AddChild(row);
            var meter = new ProgressBar { Name = $"ContractMeter{i}", ShowPercentage = false,
                CustomMinimumSize = new Vector2(0, 10), MouseFilter = Control.MouseFilterEnum.Ignore };
            meter.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = Hex("25395d") });
            meter.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = Hex("79f5fa") });
            _contractMeters[i] = meter;
            job.AddChild(meter);
            _dailyJobsBox.AddChild(WrapDarkBox($"ContractRow{i}", job));
        }

        _contractReward = MakeLabel("", _fontBody, 28, Hex("fcd34d"), HorizontalAlignment.Center);
        _contractReward.Name = "ContractReward";
        _contractReward.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        column.AddChild(_contractReward);
        _contractHint = MakeLabel("", _fontBody, 24, Hex("b7ccee"), HorizontalAlignment.Center);
        column.AddChild(_contractHint);

        _achievementsBox = new VBoxContainer { Name = "AchievementsBox", Visible = false };
        _achievementsBox.AddThemeConstantOverride("separation", 14);
        column.AddChild(_achievementsBox);

        for (int i = 0; i < _achievementTitles.Length; i++)
        {
            var item = new VBoxContainer();
            item.AddThemeConstantOverride("separation", 4);
            var row = new HBoxContainer();
            _achievementTitles[i] = MakeLabel("", _fontBody, 28, Colors.White, HorizontalAlignment.Left);
            _achievementTitles[i].Name = $"AchievementTitle{i}";
            _achievementTitles[i].SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _achievementTitles[i].AutowrapMode = TextServer.AutowrapMode.WordSmart;
            _achievementStatus[i] = MakeLabel("", _fontBody, 24, Hex("fcd34d"), HorizontalAlignment.Right);
            _achievementStatus[i].Name = $"AchievementStatus{i}";
            row.AddChild(_achievementTitles[i]);
            row.AddChild(_achievementStatus[i]);
            item.AddChild(row);
            _achievementHints[i] = MakeLabel("", _fontBody, 20, Hex("b7ccee"), HorizontalAlignment.Left);
            _achievementHints[i].Name = $"AchievementHint{i}";
            _achievementHints[i].AutowrapMode = TextServer.AutowrapMode.WordSmart;
            item.AddChild(_achievementHints[i]);
            _achievementRewards[i] = MakeLabel("", _fontBody, 20, Hex("fcd34d"), HorizontalAlignment.Left);
            _achievementRewards[i].Name = $"AchievementReward{i}";
            _achievementRewards[i].AutowrapMode = TextServer.AutowrapMode.WordSmart;
            item.AddChild(_achievementRewards[i]);
            _achievementsBox.AddChild(WrapDarkBox($"AchievementRow{i}", item));
        }

        var nav = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        nav.AddThemeConstantOverride("separation", 12);
        _achievementsPrevButton = MakePixelButton("< PREV", false, 150, 50);
        _achievementsPrevButton.Name = "AchievementsPrevButton";
        _achievementsPrevButton.Pressed += () => ChangeAchievementPage(-1);
        nav.AddChild(_achievementsPrevButton);
        _achievementsPageLabel = MakeLabel("", _fontBody, 24, Hex("79f5fa"), HorizontalAlignment.Center);
        _achievementsPageLabel.Name = "AchievementsPageLabel";
        _achievementsPageLabel.CustomMinimumSize = new Vector2(180, 0);
        _achievementsPageLabel.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        nav.AddChild(_achievementsPageLabel);
        _achievementsNextButton = MakePixelButton("NEXT >", false, 150, 50);
        _achievementsNextButton.Name = "AchievementsNextButton";
        _achievementsNextButton.Pressed += () => ChangeAchievementPage(1);
        nav.AddChild(_achievementsNextButton);
        _achievementsBox.AddChild(nav);

        var actions = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        actions.AddThemeConstantOverride("separation", 16);
        _contractsViewToggleButton = MakePixelButton("ACHIEVEMENTS", false, 340, 55);
        _contractsViewToggleButton.Name = "ContractsViewToggleButton";
        _contractsViewToggleButton.Pressed += ToggleContractsView;
        actions.AddChild(_contractsViewToggleButton);
        var back = MakePixelButton("BACK", false, 220, 55);
        back.Name = "ContractsBackButton";
        back.Pressed += () => ShowScreen(ShellScreen.Main);
        actions.AddChild(back);
        column.AddChild(actions);
        SetContractsView(false);
        return screen;
    }

    private void SetContractsView(bool showAchievements)
    {
        _showAchievements = showAchievements;
        _contractsTitle.Text = showAchievements ? "ACHIEVEMENTS" : "DAILY CONTRACTS";
        _dailyJobsBox.Visible = !showAchievements;
        _contractDate.Visible = !showAchievements;
        _contractReward.Visible = !showAchievements;
        _contractHint.Visible = !showAchievements;
        _achievementsBox.Visible = showAchievements;
        if (_contractsScreen?.IsVisibleInTree() == true)
            ConfigureScreenFocus(_contractsScreen, refresh: true);
    }

    private void ToggleContractsView()
    {
        SetContractsView(!_showAchievements);
        RefreshContracts(RunRecordManager.Load());
        _contractsViewToggleButton.GrabFocus();
    }

    private void ChangeAchievementPage(int delta)
    {
        int pageCount = AchievementPageCount();
        _achievementPage = ((_achievementPage + delta) % pageCount + pageCount) % pageCount;
        RefreshContracts(RunRecordManager.Load());
    }

    private static int AchievementPageCount()
    {
        return Math.Max(1, (AchievementCatalog.All.Length + 2) / 3);
    }

    private void RefreshContracts(RunRecordManager.RunRecordData records)
    {
        int seed = DailyContracts.Today;
        _displayedDay = seed;
        bool today = records.DailyContractSeed == seed;
        bool paid = today && records.DailyContractRewardClaimed;
        int[] indices = DailyContracts.Selection(seed);
        _contractDate.Text = $"DISPATCH    /    {seed / 10000}-{seed / 100 % 100:00}-{seed % 100:00}    /    RESETS AT MIDNIGHT UTC";
        int finished = 0, xp = 0, scrap = 0, neon = 0, tech = 0;
        bool roll = false;
        for (int i = 0; i < indices.Length; i++)
        {
            var job = AchievementCatalog.DailyTemplates[indices[i]];
            int value = today && i < records.DailyContractProgress.Length ? Math.Clamp(records.DailyContractProgress[i], 0, job.Target) : 0;
            bool done = value >= job.Target;
            bool claimed = today && i < records.DailyContractClaimed.Length && records.DailyContractClaimed[i];
            if (done) finished++;
            _contractJobs[i].Text = job.Label.ToUpperInvariant();
            _contractCounts[i].Text = claimed ? "CLAIMED" : (done ? "COMPLETE" : $"{value:N0} / {job.Target:N0}");
            _contractCounts[i].AddThemeColorOverride("font_color", claimed || done ? Hex("44ffb0") : Hex("fcd34d"));
            _contractMeters[i].MaxValue = job.Target;
            _contractMeters[i].Value = value;
            ((StyleBoxFlat)_contractMeters[i].GetThemeStylebox("fill")).BgColor = claimed || done ? Hex("44ffb0") : Hex("79f5fa");
            xp += job.XpReward;
            scrap += job.ScrapReward;
            neon += job.NeonReward;
            tech += job.TechReward;
            roll |= job.GrantsDropRoll;
        }

        var rewards = new List<string> { $"{xp} XP" };
        if (scrap > 0) rewards.Add($"{scrap} SCRAP");
        if (neon > 0) rewards.Add($"{neon} NEON CELLS");
        if (tech > 0) rewards.Add($"{tech} TECH");
        if (roll) rewards.Add("1 DROP");
        rewards.Add($"SET BONUS +{DailyContracts.SetBonusScrap} SCRAP");
        _contractReward.Text = (paid ? "SET BONUS PAID   /   " : "FINISH ALL THREE   /   ") + string.Join("  •  ", rewards);
        _contractHint.Text = paid ? "Rewards collected. New jobs arrive tomorrow."
            : "Progress saves at the end of a shift or highway run. Each job pays on completion; set bonus pays once.";
        _contractsButton.Text = paid ? "DAILY JOBS   /   PAID" : $"DAILY JOBS   /   {finished} OF 3";

        RefreshAchievements(records);
    }

    private void RefreshAchievements(RunRecordManager.RunRecordData records)
    {
        int total = AchievementCatalog.All.Length;
        int pageCount = AchievementPageCount();
        _achievementPage = ((_achievementPage % pageCount) + pageCount) % pageCount;
        var unlocked = records.UnlockedAchievements ?? new List<string>();
        int earned = 0;
        for (int i = 0; i < total; i++)
        {
            if (unlocked.Contains(AchievementCatalog.All[i].Id))
                earned++;
        }
        _contractsViewToggleButton.Text = _showAchievements ? "DAILY JOBS" : $"ACHIEVEMENTS  {earned}/{total}";

        int start = _achievementPage * 3;
        _achievementsPageLabel.Text = $"PAGE {_achievementPage + 1}/{pageCount}";
        for (int slot = 0; slot < 3; slot++)
        {
            int index = start + slot;
            var card = _achievementHints[slot].GetParent().GetParent<Control>();
            card.Visible = index < total;
            if (index >= total) continue;
            var def = AchievementCatalog.All[index];
            bool has = unlocked.Contains(def.Id);
            _achievementTitles[slot].Text = def.Title;
            _achievementStatus[slot].Text = has ? "EARNED" : "OPEN";
            _achievementStatus[slot].AddThemeColorOverride("font_color", has ? Hex("44ffb0") : Hex("fcd34d"));
            _achievementHints[slot].Text = def.Description;
            _achievementRewards[slot].Text = BuildAchievementRewardText(def);
        }
    }

    private static string BuildAchievementRewardText(AchievementCatalog.AchievementDef def)
    {
        var parts = new List<string>();
        if (def.XpReward > 0) parts.Add($"{def.XpReward} XP");
        if (def.ScrapReward > 0) parts.Add($"{def.ScrapReward} SCRAP");
        if (def.NeonReward > 0) parts.Add($"{def.NeonReward} NEON");
        if (def.TechReward > 0) parts.Add($"{def.TechReward} TECH");
        if (!string.IsNullOrEmpty(def.CosmeticRewardId))
        {
            var cosmetic = CosmeticCatalog.Find(def.CosmeticRewardId);
            parts.Add(cosmetic.HasValue ? cosmetic.Value.Name.ToUpperInvariant() : def.CosmeticRewardId);
        }
        return parts.Count == 0 ? "NO REWARD" : string.Join("  •  ", parts);
    }
}
