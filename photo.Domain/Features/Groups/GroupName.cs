namespace photo.Domain.Features.Groups;

public record GroupName(string Value)
{
    public string Value { get; init; } =
        !string.IsNullOrWhiteSpace(Value) && Value.Trim().Length <= 100
            ? Value.Trim()
            : throw new ArgumentException("GroupName must be between 1 and 100 non-whitespace characters.", nameof(Value));
}
