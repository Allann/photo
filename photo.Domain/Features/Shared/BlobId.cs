namespace photo.Domain.Features.Shared;

public record BlobId(string Value)
{
    public string Value { get; init; } =
        !string.IsNullOrWhiteSpace(Value)
            ? Value
            : throw new ArgumentException("BlobId must be a non-empty string.", nameof(Value));
}
