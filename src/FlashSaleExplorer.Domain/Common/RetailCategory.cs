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
}
