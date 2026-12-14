using FluentValidation;

namespace Application.Entities.Commands.AddArticle;

/// <summary>An article's title fits its column (200): longer used to fail in the database with a 500.</summary>
public class AddArticleCommandValidator : AbstractValidator<AddArticleCommand>
{
    public AddArticleCommandValidator()
    {
        RuleFor(x => x.Title)
            .MaximumLength(WikiLimits.ArticleTitle)
            .WithMessage($"يجب ألا يتجاوز عنوان المقال {WikiLimits.ArticleTitle} حرف");
    }
}
