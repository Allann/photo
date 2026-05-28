namespace photo.Api.Features.Auth;

public sealed record RegisterRequest(string Email, string Alias, string Password);
