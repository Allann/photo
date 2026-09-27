namespace Photo.Library.Core;

/// <summary>
/// An error whose message is shown to the user as-is, the equivalent of the
/// <c>Err(String)</c> values returned by the original backend commands.
/// </summary>
public sealed class PhotoLibraryException(string message) : Exception(message);

public static class Log
{
    public static void Info(string message) => Console.WriteLine(message);
    public static void Error(string message) => Console.Error.WriteLine(message);
}
