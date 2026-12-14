using FluentValidation;

namespace Application.Entities.Commands.UpdateRelationship;

/// <summary>A relationship's type and texts fit their columns: longer used to fail in the database with a 500.</summary>
public class UpdateRelationshipCommandValidator : AbstractValidator<UpdateRelationshipCommand>
{
    public UpdateRelationshipCommandValidator()
    {
        RuleFor(x => x.RelationType)
            .MaximumLength(WikiLimits.RelationType)
            .When(x => x.RelationType != null)
            .WithMessage($"يجب ألا يتجاوز نوع العلاقة {WikiLimits.RelationType} حرفًا");
        RuleFor(x => x.Label)
            .MaximumLength(WikiLimits.RelationshipLabel)
            .When(x => x.Label != null)
            .WithMessage($"يجب ألا يتجاوز وصف العلاقة {WikiLimits.RelationshipLabel} حرف");
        RuleFor(x => x.ReverseLabel)
            .MaximumLength(WikiLimits.RelationshipLabel)
            .When(x => x.ReverseLabel != null)
            .WithMessage($"يجب ألا يتجاوز وصف العلاقة من الطرف الآخر {WikiLimits.RelationshipLabel} حرف");
        RuleFor(x => x.Description)
            .MaximumLength(WikiLimits.RelationshipDescription)
            .When(x => x.Description != null)
            .WithMessage($"يجب ألا يتجاوز شرح العلاقة {WikiLimits.RelationshipDescription} حرف");
    }
}
