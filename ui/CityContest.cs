using System;

// A recurring Vancouver competition circuit. Edited local Qwen role, hobby,
// contest and prize ideas. Pair each payoff with its own setup.
internal static class CityContest
{
    private static readonly string[] Jobs = {
        "ghostwriter", "data analyst", "product designer", "legal advisor",
        "brand strategist", "event planner", "sales rep", "creative director",
        "systems engineer", "support agent", "chef", "gardener",
        "photographer", "painter", "chess coach", "marketing manager"
    };
    private static readonly string[] Events = {
        "the Brainy Brain Race", "the Math Maze Race", "the Quantum Quest", "the Logic Logic Race",
        "the Linguistic Labyrinth", "speed gardening", "blindfold chess", "speed painting",
        "the Snowball Cup", "competitive napping", "the Ghostwriter Games", "the Rain Parade",
        "the Harbour Cook-Off", "extreme puzzling", "the Card Castle Cup", "the Bus Stop Games"
    };
    private static readonly (string setup, string payoff)[] Twists = {
        ("I took home a fifty-pound trophy.", "You're going to need the trunk."),
        ("First prize was a gift card.", "Fifty cents. For the gift shop."),
        ("I got a lifetime supply of snow.", "They left it on my porch in July."),
        ("I lost to a kid in a raincoat.", "I'm still paying for their lessons."),
        ("My mother was the only judge.", "I came third. There were two of us."),
        ("We tied for first place.", "I get the trophy on weekends."),
        ("The grand prize was a free cab ride.", "You got the email, right?"),
        ("The judges asked for my autograph.", "It was a damage waiver."),
        ("I got a medal for good sportsmanship.", "I had to give it back ten minutes later."),
        ("I thought it was a singles event.", "Apparently that just means no teams."),
        ("The prize was a ticket to the finals.", "I thought those WERE the finals."),
        ("They retired my number.", "And politely asked me to do the same.")
    };
    internal static string[] Next()
    {
        var rng = Random.Shared;
        var job = Jobs[rng.Next(Jobs.Length)];
        var contest = Events[rng.Next(Events.Length)];
        var twist = Twists[rng.Next(Twists.Length)];
        return new[] { $"My {job} signed me up for {contest}.", twist.setup, twist.payoff };
    }
}
