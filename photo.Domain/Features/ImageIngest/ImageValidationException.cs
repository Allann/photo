namespace photo.Domain.Features.ImageIngest;

public sealed class ImageValidationException(string message) : Exception(message);
