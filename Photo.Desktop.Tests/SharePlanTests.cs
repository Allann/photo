using Photo.Desktop.Community;

namespace Photo.Desktop.Tests;

/// <summary>The Share dialog's model (issue #33): default targets, where text goes, the Exhibit limit, and Posts.</summary>
public sealed class SharePlanTests
{
    static readonly Guid Harbour = Guid.NewGuid(), Dunes = Guid.NewGuid(), Gone = Guid.NewGuid();
    static readonly GroupSummary Coastal = new(Guid.NewGuid(), "Coastal Light"), Night = new(Guid.NewGuid(), "After Dark");

    static readonly WorkSummary[] Works =
    [
        new(Harbour, "Harbour at first light", new DateTime(2026, 9, 1), 2, Exhibited: true),
        new(Dunes, null, new DateTime(2026, 9, 2), 1, Exhibited: false),
    ];

    static CommunityShare Shared(long file, Guid work) =>
        new(new FileId(file), Guid.NewGuid(), ShareStatus.Live, new ShareTarget.NewWork(null), false, [], work, Guid.NewGuid(), null, 1,
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, HostedState.Unknown);

    static SharePlan Plan(int? limit = null, params CommunityShare[] shares) =>
        new([(new FileId(1), "harbour-v3.jpg"), (new FileId(2), "fresh.jpg"), (new FileId(3), "old.jpg")],
            shares.ToDictionary(s => s.FileId), new ShareOptions(Works, [Coastal, Night], limit), _ => null);

    [Fact]
    public void A_file_already_Shared_defaults_to_a_new_Version_of_its_Work_and_others_to_new_Works()
    {
        var plan = Plan(null, Shared(1, Harbour), Shared(3, Gone));

        Assert.Equal([Harbour, null, null], plan.Files.Select(f => f.VersionOf));
        Assert.True(plan.AnyNewWork);
        Assert.True(plan.AnyNewVersion);
    }

    [Fact]
    public void The_default_can_be_overridden_either_way()
    {
        var plan = Plan(null, Shared(1, Harbour));

        plan.Files[0].VersionOf = null;
        plan.Files[1].VersionOf = Dunes;

        Assert.Equal([null, Dunes, null], plan.Files.Select(f => f.VersionOf));
    }

    [Fact]
    public void The_Shooting_Context_goes_to_new_Works_and_the_Version_Note_to_new_Versions()
    {
        var plan = Plan(null, Shared(1, Harbour));
        plan.ShootingContext = "Dawn, low tide";
        plan.VersionNote = "Lifted the shadows";

        var requests = plan.Requests();

        Assert.Equal(new ShareTarget.NewVersion(Harbour, "Lifted the shadows"), requests[0].Target);
        Assert.Equal(new ShareTarget.NewWork("Dawn, low tide"), requests[1].Target);
        Assert.Equal(new ShareTarget.NewWork("Dawn, low tide"), requests[2].Target);
    }

    [Fact]
    public void The_Exhibit_counter_counts_new_Works_and_chosen_Works_not_yet_Exhibited()
    {
        var plan = Plan(10, Shared(1, Harbour));
        Assert.Equal(1, plan.ExhibitedNow);
        Assert.Equal(1, plan.ExhibitedAfter);

        plan.Exhibit = true;
        Assert.Equal(1 + 2, plan.ExhibitedAfter); // Harbour is already Exhibited; files 2 and 3 are new Works

        plan.Files[1].VersionOf = Dunes;
        plan.Files[2].VersionOf = Dunes;
        Assert.Equal(1 + 1, plan.ExhibitedAfter); // one more: Dunes, counted once
    }

    [Fact]
    public void Going_over_the_Free_Tier_limit_blocks_the_Share_instead_of_trimming_it()
    {
        var plan = Plan(2);
        plan.Exhibit = true;

        Assert.Equal(4, plan.ExhibitedAfter);
        Assert.True(plan.OverLimit);
        Assert.False(plan.CanShare);
        Assert.Throws<InvalidOperationException>(() => plan.Requests());

        plan.Exhibit = false;
        Assert.True(plan.CanShare);
    }

    [Fact]
    public void The_Paid_Tier_has_no_limit()
    {
        var plan = Plan(null);
        plan.Exhibit = true;

        Assert.False(plan.OverLimit);
        Assert.All(plan.Requests(), r => Assert.True(r.Exhibit));
    }

    [Fact]
    public void Each_ticked_Group_gets_a_Post_with_its_own_flags()
    {
        var plan = Plan(null);
        plan.Groups[0].Selected = true;
        plan.Groups[0].CritiqueRequested = true;
        plan.Groups[1].OwnerApproved = true; // not ticked: no Post

        var posts = plan.Requests()[0].Posts;

        Assert.Equal([new GroupPost(Coastal.Id, OwnerApproved: false, CritiqueRequested: true)], posts);
    }
}
