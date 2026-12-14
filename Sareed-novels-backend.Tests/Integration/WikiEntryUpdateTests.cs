using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Application.Entities.Commands.UpdateEntity;
using Application.Services;
using Application.Users;
using Domain.Entities;
using Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Sareed_novels_backend.Tests.Integration;

/// <summary>
/// Saving a wiki entry writes only the entry's own row. The entry is read untracked with its novel, articles, gallery
/// and relationships, and saving that graph used to write back every row it had read: the novel's (its counters
/// included, undoing a change made meanwhile) and the related entries', and it failed with a 500 when two
/// relationships joined the same two entries.
/// </summary>
public class WikiEntryUpdateTests(SqlServerDatabase database) : IClassFixture<SqlServerDatabase>
{
    [Fact]
    public async Task A_save_writes_the_entrys_own_row_only_even_with_two_relationships_to_the_same_entry()
    {
        var author = Seed.User();
        var novel = Seed.Novel(author, "wiki save");
        var saif = Entry(novel, "سيف");
        var salem = Entry(novel, "سالم");
        await using (var db = database.CreateContext())
        {
            db.Users.Add(author);
            db.Novels.Add(novel);
            db.NovelEntities.AddRange(saif, salem);
            db.EntityArticles.Add(new EntityArticle { Id = Guid.NewGuid(), EntityId = saif.Id, Title = "النشأة", Content = "<p>نص</p>" });
            db.EntityRelationships.AddRange(
                new EntityRelationship { Id = Guid.NewGuid(), SourceEntityId = saif.Id, TargetEntityId = salem.Id, RelationType = "family", Label = "ابن", ReverseLabel = "أب" },
                new EntityRelationship { Id = Guid.NewGuid(), SourceEntityId = salem.Id, TargetEntityId = saif.Id, RelationType = "rival", Label = "منافس", ReverseLabel = "منافس" });
            await db.SaveChangesAsync();
        }

        var log = new CommandLog();
        await using (var db = database.CreateContext(log))
        {
            var result = await Handler(db, author).Handle(
                new UpdateEntityCommand { EntityId = saif.Id, Name = "سيف الدين", Role = "البطل" }, CancellationToken.None);
            Assert.True(result.Success, result.Message);
        }

        var writes = log.Commands.Where(c => System.Text.RegularExpressions.Regex.IsMatch(c, @"\b(UPDATE|INSERT|DELETE|MERGE)\b")).ToList();
        var write = Assert.Single(writes);
        Assert.Contains("[NovelEntities]", write);
        Assert.DoesNotContain("[Novels]", write);
        Assert.DoesNotContain("[EntityArticles]", write);
        Assert.DoesNotContain("[EntityRelationships]", write);

        await using var read = database.CreateContext();
        var saved = await read.NovelEntities.SingleAsync(e => e.Id == saif.Id);
        Assert.Equal(("سيف الدين", "البطل"), (saved.Name, saved.Role));
        // The search columns follow the name, as before.
        Assert.Contains("سيف الدين", saved.SearchName);
        Assert.Equal("سالم", (await read.NovelEntities.SingleAsync(e => e.Id == salem.Id)).Name);
    }

    [Fact]
    public async Task A_save_doesnt_undo_a_change_to_the_novel_made_while_it_ran()
    {
        var author = Seed.User();
        var novel = Seed.Novel(author, "wiki counters");
        var entry = Entry(novel, "نوار");
        await using (var db = database.CreateContext())
        {
            db.Users.Add(author);
            db.Novels.Add(novel);
            db.NovelEntities.Add(entry);
            await db.SaveChangesAsync();
        }

        // The novel's title changes after the entry (with its novel) was read and before it is saved.
        var entities = Substitute.For<Domain.Repositories.INovelEntityRepository>();
        await using var db1 = database.CreateContext();
        var real = new NovelEntityRepository(db1);
        entities.GetEntityByIdAsync(entry.Id).Returns(async _ =>
        {
            var loaded = await real.GetEntityByIdAsync(entry.Id);
            await using var other = database.CreateContext();
            await other.Novels.Where(n => n.Id == novel.Id).ExecuteUpdateAsync(s => s.SetProperty(n => n.Title, "عنوان جديد"));
            return loaded;
        });
        entities.UpdateEntityAsync(entry.Id, Arg.Any<Action<NovelEntity>>())
            .Returns(call => real.UpdateEntityAsync(call.Arg<Guid>(), call.Arg<Action<NovelEntity>>()));

        var handler = new UpdateEntityCommandHandler(
            NullLogger<UpdateEntityCommandHandler>.Instance, entities, SignedIn(author), Substitute.For<IFileUploadService>());
        Assert.True((await handler.Handle(new UpdateEntityCommand { EntityId = entry.Id, Name = "نوار الساحرة" }, CancellationToken.None)).Success);

        await using var read = database.CreateContext();
        Assert.Equal("عنوان جديد", (await read.Novels.SingleAsync(n => n.Id == novel.Id)).Title);
        Assert.Equal("نوار الساحرة", (await read.NovelEntities.SingleAsync(e => e.Id == entry.Id)).Name);
    }

