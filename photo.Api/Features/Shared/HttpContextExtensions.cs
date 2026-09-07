using System.Security.Claims;
using photo.Domain.Features.Identity;

namespace photo.Api.Features.Shared;

public static class HttpContextExtensions
{
    public static MemberId? GetMemberId(this HttpContext context)
    {
        var sub = context.User.FindFirst("sub")?.Value
                  ?? context.User.FindFirst(ClaimTypes.NameIdentifier)?.Value;
        if (sub is null || !Guid.TryParse(sub, out var guid)) return null;
        return new MemberId(guid);
    }
}
