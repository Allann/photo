using Keycloak.AuthServices.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication;
using photo.Api;
using photo.Api.Features.Auth;
using photo.Api.Features.Critique;
using photo.Api.Features.DevSeed;
using photo.Api.Features.Events;
using photo.Api.Features.Groups;
using photo.Api.Features.Health;
using photo.Api.Features.Identity;
using photo.Api.Features.ImageServing;
using photo.Api.Features.MemberGallery;
using photo.Api.Features.Members;
using photo.Api.Features.Posts;
using photo.Api.Features.Taxonomy;
using photo.Api.Features.Works;
using photo.Infrastructure;
using photo.Infrastructure.Data;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.AddAzureBlobClient("blobs");

builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddKeycloakWebApiAuthentication(builder.Configuration);
builder.Services.RejectTokensOfDeletedMembers();
builder.Services.AddSingleton<IClaimsTransformation, KeycloakRolesClaimsTransformation>();
builder.Services.AddAuthorization();
builder.Services.AddHostedService<GalleryLapseWorker>();
builder.Services.AddHostedService<GroupLifecycleWorker>();
builder.Services.AddSingleton<DataExportQueue>();
builder.Services.AddHostedService<DataExportWorker>();
builder.Services.Configure<SiteAdminOptions>(builder.Configuration.GetSection(SiteAdminOptions.Section));
builder.Services.AddScoped<SiteAdminBootstrap>();
builder.Services.AddHostedService<SiteAdminBootstrapWorker>();

// Local sample data for trying the web (the AppHost sets DevSeed__Enabled). Never runs outside Development.
if (builder.Environment.IsDevelopment() && builder.Configuration.GetValue<bool>("DevSeed:Enabled"))
    builder.Services.AddHostedService<DevSeeder>();

builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info.Title = "Photo API";
        document.Info.Contact = new() { Name = "JJ's Waste & Recycling", Email = "servicedesk@jjswaste.com.au" };
        return Task.CompletedTask;
    });
    options.AddDocumentTransformer<BearerSecuritySchemeTransformer>();
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    using var scope = app.Services.CreateScope();
    var db = scope.ServiceProvider.GetRequiredService<PhotoDbContext>();
    await db.Database.MigrateAsync();

    const string openApiDocument = "/openapi/v1.json";
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint(openApiDocument, "Photo API"));
    app.UseReDoc(options => options.SpecUrl(openApiDocument));
    app.MapScalarApiReference(options =>
        options.WithDefaultHttpClient(ScalarTarget.CSharp, ScalarClient.HttpClient));

    // The browser auto-launches the resource root; send it to the API reference UI
    // instead of an unmapped 404 ("No webpage was found").
    app.MapGet("/", () => Results.Redirect("/scalar/v1")).ExcludeFromDescription();
}

app.UseAuthentication();
app.UseMemberProfileGate();
app.UseAuthorization();

app.MapDefaultEndpoints();
app.MapHealthEndpoints();
app.MapAuthEndpoints();
app.MapMemberEndpoints();
app.MapDataExportEndpoints();
app.MapMemberTierEndpoints();
app.MapSiteAdminEndpoints();
app.MapTaxonomyEndpoints();
app.MapReparentProposalEndpoints();
app.MapGroupEndpoints();
app.MapGroupAdminEndpoints();
app.MapGroupLifecycleEndpoints();
app.MapModerationEndpoints();
app.MapEventEndpoints();
app.MapShootInviteEndpoints();
app.MapWorkEndpoints();
app.MapPostEndpoints();
app.MapCritiqueEndpoints();
app.MapCritiqueCriteriaEndpoints();
app.MapGalleryEndpoints();
app.MapSeriesEndpoints();
app.MapGalleryLapseEndpoints();
app.MapImageEndpoints();

app.Run();

public partial class Program;
