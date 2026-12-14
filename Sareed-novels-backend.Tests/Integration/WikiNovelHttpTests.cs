using System.Net;
using System.Text.Json;
using Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Sareed_novels_backend.Tests.Integration;

/// <summary>
/// The wiki's sections and an entry carry their novel ({ id, slug, title }) for the wiki pages' breadcrumbs and
/// «الرواية غير موجودة», so the pages don't ask GET /api/novel/by-id, which counts a novel view. Null when there is no
/// such novel for the reader: none at all, or a draft of someone else's.
/// </summary>
[Collection(ReaderApiCollection.Name)]
public class WikiNovelHttpTests(SardApiFactory api)
{
    [Fact]
    public async Task The_sections_and_an_entry_carry_their_novel()
    {
        var author = await api.SignUp();
        var novel = await api.AddNovel(author);
        var entry = await AddEntry(novel);

        var sections = await (await api.Get($"/api/novels/{novel.Id}/entities/sections")).OkJson();
        AssertNovel(novel, sections.GetProperty("novel"));

        var read = await (await api.Get($"/api/novels/{novel.Id}/entities/{entry.Id}")).OkJson();
        AssertNovel(novel, read.GetProperty("novel"));
    }

    [Fact]
    public async Task A_draft_is_the_authors_only_and_an_unknown_novel_has_none()
    {
        var author = await api.SignUp();
        var reader = await api.SignUp();
        var draft = await api.AddNovel(author, isDraft: true);
        var entry = await AddEntry(draft);

        AssertNovel(draft, (await (await api.Get($"/api/novels/{draft.Id}/entities/sections", author)).OkJson()).GetProperty("novel"));
        AssertNovel(draft, (await (await api.Get($"/api/novels/{draft.Id}/entities/{entry.Id}", author)).OkJson()).GetProperty("novel"));

        foreach (var who in new[] { reader, null })
        {
            Assert.Equal(JsonValueKind.Null,
                (await (await api.Get($"/api/novels/{draft.Id}/entities/sections", who)).OkJson()).GetProperty("novel").ValueKind);
            Assert.Equal(JsonValueKind.Null,
                (await (await api.Get($"/api/novels/{draft.Id}/entities/{entry.Id}", who)).OkJson()).GetProperty("novel").ValueKind);
        }

        // As before, an unknown novel's wiki answers 200 with no sections; now it also says there is no novel.
        var unknown = await (await api.Get($"/api/novels/{Guid.NewGuid()}/entities/sections")).OkJson();
        Assert.Equal(0, unknown.GetProperty("sections").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, unknown.GetProperty("novel").ValueKind);
    }

    [Fact]
    public async Task Reading_the_wiki_counts_no_novel_view()
    {
        var author = await api.SignUp();
        var novel = await api.AddNovel(author);
        var entry = await AddEntry(novel);
        // A browser: requests without a user agent never count (VisitorContext), so this one must.
        var browser = api.CreateClient();
        browser.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Linux; Android 14) AppleWebKit/537.36 Chrome/131.0 Mobile Safari/537.36");

        (await browser.GetAsync($"/api/novels/{novel.Id}/entities/sections")).EnsureSuccessStatusCode();
        (await browser.GetAsync($"/api/novels/{novel.Id}/entities/{entry.Id}")).EnsureSuccessStatusCode();
        await Task.Delay(500); // a view is written in the background
        Assert.Equal(0, await Views(novel));

        // The call the wiki pages no longer make does count one: the check above can see a view.
        (await browser.GetAsync($"/api/novel/by-id/{novel.Id}")).EnsureSuccessStatusCode();
        for (var i = 0; i < 20 && await Views(novel) == 0; i++)
        {
            await Task.Delay(100);
        }
        Assert.True(await Views(novel) > 0);
    }

    private async Task<int> Views(Novel novel)
    {
        await using var db = api.Db();
        return await db.NovelViews.CountAsync(v => v.NovelId == novel.Id);
    }

    private async Task<NovelEntity> AddEntry(Novel novel)
    {
        var entry = new NovelEntity
        {
            Id = Guid.NewGuid(),
            NovelId = novel.Id,
            Section = "الشخصيات",
            Name = "سيف " + Seed.Marker(),
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        await using var db = api.Db();
        db.NovelEntities.Add(entry);
        await db.SaveChangesAsync();
        return entry;
    }

    private static void AssertNovel(Novel novel, JsonElement value)
    {
        Assert.Equal(novel.Id, value.GetProperty("id").GetGuid());
        Assert.Equal(novel.Slug, value.GetProperty("slug").GetString());
        Assert.Equal(novel.Title, value.GetProperty("title").GetString());
    }
}
