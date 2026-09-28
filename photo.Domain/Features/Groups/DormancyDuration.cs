namespace photo.Domain.Features.Groups;

/// <summary>How long a Group must stay below its member threshold before it becomes Dormant.</summary>
public record DormancyDuration(int Days)
{
    public static readonly DormancyDuration Default = new(90);

    public int Days { get; init; } =
        Days >= 0
            ? Days
            : throw new ArgumentException("DormancyDuration must be non-negative.", nameof(Days));
}
