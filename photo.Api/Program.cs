using photo.Infrastructure;
using photo.Api.Features.Health;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();

var connectionString = builder.Configuration.GetConnectionString("photo")
    ?? throw new InvalidOperationException("Connection string 'photo' is not configured.");

builder.Services.AddInfrastructure(connectionString);

var app = builder.Build();

app.MapDefaultEndpoints();
app.MapHealthEndpoints();

app.Run();

public partial class Program;
