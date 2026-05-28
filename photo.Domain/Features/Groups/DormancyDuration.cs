namespace photo.Domain.Features.Groups;

public record DormancyDuration(int Days)
{
    public int Days { get; init; } =
        Days >= 0
            ? Days
            : throw new ArgumentException("DormancyDuration must be non-negative.", nameof(Days));
}
