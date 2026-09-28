using Microsoft.EntityFrameworkCore;
using photo.Domain.Features.Critiques;
using photo.Infrastructure.Data;

namespace photo.Api.Features.Critique;

public sealed record CreateCriterionRequest(string Code, string Label, string Type, int SortOrder);

/// <summary>Only the label and sort order can change. A code (or type) in the body must match the existing one.</summary>
public sealed record UpdateCriterionRequest(string? Label, int? SortOrder, string? Code = null, string? Type = null);

/// <summary>
/// The Site Admin's configuration of Critique Criteria. Changes apply to subsequent Critiques;
/// recorded scores keep their criterion, so codes are immutable and scored criteria cannot be deleted.
/// </summary>
public static class CritiqueCriteriaEndpoints
{
    public static IEndpointRouteBuilder MapCritiqueCriteriaEndpoints(this IEndpointRouteBuilder app)
    {
        var admin = app.MapGroup("/admin/critique-criteria").RequireAuthorization(p => p.RequireRole("SiteAdmin"));

        admin.MapGet("/", List);
        admin.MapPost("/", Create);
        admin.MapMethods("/{code}", ["PATCH"], Update);
        admin.MapDelete("/{code}", Delete);

        return app;
    }

    private static async Task<IResult> List(PhotoDbContext db, CancellationToken ct) =>
        Results.Ok((await db.CritiqueCriteria.OrderBy(c => c.SortOrder).ThenBy(c => c.Code).ToListAsync(ct)).Select(ToResponse));

    private static async Task<IResult> Create(CreateCriterionRequest request, PhotoDbContext db, CancellationToken ct)
    {
        CritiqueCriterion criterion;
        try { criterion = CritiqueCriterion.Create(request.Code, request.Label, CriterionType.FromCode(request.Type), request.SortOrder); }
        catch (ArgumentException ex) { return Results.BadRequest(ex.Message); }

        if (await db.CritiqueCriteria.AnyAsync(c => c.Code == criterion.Code, ct))
            return Results.Conflict($"A criterion with code '{criterion.Code}' already exists.");

        db.CritiqueCriteria.Add(criterion);
        await db.SaveChangesAsync(ct);
        return Results.Created($"/admin/critique-criteria/{criterion.Code}", ToResponse(criterion));
    }

    private static async Task<IResult> Update(string code, UpdateCriterionRequest request, PhotoDbContext db, CancellationToken ct)
    {
        var criterion = await db.CritiqueCriteria.FirstOrDefaultAsync(c => c.Code == code, ct);
        if (criterion is null) return Results.NotFound();

        if (request.Code is not null && request.Code != criterion.Code)
            return Results.BadRequest("A criterion's code cannot be changed; recorded scores refer to it.");
        if (request.Type is not null && request.Type != criterion.Type.Code)
            return Results.BadRequest("A criterion's type cannot be changed; recorded scores refer to it.");

        try
        {
            if (request.Label is not null) criterion.Relabel(request.Label);
            if (request.SortOrder is { } sortOrder) criterion.MoveTo(sortOrder);
        }
        catch (ArgumentException ex) { return Results.BadRequest(ex.Message); }

        await db.SaveChangesAsync(ct);
        return Results.Ok(ToResponse(criterion));
    }

    private static async Task<IResult> Delete(string code, PhotoDbContext db, CancellationToken ct)
    {
        var criterion = await db.CritiqueCriteria.FirstOrDefaultAsync(c => c.Code == code, ct);
        if (criterion is null) return Results.NotFound();

        var scored = await db.Critiques.AnyAsync(
            c => EF.Property<List<CriterionScore>>(c, "_scores").Any(s => s.CriterionCode == code), ct);
        if (scored) return Results.Conflict("This criterion has recorded scores and cannot be deleted.");

        db.CritiqueCriteria.Remove(criterion);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static CriterionResponse ToResponse(CritiqueCriterion c) => new(c.Code, c.Label, c.Type.Code, c.SortOrder);
}
