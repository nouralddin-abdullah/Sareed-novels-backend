using FluentValidation;

namespace Application.Entities.Commands.UpdateArticle;

/// <summary>An article's title fits its column (200): longer used to fail in the database with a 500.</summary>
public class UpdateArticleCommandValidator : AbstractValidator<UpdateArticleCommand>
{
    public UpdateArticleCommandValidator()
    {
        RuleFor(x => x.Title)
            .MaximumLength(WikiLimits.ArticleTitle)
            .When(x => x.Title != null)
            .WithMessage($"يجب ألا يتجاوز عنوان المقال {WikiLimits.ArticleTitle} حرف");
    }
}
