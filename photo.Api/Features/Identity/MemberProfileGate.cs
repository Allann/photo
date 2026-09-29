namespace photo.Api.Features.Identity;

/// <summary>
/// A valid Keycloak sign-in with no Member profile behind it (a registration that failed half way, a database
/// reset, or a login added in Keycloak by hand) may read, but every write is refused with a clear 403 rather than
/// failing deep in the database. Registering again with the same email and password restores the profile.
/// </summary>
public static class MemberProfileGate
{
    const string MissingKey = "photo.member-profile-missing";

    public const string Message = "This sign-in has no Member profile. Register again with the same email and password to finish setting up your account.";

    internal static void MarkMissing(HttpContext context) => context.Items[MissingKey] = true;

    public static IApplicationBuilder UseMemberProfileGate(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            if (Refuses(context))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(Message);
                return;
            }
            await next();
        });

    /// <summary>Writes from a profile-less sign-in, except to /auth, where registering fixes the account.</summary>
    internal static bool Refuses(HttpContext context) =>
        context.Items.ContainsKey(MissingKey)
        && !HttpMethods.IsGet(context.Request.Method)
        && !HttpMethods.IsHead(context.Request.Method)
        && !context.Request.Path.StartsWithSegments("/auth");
}
