using Domain.Entities;

namespace Application.Entities.DTOs;

/// <summary>
/// The novel a wiki belongs to: its id, slug and title, which the wiki pages' breadcrumbs and «الرواية غير موجودة» need.
/// It comes with the sections (GET …/entities/sections) and with an entry (GET …/entities/{entityId}). Unlike
/// GET /api/novel/by-id/{id}, reading it counts no novel view, so the wiki pages don't add views to rankings and contests.
/// Null when the novel doesn't exist, or is a draft and the reader isn't its author (where by-id answers 404).
/// </summary>
public sealed record WikiNovelDTO(Guid Id, string Slug, string Title)
{
    public static WikiNovelDTO? Of(Novel? novel, bool isAuthor) =>
        novel == null || (novel.IsDraft && !isAuthor) ? null : new WikiNovelDTO(novel.Id, novel.Slug, novel.Title);
}
