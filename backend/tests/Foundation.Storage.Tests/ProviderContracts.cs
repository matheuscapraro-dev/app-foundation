using Microsoft.Extensions.Options;
using Foundation.Storage.InMemory;
using Foundation.Storage.Local;

namespace Foundation.Storage.Tests;

public sealed class InMemoryBlobStoreTests : BlobStoreContract
{
    protected override IBlobStore Store { get; } = new InMemoryBlobStore();
}

public sealed class LocalBlobStoreTests : BlobStoreContract, IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"foundation-storage-tests-{Guid.NewGuid():N}");

    public LocalBlobStoreTests() =>
        Store = new LocalBlobStore("files", _root, new LocalBlobLinks(Options.Create(new LocalBlobLinkOptions())), TimeProvider.System);

    protected override IBlobStore Store { get; }

    [Fact]
    public async Task A_key_never_leaves_the_storage_folder()
    {
        await Store.PutAsync(Key("a/b.txt"), new MemoryStream("x"u8.ToArray()), new BlobWriteOptions("text/plain"), Ct);

        Assert.All(
            Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories),
            path => Assert.StartsWith(_root, Path.GetFullPath(path), StringComparison.Ordinal));
        Assert.False(BlobKey.TryParse("../fora.txt", out _));
    }

    [Fact]
    public async Task Files_written_before_this_library_are_still_read_listed_and_deleted()
    {
        // O formato antigo do Sample: o conteúdo no caminho da chave e o tipo num arquivo ao lado.
        var path = Path.Combine(_root, "chat", "t1", "foto.jpg");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, "jpeg"u8.ToArray(), Ct);
        await File.WriteAllTextAsync(path + ".content-type", "image/jpeg", Ct);
        var key = BlobKey.From("chat/t1/foto.jpg");

        var info = await Store.GetInfoAsync(key, Ct);
        Assert.Equal(("image/jpeg", 4L), (info!.ContentType, info.Size));
        var listed = new List<BlobListItem>();
        await foreach (var item in Store.ListAsync(BlobPrefix.From("chat/"), Ct))
        {
            listed.Add(item);
        }

        Assert.Equal([key], listed.Select(item => item.Key));

        await Store.DeleteAsync(key, Ct);
        Assert.False(File.Exists(path + ".content-type"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }
}
