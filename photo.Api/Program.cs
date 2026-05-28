using Microsoft.EntityFrameworkCore;
using photo.Infrastructure;
using photo.Infrastructure.Data;
using photo.Api.Features.Health;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

var connectionString = builder.Configuration.GetConnectionString("photo")
    ?? throw new InvalidOperationException("Connection string 'photo' is not configured.");

builder.Services.AddInfrastructure(connectionString);

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<PhotoDbContext>();
    await db.Database.MigrateAsync();
}

app.MapDefaultEndpoints();
app.MapHealthEndpoints();

app.Run();

public partial class Program;
