using Microsoft.EntityFrameworkCore;
using photo.Domain.Features.Critiques;
using photo.Domain.Features.Events;
using photo.Domain.Features.Groups;
using photo.Domain.Features.Identity;
using photo.Domain.Features.ImageIngest;
using photo.Domain.Features.Posts;
using photo.Domain.Features.Shared;
using photo.Domain.Features.Taxonomy;
using photo.Domain.Features.Works;
using photo.Infrastructure.Data;
using photo.Infrastructure.Features.Identity;

namespace photo.Api.Features.DevSeed;

/// <summary>
/// Local development only: fills an empty Community with Members, Groups, Works, Posts, Critiques, a Series and
/// an Event, so every web page has something to show. Enabled by the AppHost (<c>DevSeed__Enabled</c>) and
/// only in the Development environment; runs once, and does nothing if the seed Members already exist.
/// Images go through the real ingest, so they are resized, GPS-stripped and stored like any upload.
/// It also makes sure a Keycloak volume created before Talovyn Desktop sign-in existed has the Desktop client.
/// </summary>
public sealed class DevSeeder(IServiceScopeFactory scopes, ILogger<DevSeeder> log) : BackgroundService
{
    /// <summary>Every seed Member signs in with this password (documented in the README).</summary>
    public const string Password = "P@ssword1!";

    public static int MemberCount => Members.Length;
    public static int WorkCount => Catalog.Length;

    internal sealed record SeedMember(string Key, string Email, string Alias, bool Paid, bool SiteAdmin = false);

    internal static readonly SeedMember[] Members =
    [
        new("wren", "wren@talovyn.test", "Wren", Paid: true, SiteAdmin: true),
        new("marlow", "marlow@talovyn.test", "Marlow", Paid: true),
        new("juniper", "juniper@talovyn.test", "Juniper", Paid: false),
        new("oskar", "oskar@talovyn.test", "Oskar", Paid: false),
        new("priya", "priya@talovyn.test", "Priya", Paid: false),
    ];

    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<PhotoDbContext>();
            var keycloak = scope.ServiceProvider.GetRequiredService<IKeycloakAdminService>();
            var ingest = scope.ServiceProvider.GetRequiredService<IImageIngestService>();

            await keycloak.EnsureDesktopClientAsync(ct);

            var marker = Members[0].Email;
            if (await db.Users.AnyAsync(u => u.Email == marker, ct))
            {
                log.LogInformation("Dev seed data already present; skipping");
                return;
            }

