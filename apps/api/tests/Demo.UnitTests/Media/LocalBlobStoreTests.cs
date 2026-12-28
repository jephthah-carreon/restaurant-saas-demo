using Demo.Integrations.Media;
using Microsoft.Extensions.Options;

namespace Demo.UnitTests.Media;

public sealed class LocalBlobStoreTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"demo-media-{Guid.NewGuid():N}");
    private readonly LocalBlobStore _store;

    public LocalBlobStoreTests() => _store = new LocalBlobStore(Options.Create(new MediaOptions { Folder = _folder }));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    [Fact]
    public async Task A_blob_is_a_file_under_its_key_until_it_is_deleted()
    {
        await _store.PutAsync("t/one/menu/a-400.webp", new byte[] { 1, 2, 3 }, Ct);

        var files = Directory.GetFiles(_folder, "*", SearchOption.AllDirectories);
        files.ShouldBe([Path.Combine(_folder, "t", "one", "menu", "a-400.webp")]);
        (await File.ReadAllBytesAsync(files[0], Ct)).ShouldBe([1, 2, 3]);

        await _store.DeleteAsync("t/one/menu/a-400.webp", Ct);
        await _store.DeleteAsync("t/one/menu/a-400.webp", Ct);
        Directory.GetFiles(_folder, "*", SearchOption.AllDirectories).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_key_is_never_written_twice()
    {
        await _store.PutAsync("a.webp", new byte[] { 1 }, Ct);

        await Should.ThrowAsync<IOException>(() => _store.PutAsync("a.webp", new byte[] { 2 }, Ct));

        (await File.ReadAllBytesAsync(Path.Combine(_folder, "a.webp"), Ct)).ShouldBe([1]);
        Directory.GetFiles(_folder).Length.ShouldBe(1);
    }

    [Fact]
    public async Task A_key_cannot_reach_a_folder_whose_name_starts_the_same() =>
        await Should.ThrowAsync<ArgumentException>(() => _store.DeleteAsync($"../{Path.GetFileName(_folder)}-other/a.webp", Ct));

    [Theory]
    [InlineData("../outside.webp")]
    [InlineData("t/../../outside.webp")]
    [InlineData("")]
    public async Task A_key_cannot_leave_the_folder(string key)
    {
        await Should.ThrowAsync<ArgumentException>(() => _store.PutAsync(key, new byte[] { 1 }, Ct));
        await Should.ThrowAsync<ArgumentException>(() => _store.DeleteAsync(key, Ct));
    }
}
