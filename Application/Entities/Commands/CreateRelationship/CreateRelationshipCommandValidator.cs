using FluentValidation;

namespace Application.Entities.Commands.CreateRelationship;

/// <summary>A relationship's type and texts fit their columns: longer used to fail in the database with a 500.</summary>
public class CreateRelationshipCommandValidator : AbstractValidator<CreateRelationshipCommand>
{
    public CreateRelationshipCommandValidator()
    {
        RuleFor(x => x.RelationType)
            .NotEmpty()
            .WithMessage("اختر نوع العلاقة")
            .MaximumLength(WikiLimits.RelationType)
            .WithMessage($"يجب ألا يتجاوز نوع العلاقة {WikiLimits.RelationType} حرفًا");
        RuleFor(x => x.Label)
            .MaximumLength(WikiLimits.RelationshipLabel)
            .WithMessage($"يجب ألا يتجاوز وصف العلاقة {WikiLimits.RelationshipLabel} حرف");
        RuleFor(x => x.ReverseLabel)
            .MaximumLength(WikiLimits.RelationshipLabel)
            .WithMessage($"يجب ألا يتجاوز وصف العلاقة من الطرف الآخر {WikiLimits.RelationshipLabel} حرف");
        RuleFor(x => x.Description)
            .MaximumLength(WikiLimits.RelationshipDescription)
            .WithMessage($"يجب ألا يتجاوز شرح العلاقة {WikiLimits.RelationshipDescription} حرف");
    }
}
