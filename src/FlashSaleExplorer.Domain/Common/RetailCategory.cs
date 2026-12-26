namespace FlashSaleExplorer.Domain.Common;

public static class RetailCategory
{
    public const string Electronics = "electronics";
    public const string Apparel = "apparel";
    public const string HomeGarden = "home_garden";
    public const string Groceries = "groceries";
    public const string Beauty = "beauty";
    public const string SportsOutdoors = "sports_outdoors";
    public const string ToysGames = "toys_games";
    public const string Automotive = "automotive";
    public const string GeneralRetail = "general_retail";
    public const string Other = "other";

    public static readonly IReadOnlyList<string> All =
    [
        Electronics,
        Apparel,
        HomeGarden,
        Groceries,
        Beauty,
        SportsOutdoors,
        ToysGames,
        Automotive,
        GeneralRetail,
        Other
    ];

    private static readonly HashSet<string> ValidKeys = new(All, StringComparer.Ordinal);

    public static bool IsValid(string? key) =>
        !string.IsNullOrWhiteSpace(key) && ValidKeys.Contains(key);

    public static string NormalizeOrOther(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return Other;
        var key = value.Trim().ToLowerInvariant()
            .Replace(" ", "_")
            .Replace("&", "")
            .Replace("-", "_");
        return key switch
        {
            "electronics" or "electronique" or "électronique" => Electronics,
            "apparel" or "clothing" or "vetements" or "vêtements" => Apparel,
            "home" or "home_garden" or "homegarden" or "maison_et_jardin" => HomeGarden,
            "groceries" or "grocery" or "epicerie" or "épicerie" => Groceries,
            "beauty" or "beaute" or "beauté" => Beauty,
            "sports" or "sports_outdoors" or "sportspleinair" or "sports_et_plein_air" => SportsOutdoors,
            "toys" or "toys_games" or "jouets_et_jeux" => ToysGames,
            "automotive" or "auto" or "automobile" => Automotive,
            "general_retail" or "generalretail" or "commerce_general" or "commercegénéral" => GeneralRetail,
            _ => IsValid(key) ? key : Other
        };
    }
}
