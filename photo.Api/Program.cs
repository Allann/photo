using Keycloak.AuthServices.Authentication;
using Microsoft.EntityFrameworkCore;
using photo.Api.Features.Auth;
using photo.Api.Features.Health;
using photo.Api.Features.Members;
using photo.Infrastructure;
using photo.Infrastructure.Data;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddKeycloakWebApiAuthentication(builder.Configuration);
builder.Services.AddAuthorization();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<PhotoDbContext>();
    await db.Database.MigrateAsync();
}

app.UseAuthentication();
app.UseAuthorization();

app.MapDefaultEndpoints();
app.MapHealthEndpoints();
app.MapAuthEndpoints();
app.MapMemberEndpoints();

app.Run();

public partial class Program;
