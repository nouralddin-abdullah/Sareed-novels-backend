using Application.Entities.Validators;
using Application.Services;
using Application.Users;
using Application.Users.Commands.FollowUser;
using Domain.Exceptions;
using Domain.Repositories;
using MediatR;
using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace Application.Entities.Commands.UpdateEntity;

public class UpdateEntityCommandHandler(
    ILogger<UpdateEntityCommandHandler> logger,
    INovelEntityRepository entityRepository,
    IUserContext userContext,
    IFileUploadService fileUploadService) : IRequestHandler<UpdateEntityCommand, OperationResult>
{
    public async Task<OperationResult> Handle(UpdateEntityCommand request, CancellationToken cancellationToken)
    {
        var currentUser = userContext.GetCurrentUser() ?? throw new ForbidException("سجّل الدخول للمتابعة", "NotSignedIn");

        var entity = await entityRepository.GetEntityByIdAsync(request.EntityId);
        if (entity == null)
        {
            return new OperationResult
            {
                Success = false,
                Code = "EntityNotFound",
                Message = "هذا المدخل غير موجود"
            };
        }

        // Verify user owns the novel (using included Novel)
        if (entity.Novel == null || entity.Novel.AuthorId != currentUser.Id)
        {
            return new OperationResult { Success = false, Code = "NotOwner", Message = "هذا الإجراء متاح لكاتب الرواية فقط" };
        }

        // Check everything before writing anything.
        string? icon = null;
        if (request.Icon != null)
        {
            icon = EntityIconValidator.Normalize(request.Icon);
            if (icon == null)
            {
                return new OperationResult
                {
                    Success = false,
                    Code = "InvalidIcon",
                    Message = $"الأيقونة غير صالحة. الأيقونات المتاحة: {string.Join("، ", EntityIconValidator.GetValidIcons())}"
                };
            }
        }

        if (!string.IsNullOrEmpty(request.AttributesJson))
        {
            try
            {
                JsonSerializer.Deserialize<Dictionary<string, object>>(request.AttributesJson);
            }
            catch (JsonException)
            {
                return new OperationResult
                {
                    Success = false,
                    Code = "InvalidAttributes",
                    Message = "تعذّرت قراءة السمات. تأكد من صيغتها."
                };
            }
        }

        string? imageUrl = null;
        if (request.ImageFile != null)
        {
            using var stream = request.ImageFile.OpenReadStream();
            imageUrl = await fileUploadService.UploadEntityGalleryImageAsync(
                stream,
                request.ImageFile.ContentType,
                entity.Id.ToString()
            );
        }

        // Only the fields sent change, on the entry's own row (UpdateEntityAsync). Section and name keep their value
        // when sent empty; role and the descriptions are cleared by an empty value (the form binds "" as "").
        await entityRepository.UpdateEntityAsync(entity.Id, row =>
        {
            if (icon != null) row.Icon = icon;
            if (imageUrl != null) row.ImageUrl = imageUrl;
            if (!string.IsNullOrWhiteSpace(request.Section)) row.Section = request.Section;
            if (!string.IsNullOrWhiteSpace(request.Name)) row.Name = request.Name;
            if (request.ShortDescription != null) row.ShortDescription = Cleared(request.ShortDescription);
            if (request.Description != null) row.Description = Cleared(request.Description);
            if (request.Role != null) row.Role = Cleared(request.Role);
            if (!string.IsNullOrEmpty(request.AttributesJson)) row.AttributesJson = request.AttributesJson;
        });

        logger.LogInformation("Entity {EntityId} updated successfully", entity.Id);

        return new OperationResult
        {
            Success = true,
            Message = "حُفظ المدخل"
        };
    }

    /// <summary>An optional text as stored: null when it is empty or only whitespace.</summary>
    private static string? Cleared(string value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
