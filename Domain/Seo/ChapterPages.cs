using System.Text;

namespace Domain.Seo;

/// <summary>
/// Which published chapters are worth a search result. A chapter is thin when the text readers see in it (a text,
/// center or quote paragraph's text without its markup, an image's caption, nothing for a scene break) has fewer than
/// <see cref="MinLetters"/> letters and digits: a chapter titled «.» whose body is «..», an empty test post, a part's
/// title page. A thin chapter still has its page, but the SEO worker marks it noindex and sitemap.xml leaves it out.
/// A chapter early access locks for a reader who isn't signed in is never thin: its text is behind the lock, not
/// missing. The Cloudflare SEO worker applies the same rule to the chapter the API serves (isThinChapter and
/// CHAPTER_MIN_LETTERS in the web app's src/utils/seo.js), so keep the two in step.
/// </summary>
public static class ChapterPages
{
    public const int MinLetters = 50;

    /// <summary>
    /// Whether a chapter of <paramref name="wordsCount"/> words (<see cref="Entities.Chapter.WordsCount"/>) can be thin:
    /// every counted word has a letter or digit, so a chapter of <see cref="MinLetters"/> words or more has at least as
    /// many letters. Null (not counted yet) can be anything.
    /// </summary>
    public static bool CanBeThin(int? wordsCount) => wordsCount is null or < MinLetters;

    /// <summary>Whether the visible texts of a chapter's paragraphs hold fewer than <see cref="MinLetters"/> letters and digits.</summary>
    public static bool IsThin(IEnumerable<string?> visibleTexts) => Letters(visibleTexts) < MinLetters;

    /// <summary>
    /// The letters and digits in <paramref name="visibleTexts"/>: Unicode letters of every kind (tatweel included, as the
    /// web app's <c>\p{L}</c> counts it) and decimal digits, counted per code point.
    /// </summary>
    public static int Letters(IEnumerable<string?> visibleTexts)
    {
        var count = 0;
        foreach (var text in visibleTexts)
        {
            if (string.IsNullOrEmpty(text))
            {
                continue;
            }

            foreach (var rune in text.EnumerateRunes())
            {
                if (Rune.IsLetterOrDigit(rune))
                {
                    count++;
                }
            }
        }

        return count;
    }
}
