using Photo.Desktop.Community;

namespace Photo.Desktop.Tests;

/// <summary>Against the real Windows Credential Manager, under a throwaway target that is always removed.</summary>
public sealed class CredentialStoreTests : IDisposable
{
    readonly CredentialStore _store = new($"Talovyn Desktop/Tests/{Guid.NewGuid():N}");

    public void Dispose() => _store.Delete();

    [Fact]
    public void Keeps_a_secret_until_it_is_deleted()
    {
        Assert.Null(_store.Read());

        _store.Write("""{"Issuer":"x","RefreshToken":"first"}""");
        _store.Write("""{"Issuer":"x","RefreshToken":"second"}""");
        Assert.Equal("""{"Issuer":"x","RefreshToken":"second"}""", _store.Read());

        _store.Delete();
        Assert.Null(_store.Read());
    }

    [Fact]
    public void Refuses_a_secret_larger_than_Windows_allows()
    {
        if (!OperatingSystem.IsWindows()) return;

        Assert.Throws<InvalidOperationException>(() => _store.Write(new string('x', 5 * 512 + 1)));
    }
}
