internal static class DailyCityRules
{
    public static bool Has(string id)
    {
        if (GameManager.Instance is not { IsDailyCity: true } game) return false;
        var (a, b) = MutatorRules.PickDailyMutators(game.DailyCitySeed);
        return MutatorRules.All[a].Id == id || MutatorRules.All[b].Id == id;
    }

    public static float RewardMultiplier
    {
        get
        {
            if (GameManager.Instance is not { IsDailyCity: true } game) return 1f;
            var (a, b) = MutatorRules.PickDailyMutators(game.DailyCitySeed);
            return MutatorRules.All[a].RewardMultiplier * MutatorRules.All[b].RewardMultiplier;
        }
    }

    public static int MinimumHealth(int allowedDamage) =>
        (Has("glass_cannons") ? 50 : 100) - allowedDamage;
}
