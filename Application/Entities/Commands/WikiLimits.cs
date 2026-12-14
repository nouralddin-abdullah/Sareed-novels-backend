namespace Application.Entities.Commands;

/// <summary>
/// The lengths the wiki's columns hold (ApplicationDbContext), checked before saving so a longer value gets an Arabic
/// refusal (400) instead of a database error (500).
/// </summary>
public static class WikiLimits
{
    public const int ArticleTitle = 200;
    public const int RelationType = 50;
    public const int RelationshipLabel = 100;
    public const int RelationshipDescription = 1000;
}
