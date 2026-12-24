namespace Good.Merge.Engine;

/// <summary>One validated zone with the lookups the rules need.</summary>
public sealed class ZoneContent
{
    private readonly Dictionary<(string A, string B), RecipeDef> _pairs = [];
    private readonly HashSet<string> _rewardTargets;

    public ZoneContent(
        ZoneManifest manifest,
        ZoneDef zone,
        BoardDef board,
        IReadOnlyList<ItemDef> items,
        IReadOnlyList<GeneratorDef> generators,
        IReadOnlyList<RecipeDef> recipes,
        IReadOnlyList<ProjectDef> projects,
        IReadOnlyList<DecorationDef> decorations,
        IReadOnlyList<OrderDef> orders,
        IReadOnlyList<ChallengeDef> challenges,
        IReadOnlyList<RewardDef> rewards,
        LayoutDef layout,
        IReadOnlyDictionary<string, AssetDef> assets,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> localization)
    {
        Manifest = manifest;
        Zone = zone;
        Board = board;
        Items = items;
        Generators = generators;
        Recipes = recipes;
        Projects = projects;
        Decorations = decorations;
        Orders = orders;
        Challenges = challenges;
        Rewards = rewards;
        Layout = layout;
        Assets = assets;
        Localization = localization;

        // The first definition wins; the validator reports duplicates.
        ItemsById = Index(items, x => x.Id);
        GeneratorsById = Index(generators, x => x.Id);
        RecipesById = Index(recipes, x => x.Id);
        ProjectsById = Index(projects, x => x.Id);
        DecorationsById = Index(decorations, x => x.Id);
        OrdersById = Index(orders, x => x.Id);
        ChallengesById = Index(challenges, x => x.Id);
        RewardsById = Index(rewards, x => x.Id);
        SlotsById = Index(layout.Slots, x => x.Id);
        ProjectByStyle = projects.SelectMany(p => p.Decorations.Select(d => (d, p))).DistinctBy(x => x.d).ToDictionary(x => x.d, x => x.p, StringComparer.Ordinal);
        _rewardTargets = [.. rewards.SelectMany(r => r.Actions).Select(a => Target(a)).OfType<string>()];
        BuildPairs();
    }

    public ZoneManifest Manifest { get; }

    public string ZoneId => Manifest.ZoneId;

    public ZoneDef Zone { get; }

    public BoardDef Board { get; }

    public IReadOnlyList<ItemDef> Items { get; }

    public IReadOnlyList<GeneratorDef> Generators { get; }

    public IReadOnlyList<RecipeDef> Recipes { get; }

    public IReadOnlyList<ProjectDef> Projects { get; }

    public IReadOnlyList<DecorationDef> Decorations { get; }

    public IReadOnlyList<OrderDef> Orders { get; }

    public IReadOnlyList<ChallengeDef> Challenges { get; }

    public IReadOnlyList<RewardDef> Rewards { get; }

    public LayoutDef Layout { get; }

    public IReadOnlyDictionary<string, AssetDef> Assets { get; }

    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Localization { get; }

    public IReadOnlyDictionary<string, ItemDef> ItemsById { get; }

    public IReadOnlyDictionary<string, GeneratorDef> GeneratorsById { get; }

    public IReadOnlyDictionary<string, RecipeDef> RecipesById { get; }

    public IReadOnlyDictionary<string, ProjectDef> ProjectsById { get; }

    public IReadOnlyDictionary<string, DecorationDef> DecorationsById { get; }

    public IReadOnlyDictionary<string, OrderDef> OrdersById { get; }

    public IReadOnlyDictionary<string, ChallengeDef> ChallengesById { get; }

    public IReadOnlyDictionary<string, RewardDef> RewardsById { get; }

    public IReadOnlyDictionary<string, SlotDef> SlotsById { get; }

    public IReadOnlyDictionary<string, ProjectDef> ProjectByStyle { get; }

    /// <summary>Item pairs that more than one recipe claims. Valid content has none.</summary>
    public IReadOnlyList<(string A, string B)> AmbiguousPairs { get; private set; } = [];

    /// <summary>True when something must be granted by a reward before it is available.</summary>
    public bool IsRewardGated(string id) => _rewardTargets.Contains(id);

    /// <summary>The recipe for an unordered pair of items, ignoring whether the player has unlocked it.</summary>
    public RecipeDef? FindRecipe(string itemA, string itemB) => _pairs.GetValueOrDefault(Pair(itemA, itemB));

    public IEnumerable<ItemDef> Matching(Requirement requirement) =>
        requirement.ItemId is { } id ? (ItemsById.TryGetValue(id, out var item) ? [item] : []) : Items.Where(requirement.Matches);

    /// <summary>Localized text with fallback to the zone's default locale, which validation guarantees.</summary>
    public string Text(string key, string? locale = null)
    {
        for (var tag = locale; !string.IsNullOrEmpty(tag); tag = tag.LastIndexOf('-') is var cut and > 0 ? tag[..cut] : null)
        {
            if (Localization.TryGetValue(tag, out var texts) && texts.TryGetValue(key, out var text))
            {
                return text;
            }
        }

        return Localization.TryGetValue(Manifest.DefaultLocale, out var fallback) && fallback.TryGetValue(key, out var value) ? value : key;
    }

    private static string? Target(RewardAction a) => a.Type switch
    {
        "unlockGenerator" => a.GeneratorId,
        "unlockRecipe" => a.RecipeId,
        "unlockDecoration" => a.DecorationId,
        "unlockProject" => a.ProjectId,
        _ => null,
    };

    private static Dictionary<string, T> Index<T>(IEnumerable<T> source, Func<T, string> id) => source.DistinctBy(id).ToDictionary(id, StringComparer.Ordinal);

    private static (string, string) Pair(string a, string b) => string.CompareOrdinal(a, b) <= 0 ? (a, b) : (b, a);

    private void BuildPairs()
    {
        var ambiguous = new HashSet<(string, string)>();
        foreach (var recipe in Recipes)
        {
            var first = Matching(recipe.Inputs[0]).ToList();
            var second = recipe.Inputs.Count > 1 ? Matching(recipe.Inputs[1]).ToList() : first;
            foreach (var a in first)
            {
                foreach (var b in second)
                {
                    // One input entry means two items that both match it, so a tag allows mixed pairs.
                    var key = Pair(a.Id, b.Id);
                    if (!_pairs.TryAdd(key, recipe) && _pairs[key] != recipe)
                    {
                        ambiguous.Add(key);
                    }
                }
            }
        }

        AmbiguousPairs = [.. ambiguous];
    }
}
