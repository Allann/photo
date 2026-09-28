using Microsoft.EntityFrameworkCore;
using photo.Domain.Features.Groups;
using photo.Infrastructure.Data;

namespace photo.Infrastructure.Features.Groups;

/// <summary>
/// Persists a Group lifecycle transition. Each state is its own type (TPH on status_code), so the row is
/// updated in place: deleting and re-inserting it would cascade away the Group's memberships and Posts.
/// </summary>
public static class GroupTransitions
{
    public static async Task SaveTransitionAsync(this PhotoDbContext db, Group from, Group to, CancellationToken ct)
    {
        if (from.Id != to.Id) throw new ArgumentException("A transition keeps the Group's identity.", nameof(to));
        var id = to.Id.Id;

        var affected = to switch
        {
            DormantGroup d => await db.Database.ExecuteSqlAsync(
                $"UPDATE photo_group SET status_code = 'dormant', dormant_since = {d.DormantSince}, below_threshold_since = NULL WHERE id = {id}", ct),
            ActiveGroup => await db.Database.ExecuteSqlAsync(
                $"UPDATE photo_group SET status_code = 'active', dormant_since = NULL, below_threshold_since = NULL WHERE id = {id}", ct),
            ArchivedGroup a => await db.Database.ExecuteSqlAsync(
                $"UPDATE photo_group SET status_code = 'archived', dormant_since = {a.DormantSince}, archived_at = {a.ArchivedAt.Value}, archived_by = {a.ArchivedBy.Id} WHERE id = {id}", ct),
            _ => throw new ArgumentException($"Unknown Group state {to.GetType().Name}.", nameof(to)),
        };
        if (affected != 1) throw new InvalidOperationException($"Group {id} was not found to transition.");

        // The tracked instance still has the old type; forget it so later reads load the new state.
        db.Entry(from).State = EntityState.Detached;
    }
}
