using Application.Chapters.Paragraphs;
using Domain.Constants;
using Domain.Seo;

namespace Sareed_novels_backend.Tests.Unit;

/// <summary>
/// The thin-chapter rule (<see cref="ChapterPages"/>) as the SEO worker applies it (isThinChapter in the web app's
/// src/utils/seo.js): fewer than 50 letters and digits in the text readers see, every paragraph kind counted as the
/// API serves it, punctuation and markup not counted.
/// </summary>
public class ChapterPagesTests
{
    [Theory]
    // A chapter titled «.» whose body is «..», an empty test post, a part's title page.
    [InlineData(0, "..")]
    [InlineData(5, "تجربة")]
    [InlineData(10, "الجزء الأول")]
    // Punctuation, spaces and a scene break's stars count nothing; digits of both kinds count.
    [InlineData(0, "،؛؟!... «» — * * *")]
    [InlineData(11, "عام ٢٠٢٦", "2026")]
    // Tashkeel are marks, not letters; tatweel is a letter, as \p{L} counts it in the web app.
    [InlineData(4, "مُحَمَّدٌ")]
    [InlineData(7, "جمـــيل")]
    // A letter outside the Basic Multilingual Plane counts once, as JavaScript's /u counts code points.
    [InlineData(1, "𝒜")]
    public void Letters_are_letters_and_digits(int expected, params string[] texts) =>
        Assert.Equal(expected, ChapterPages.Letters(texts));

    [Fact]
    public void Fifty_letters_is_enough_and_forty_nine_is_thin()
    {
        Assert.False(ChapterPages.IsThin([new string('ب', 30), new string('ت', 20)]));
        Assert.True(ChapterPages.IsThin([new string('ب', 30), new string('ت', 19), null, ""]));
        Assert.True(ChapterPages.IsThin([]));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(0, true)]
    [InlineData(49, true)]
    [InlineData(50, false)]
    [InlineData(3000, false)]
    public void Only_a_chapter_of_fewer_than_fifty_words_can_be_thin(int? words, bool canBeThin) =>
        Assert.Equal(canBeThin, ChapterPages.CanBeThin(words));

    [Fact]
    public void A_chapter_of_fifty_words_has_at_least_fifty_letters()
    {
        // Why CanBeThin may skip reading the paragraphs: a counted word has a letter or digit (ChapterWords).
        var text = string.Join(' ', Enumerable.Repeat("و", 50));
        Assert.Equal(50, ChapterWords.InText(text));
        Assert.False(ChapterPages.IsThin([text]));
    }

    [Fact]
    public void Counts_the_text_as_the_api_serves_it_markup_and_references_not_counted()
    {
        var paragraphs = new[]
        {
            ChapterFormat.Read("<p><strong>..</strong>&nbsp;&amp;</p>", ParagraphKinds.Text, null),
            ChapterFormat.Read("* * *", ParagraphKinds.Break, null),
            ChapterFormat.Read("https://img.example/a.webp", ParagraphKinds.Image, "صورة"),
            ChapterFormat.Read("<em>بيت</em>", ParagraphKinds.Center, null)
        };

        // «صورة» (the caption, not the address) and «بيت»: 7 letters.
        Assert.Equal(7, ChapterPages.Letters(paragraphs.Select(p => p.VisibleText)));
    }
}