    [Fact]
    public async Task Only_the_fields_sent_change_and_empty_ones_clear_the_optional_texts()
    {
        var author = Seed.User();
        var novel = Seed.Novel(author, "wiki fields");
        var entry = Entry(novel, "ليون");
        entry.Role = "قائد";
        entry.ShortDescription = "قائد ثوري";
        entry.Description = "وصف طويل";
        await using (var db = database.CreateContext())
        {
            db.Users.Add(author);
            db.Novels.Add(novel);
            db.NovelEntities.Add(entry);
            await db.SaveChangesAsync();
        }

        await using (var db = database.CreateContext())
        {
            // Name and section sent empty keep their values; role and short description sent empty are cleared.
            var result = await Handler(db, author).Handle(new UpdateEntityCommand
            {
                EntityId = entry.Id, Name = " ", Section = "", Role = "", ShortDescription = "  "
            }, CancellationToken.None);
            Assert.True(result.Success, result.Message);
        }

        await using var read = database.CreateContext();
        var saved = await read.NovelEntities.SingleAsync(e => e.Id == entry.Id);
        Assert.Equal(("ليون", "الشخصيات", null, null, "وصف طويل"),
            (saved.Name, saved.Section, saved.Role, saved.ShortDescription, saved.Description));
    }

    private UpdateEntityCommandHandler Handler(Infrastructure.Persistence.ApplicationDbContext db, User author) =>
        new(NullLogger<UpdateEntityCommandHandler>.Instance, new NovelEntityRepository(db), SignedIn(author),
            Substitute.For<IFileUploadService>());

    private static NovelEntity Entry(Novel novel, string name) => new()
    {
        Id = Guid.NewGuid(),
        NovelId = novel.Id,
        Section = "الشخصيات",
        Name = name,
        CreatedAt = DateTime.UtcNow,
        UpdatedAt = DateTime.UtcNow
    };

    private static IUserContext SignedIn(User user)
    {
        var userContext = Substitute.For<IUserContext>();
        userContext.GetCurrentUser().Returns(new CurrentUser(user.Id, user.Email!, user.UserName!, user.DisplayName));
        return userContext;
    }
}

/// <summary>
/// Over the API: an empty form field clears an entry's optional texts; titles and labels longer than their columns get
/// an Arabic 400 instead of a database 500; a relationship says which entry it starts from.
/// </summary>
[Collection(ReaderApiCollection.Name)]
public class WikiEditHttpTests(SardApiFactory api)
{
    [Fact]
    public async Task An_empty_role_from_the_form_clears_it()
    {
        var author = await api.SignUp();
        var novel = await api.AddNovel(author);
        var entry = await AddEntry(novel, role: "قائد");

        var response = await api.Send(HttpMethod.Patch, $"/api/novels/{novel.Id}/entities/{entry.Id}", author,
            ReaderApi.Form(("Role", ""), ("Name", "ليون الثائر")));
        response.EnsureSuccessStatusCode();

        await using var db = api.Db();
        var saved = await db.NovelEntities.SingleAsync(e => e.Id == entry.Id);
        Assert.Equal(("ليون الثائر", null), (saved.Name, saved.Role));
    }

    [Fact]
    public async Task Too_long_titles_and_labels_are_refused_in_arabic_not_with_a_500()
    {
        var author = await api.SignUp();
        var novel = await api.AddNovel(author);
        var entry = await AddEntry(novel);
        var other = await AddEntry(novel);

        var article = await api.Send(HttpMethod.Post, $"/api/novels/{novel.Id}/entities/{entry.Id}/articles", author,
            JsonContent.Create(new { title = new string('ع', 201), content = "<p>نص</p>", orderIndex = 0 }));
        await AssertRefused(article);

        var relationship = await api.Send(HttpMethod.Post, $"/api/novels/{novel.Id}/entities/relationships", author,
            JsonContent.Create(new { sourceEntityId = entry.Id, targetEntityId = other.Id, relationType = "family", label = new string('ع', 101) }));
        await AssertRefused(relationship);
    }

    [Fact]
    public async Task A_relationship_says_which_entry_it_starts_from_on_both_sides()
    {
        var author = await api.SignUp();
        var novel = await api.AddNovel(author);
        var saif = await AddEntry(novel);
        var salem = await AddEntry(novel);
        await using (var db = api.Db())
        {
            db.EntityRelationships.Add(new EntityRelationship
            {
                Id = Guid.NewGuid(), SourceEntityId = salem.Id, TargetEntityId = saif.Id, RelationType = "family", Label = "أب", ReverseLabel = "ابن"
            });
            await db.SaveChangesAsync();
        }

        foreach (var (entry, label) in new[] { (saif, "ابن"), (salem, "أب") })
        {
            var read = await (await api.Get($"/api/novels/{novel.Id}/entities/{entry.Id}", author)).OkJson();
            var relationship = read.GetProperty("relationships").EnumerateArray().Single();
            Assert.Equal(salem.Id, relationship.GetProperty("sourceEntityId").GetGuid());
            Assert.Equal(label, relationship.GetProperty("label").GetString());
        }
    }

    private static async Task AssertRefused(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Matches(@"\p{IsArabic}", body.GetRawText());
    }

    private async Task<NovelEntity> AddEntry(Novel novel, string? role = null)
    {
        var entry = new NovelEntity
        {
            Id = Guid.NewGuid(),
            NovelId = novel.Id,
            Section = "الشخصيات",
            Name = "مدخل " + Seed.Marker(),
            Role = role,
            CreatedAt = DateTime.UtcNow,
            UpdatedAt = DateTime.UtcNow
        };
        await using var db = api.Db();
        db.NovelEntities.Add(entry);
        await db.SaveChangesAsync();
        return entry;
    }
}
