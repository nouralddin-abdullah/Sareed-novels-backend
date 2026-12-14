namespace Application.Entities.DTOs;

public class SectionSummaryDTO
{
    public Guid? Id { get; set; } // ID of the section placeholder entity (for edit/delete)
    public string Name { get; set; } = default!;
    public string? Icon { get; set; }
}

public class SectionsResponseDTO
{
    public List<SectionSummaryDTO> Sections { get; set; } = new();
    public bool IsOwner { get; set; }

    /// <summary>The wiki's novel (<see cref="WikiNovelDTO"/>); null when there is no such novel for this reader.</summary>
    public WikiNovelDTO? Novel { get; set; }
}
