using Application.Users.Commands.FollowUser;
using System.ComponentModel.DataAnnotations;
using MediatR;
using Microsoft.AspNetCore.Http;

namespace Application.Entities.Commands.UpdateEntity;

public class UpdateEntityCommand : IRequest<OperationResult>
{
    public Guid EntityId { get; set; }
    public string? Section { get; set; }
    public string? Icon { get; set; }
    public string? Name { get; set; }
    // An empty value clears these (sent empty, a form field would otherwise bind as null and change nothing).
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? ShortDescription { get; set; }
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? Description { get; set; }
    [DisplayFormat(ConvertEmptyStringToNull = false)]
    public string? Role { get; set; }
    public IFormFile? ImageFile { get; set; }
    
    /// <summary>
    /// JSON string of attributes. Frontend should send: JSON.stringify({key: value, ...})
    /// </summary>
    public string? AttributesJson { get; set; }
}
