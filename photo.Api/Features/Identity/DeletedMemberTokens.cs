using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using photo.Domain.Features.Identity;
using photo.Infrastructure.Data;

namespace photo.Api.Features.Identity;

/// <summary>
/// Access tokens outlive a sign-in, so after Account Deletion any token the Member still holds must stop working
/// at once: every validated token is checked against the account, and a deleted Member's is refused (401).
/// The same check notes a sign-in with no Member profile at all (see <see cref="MemberProfileGate"/>).
/// </summary>
public static class DeletedMemberTokens
{
    public static IServiceCollection RejectTokensOfDeletedMembers(this IServiceCollection services) =>
        services.PostConfigureAll<JwtBearerOptions>(options =>
        {
            options.Events ??= new JwtBearerEvents();
            var earlier = options.Events.OnTokenValidated;
            options.Events.OnTokenValidated = async context =>
            {
                await earlier(context);
                if (context.Result is not null) return;

                var sub = context.Principal?.FindFirst("sub")?.Value ?? context.Principal?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
                if (!Guid.TryParse(sub, out var id)) return;

                var db = context.HttpContext.RequestServices.GetRequiredService<PhotoDbContext>();
                var memberId = new MemberId(id);
                var account = await db.Users.Where(u => u.Id == memberId)
                    .Select(u => new { Deleted = u is DeletedMember })
                    .FirstOrDefaultAsync(context.HttpContext.RequestAborted);

                if (account is null) MemberProfileGate.MarkMissing(context.HttpContext);
                else if (account.Deleted) context.Fail("This account has been deleted.");
            };
        });
}