            log.LogInformation("Seeding dev data (Members sign in with {Password})", Password);
            await SeedAsync(db, keycloak, ingest, ct);
            log.LogInformation("Dev seed data ready");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // A failed seed must never take the API down; the developer can reset the volumes and retry.
            log.LogError(ex, "Dev seeding failed");
        }
    }

    private static async Task SeedAsync(PhotoDbContext db, IKeycloakAdminService keycloak, IImageIngestService ingest, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        UtcTimestamp Ago(double days) => new(now.AddDays(-days));

        // ── Members ──────────────────────────────────────────────────────────
        var users = new Dictionary<string, AppUser>();
        foreach (var m in Members)
        {
            MemberId id;
            try { id = await keycloak.CreateUserAsync(m.Email, m.Alias, Password, ct); }
            catch (HttpRequestException ex) when (ex.StatusCode is System.Net.HttpStatusCode.Conflict)
            {
                // The Keycloak volume outlived the database: reuse the existing login.
                id = await keycloak.FindUserByEmailAsync(m.Email, ct)
                     ?? throw new InvalidOperationException($"Keycloak reported {m.Email} exists but it could not be found.");
            }
            if (m.SiteAdmin) await keycloak.AssignRealmRoleAsync(id, "SiteAdmin", ct);

            var user = AppUser.Register(id, m.Email, new Alias(m.Alias), Ago(60));
            if (m.Paid) user.GrantPaidTier(Ago(45));
            db.Users.Add(user);
            users[m.Key] = user;
        }
        await db.SaveChangesAsync(ct);
        MemberId Id(string key) => users[key].Id;

        // ── Taxonomy ─────────────────────────────────────────────────────────
        var admin = Id("wren");
        TaxonomyNode Root(string name, string slug) =>
            TaxonomyNode.CreateRoot(name, new Slug(slug), new TaxonomyPath($"/{slug}"), admin, Ago(59));
        TaxonomyNode Child(TaxonomyNode parent, string name, string slug) =>
            TaxonomyNode.CreateChild(name, new Slug(slug), new TaxonomyPath($"{parent.Path.Value}/{slug}"), parent.Id, admin, Ago(59));

        var landscape = Root("Landscape", "landscape");
        var coastal = Child(landscape, "Coastal", "coastal");
        var mountains = Child(landscape, "Mountains", "mountains");
        var urban = Root("Urban", "urban");
        var night = Child(urban, "Night", "night");
        var nature = Root("Nature", "nature");
        var forest = Child(nature, "Forest", "forest");
        db.TaxonomyNodes.AddRange(landscape, coastal, mountains, urban, night, nature, forest);
        await db.SaveChangesAsync(ct);

        // ── Groups ───────────────────────────────────────────────────────────
        // A low threshold, so the lifecycle worker does not turn the small seed Groups Dormant.
        ActiveGroup NewGroup(string name, params TaxonomyNode[] nodes)
        {
            var g = ActiveGroup.Create(new GroupName(name), admin, Ago(58), new MemberThreshold(2));
            db.Groups.Add(g);
            foreach (var n in nodes) db.GroupTaxonomies.Add(GroupTaxonomy.Create(g.Id, n.Id, admin, Ago(58)));
            return g;
        }

        var coastalLight = NewGroup("Coastal Light", coastal);
        var mountainAir = NewGroup("Mountain Air", mountains);
        var afterDark = NewGroup("After Dark", night);
        var understorey = NewGroup("Understorey", forest);
        var groups = new[] { coastalLight, mountainAir, afterDark, understorey };

        foreach (var g in groups)
            foreach (var u in users.Values)
                db.GroupMemberships.Add(GroupMembership.Join(g, u.Id, Ago(55)));

        db.GroupAdmins.Add(GroupAdmin.Appoint(coastalLight, users["marlow"], Ago(50)));
        db.GroupAdmins.Add(GroupAdmin.Appoint(mountainAir, users["wren"], Ago(50)));
        await db.SaveChangesAsync(ct);

        // ── Works, Posts, Critiques ──────────────────────────────────────────
        var criteria = await db.CritiqueCriteria.ToListAsync(ct);
        var rng = new Random(20260928);
        var exhibitPositions = new Dictionary<string, int>();
        var works = new Dictionary<string, Work>();

        foreach (var (spec, i) in Catalog.Select((s, i) => (s, i)))
        {
            var owner = Id(spec.Owner);
            var takenAt = now.AddDays(-40 + i).Date.AddHours(6 + i % 12);
            var ingested = await IngestAsync(ingest, owner, spec.Scene, spec.Camera, takenAt, ct);

            var work = Work.Share(owner, ingested, ShootingContext.FromOptional(spec.Context), Ago(38 - i));
            if (spec.Exhibit)
            {
                var pos = exhibitPositions.GetValueOrDefault(spec.Owner) + 1;
                exhibitPositions[spec.Owner] = pos;
                work.ExhibitAt(pos, Ago(37 - i));
            }
            db.Works.Add(work);
            works[spec.Key] = work;

            foreach (var (group, critique) in spec.PostTo.Select(p => (groups[p.Group], p.Critique)))
            {
                var post = Post.Create(work, work.CurrentVersion.Id, group, owner, ownerApproved: true, critique, Ago(37 - i), []);
                db.Posts.Add(post);
                AddResponses(db, post, group, owner, users.Values, criteria, critique, rng, Ago(36 - i));
            }
        }
        await db.SaveChangesAsync(ct);

        // A Work with a second Version, Posted again to the same Group as a Follow-up.
        var harbour = works["harbour"];
        var v2 = await IngestAsync(ingest, harbour.OwnerId, Catalog[0].Scene with { SunY = 0.30f, Seed = 101 },
            Catalog[0].Camera, now.AddDays(-10), ct);
        var version2 = harbour.AddVersion(v2, new VersionNote("Re-edited: lifted the shadows and warmed the highlights."), Ago(9));
        await db.SaveChangesAsync(ct);
        var earlier = await db.Posts.Where(p => p.WorkId == harbour.Id && p.GroupId == coastalLight.Id).ToListAsync(ct);
        var followUp = Post.Create(harbour, version2.Id, coastalLight, harbour.OwnerId, true, true, Ago(9), earlier);
        db.Posts.Add(followUp);
        AddResponses(db, followUp, coastalLight, harbour.OwnerId, users.Values, criteria, true, rng, Ago(8));

        // ── Series (Paid Tier) ───────────────────────────────────────────────
        var marlowExhibited = works.Values.Where(w => w.OwnerId == Id("marlow") && w.Exhibit is not null).ToList();
        var series = Series.Create(Id("marlow"), new SeriesName("Edges of the Day"),
            new SeriesDescription("Coastline at first and last light."), 1, Ago(20));
        series.SetWorks(marlowExhibited.Select(w => w.Id).ToList(), marlowExhibited);
        db.Series.Add(series);

        // ── Event ────────────────────────────────────────────────────────────
        db.Events.Add(Event.Schedule(coastalLight, new EventLocation("Bronte Beach rock pools, south end"),
            new UtcTimestamp(now.AddDays(12).Date.AddHours(19)),
            new EventDescription("Sunrise shoot. Bring a tripod and ND filters; coffee afterwards."),
            Id("marlow"), Ago(3)));

        await db.SaveChangesAsync(ct);
    }

    private static async Task<IngestResult> IngestAsync(
        IImageIngestService ingest, MemberId owner, SeedScene scene, SeedCamera camera, DateTime takenAt, CancellationToken ct)
    {
        var jpg = DevSeedImages.Render(scene, camera, takenAt);
        await using var stream = new MemoryStream(jpg);
        return await ingest.IngestAsync(stream, owner, ct);
    }

    /// <summary>Other Members Appreciate the Post, and up to two Critique it when Critique was requested.</summary>
    private static void AddResponses(PhotoDbContext db, Post post, Group group, MemberId author, IEnumerable<AppUser> members,
        List<CritiqueCriterion> criteria, bool critique, Random rng, UtcTimestamp at)
    {
        var others = members.Where(m => m.Id != author).ToList();
        foreach (var m in others.Where(_ => rng.NextDouble() < 0.6))
            db.Appreciations.Add(Appreciation.Give(post, group, m.Id, at));

        if (!critique || criteria.Count == 0) return;
        foreach (var critic in others.OrderBy(_ => rng.Next()).Take(2))
        {
            var scores = criteria.Select(c => new CriterionScore(c.Code, new CritiqueScore(rng.Next(5, 10)))).ToList();
            db.Critiques.Add(Domain.Features.Critiques.Critique.Submit(post, group, critic.Id, criteria, scores,
                CritiqueText.FromOptional(Remarks[rng.Next(Remarks.Length)]), at));
        }
    }

    private static readonly string[] Remarks =
    [
        "Lovely light. I'd crop a little off the left to give the subject more room.",
        "The horizon feels slightly tilted to me; otherwise a strong, simple composition.",
        "Great mood. The highlights are close to clipping near the sun.",
        "Really like the layering of the ridges. Could you have gone a stop darker?",
        "Beautiful colour palette. The foreground is a touch empty.",
        "",
    ];

    internal sealed record PostSpec(int Group, bool Critique);

    internal sealed record WorkSpec(string Key, string Owner, SeedScene Scene, SeedCamera Camera, string? Context,
        bool Exhibit, PostSpec[] PostTo);

    private static readonly SeedCamera R5 = new("Canon", "EOS R5", (1, 250), 8, 100, 24);
    private static readonly SeedCamera Z8 = new("Nikon", "Z 8", (1, 60), 11, 64, 35);
    private static readonly SeedCamera A7 = new("Sony", "ILCE-7RM5", (1, 1000), 4, 400, 85);
    private static readonly SeedCamera X100 = new("FUJIFILM", "X100VI", (1, 30), 2, 3200, 23);

    // Group indexes: 0 Coastal Light, 1 Mountain Air, 2 After Dark, 3 Understorey.
    internal static readonly WorkSpec[] Catalog =
    [
        new("harbour", "marlow",
            new(Rgb.Hex(0x2B4C7E), Rgb.Hex(0xF4B183), Rgb.Hex(0xFFE3B0), 0.62f, 0.50f, Rgb.Hex(0x4A5A78), Rgb.Hex(0x1F2A3A), true, 0.58f, 1),
            R5 with { Shutter = (1, 4), Iso = 64 }, "Harbour at dawn, 30 seconds before the sun cleared the headland.", true,
            [new(0, true)]),
        new("cliffs", "marlow",
            new(Rgb.Hex(0x5B2A6E), Rgb.Hex(0xFF8A4C), Rgb.Hex(0xFFD27A), 0.30f, 0.52f, Rgb.Hex(0x6B3A4A), Rgb.Hex(0x2A1A22), true, 0.60f, 2),
            R5, "Golden hour on the sandstone cliffs.", true, [new(0, false)]),
        new("bluehour", "marlow",
            new(Rgb.Hex(0x0B1633), Rgb.Hex(0x3A5A9A), Rgb.Hex(0x6A7FD0), 0.50f, 0.70f, Rgb.Hex(0x223055), Rgb.Hex(0x0C1224), true, 0.62f, 3),
            R5 with { Shutter = (8, 1), Aperture = 11 }, "Blue hour, 8 second exposure.", true, [new(0, true)]),
        new("aurora", "marlow",
            new(Rgb.Hex(0x03060F), Rgb.Hex(0x0E2238), Rgb.Hex(0x223344), 0.80f, 0.90f, Rgb.Hex(0x0F1822), Rgb.Hex(0x05080C), true, 0.66f, 4, Aurora: true),
            X100 with { Shutter = (15, 1), Iso = 1600 }, "Aurora australis from the southern tip.", false, [new(2, true)]),
        new("alpine", "wren",
            new(Rgb.Hex(0x3C78C8), Rgb.Hex(0xD6E6F5), Rgb.Hex(0xFFFFFF), 0.75f, 0.12f, Rgb.Hex(0x8FA3BF), Rgb.Hex(0x2E3B2A), false, 0.45f, 5),
            Z8, "Alpine ridge after the first snow.", true, [new(1, true)]),
        new("valley", "juniper",
            new(Rgb.Hex(0x9FB8C9), Rgb.Hex(0xE9EEE6), Rgb.Hex(0xFFF6DA), 0.20f, 0.25f, Rgb.Hex(0xA8B8A0), Rgb.Hex(0x3C5A36), false, 0.40f, 6),
            A7 with { Shutter = (1, 125), Aperture = 5.6 }, "Morning fog lifting out of the valley.", true, [new(1, true), new(3, false)]),
        new("dunes", "juniper",
            new(Rgb.Hex(0x4A8BD0), Rgb.Hex(0xF3D9A8), Rgb.Hex(0xFFFFFF), 0.85f, 0.15f, Rgb.Hex(0xD9A066), Rgb.Hex(0xA0602A), false, 0.48f, 7),
            A7, null, true, [new(1, false)]),
        new("forestmist", "juniper",
            new(Rgb.Hex(0x6E8C7A), Rgb.Hex(0xCAD8C4), Rgb.Hex(0xF2F7E6), 0.40f, 0.20f, Rgb.Hex(0x51705C), Rgb.Hex(0x18301F), false, 0.35f, 8),
            A7 with { Aperture = 2.8, FocalMm = 50 }, "Rainforest canopy in low cloud.", false, [new(3, true)]),
        new("citynight", "oskar",
            new(Rgb.Hex(0x080A1A), Rgb.Hex(0x3A2A5A), Rgb.Hex(0xFF7AC8), 0.50f, 0.62f, Rgb.Hex(0x1A1830), Rgb.Hex(0x0A0A14), false, 0.50f, 9, CityLights: true),
            X100, "The city from the ferry wharf.", true, [new(2, true)]),
        new("neon", "oskar",
            new(Rgb.Hex(0x15051F), Rgb.Hex(0x7A1F6A), Rgb.Hex(0x40E0FF), 0.35f, 0.55f, Rgb.Hex(0x2A0F33), Rgb.Hex(0x0A040E), false, 0.52f, 10, CityLights: true),
            X100 with { Shutter = (1, 60) }, "Late train, Kings Cross.", false, [new(2, false)]),
        new("storm", "oskar",
            new(Rgb.Hex(0x2F3438), Rgb.Hex(0x8C949A), Rgb.Hex(0xC8D0D6), 0.70f, 0.30f, Rgb.Hex(0x5A6268), Rgb.Hex(0x22282C), true, 0.55f, 11),
            Z8 with { Shutter = (1, 500) }, "Storm front rolling in off the Tasman.", true, [new(0, true)]),
        new("lavender", "priya",
            new(Rgb.Hex(0x6A8FD8), Rgb.Hex(0xF6D6E8), Rgb.Hex(0xFFF0C8), 0.25f, 0.30f, Rgb.Hex(0x9C8CC8), Rgb.Hex(0x5A3C8A), false, 0.50f, 12),
            A7 with { FocalMm = 135 }, "Lavender rows, late afternoon.", true, [new(3, true)]),
        new("sunsetsea", "priya",
            new(Rgb.Hex(0x1E2A5A), Rgb.Hex(0xFF6A3D), Rgb.Hex(0xFFE08A), 0.50f, 0.55f, Rgb.Hex(0x3A2A4A), Rgb.Hex(0x120C18), true, 0.60f, 13),
            R5 with { Shutter = (1, 15) }, null, false, [new(0, true)]),
    ];
}
