using System.Security.Cryptography;
using System.Text;

namespace Foundation.Storage.Tests;

/// <summary>
/// O que todo provedor promete, provado igual em cada um (memória, disco, S3). Provedor novo ganha
/// uma classe que herda daqui e passa pelas mesmas provas.
/// </summary>
public abstract class BlobStoreContract
{
    protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    /// <summary>O storage sob prova, vazio (ou com um prefixo só desta prova).</summary>
    protected abstract IBlobStore Store { get; }

    /// <summary>Cada prova escreve sob um prefixo próprio: o mesmo bucket serve a todas sem uma ver a outra.</summary>
    private readonly string _scope = $"t{Guid.NewGuid():N}";

    protected BlobKey Key(string relative) => BlobKey.From($"{_scope}/{relative}");

    protected BlobPrefix Prefix(string relative) => BlobPrefix.From($"{_scope}/{relative}");

    [Fact]
    public async Task What_is_written_reads_back_with_type_size_hash_and_metadata()
    {
        var bytes = "%PDF-1.7 proposta"u8.ToArray();
        var key = Key("deals/proposta.pdf");

        var written = await Store.PutAsync(
            key,
            new MemoryStream(bytes),
            new BlobWriteOptions("application/pdf", Metadata: new Dictionary<string, string> { ["file-id"] = "abc-123" }),
            Ct);

        var expectedHash = Convert.ToHexStringLower(SHA256.HashData(bytes));
        Assert.Equal((bytes.LongLength, expectedHash), (written.Size, written.Sha256));

        await using var read = await Store.OpenReadAsync(key, Ct);
        Assert.NotNull(read);
        Assert.Equal(bytes, await ReadAllAsync(read.Content));
        Assert.Equal("application/pdf", read.Info.ContentType);

        var info = await Store.GetInfoAsync(key, Ct);
        Assert.NotNull(info);
        Assert.Equal((bytes.LongLength, "application/pdf", expectedHash), (info.Size, info.ContentType, info.Sha256));
        Assert.Equal("abc-123", info.Metadata["file-id"]);
    }

    [Fact]
    public async Task A_copy_has_the_same_content_type_and_metadata_and_the_original_stays()
    {
        var bytes = "%PDF-1.7 contrato"u8.ToArray();
        var from = Key("uploads/contrato.pdf");
        var to = Key("chat/contrato.pdf");
        await Store.PutAsync(
            from,
            new MemoryStream(bytes),
            new BlobWriteOptions("application/pdf", Metadata: new Dictionary<string, string> { ["file-id"] = "x-1" }),
            Ct);

        var copied = await Store.CopyAsync(from, to, Ct);

        Assert.NotNull(copied);
        Assert.Equal(bytes.LongLength, copied.Size);
        await using var read = await Store.OpenReadAsync(to, Ct);
        Assert.Equal(bytes, await ReadAllAsync(read!.Content));
        var info = await Store.GetInfoAsync(to, Ct);
        Assert.Equal(("application/pdf", "x-1"), (info!.ContentType, info.Metadata["file-id"]));
        Assert.NotNull(await Store.GetInfoAsync(from, Ct));
        Assert.Null(await Store.CopyAsync(Key("uploads/nao-existe.pdf"), Key("chat/nada.pdf"), Ct));
    }

    [Fact]
    public async Task A_stream_that_cannot_rewind_is_written_whole()
    {
        var bytes = Encoding.UTF8.GetBytes(new string('x', 200_000));
        var key = Key("stream.txt");

        var written = await Store.PutAsync(key, new ForwardOnlyStream(bytes), new BlobWriteOptions("text/plain"), Ct);

        Assert.Equal(bytes.LongLength, written.Size);
        await using var read = await Store.OpenReadAsync(key, Ct);
        Assert.Equal(bytes, await ReadAllAsync(read!.Content));
    }

    [Fact]
    public async Task A_range_brings_only_that_slice_and_the_full_size()
    {
        var key = Key("range.bin");
        await Store.PutAsync(key, new MemoryStream("0123456789"u8.ToArray()), new BlobWriteOptions("application/octet-stream"), Ct);

        await using var head = await Store.OpenReadAsync(key, ByteRange.First(4), Ct);
        await using var tail = await Store.OpenReadAsync(key, new ByteRange(7), Ct);

        Assert.Equal("0123"u8.ToArray(), await ReadAllAsync(head!.Content));
        Assert.Equal((4L, 10L), (head.Length, head.Info.Size));
        Assert.Equal("789"u8.ToArray(), await ReadAllAsync(tail!.Content));
    }

    [Fact]
    public async Task Writing_again_replaces_the_content()
    {
        var key = Key("again.txt");
        await Store.PutAsync(key, new MemoryStream("primeiro"u8.ToArray()), new BlobWriteOptions("text/plain"), Ct);
        await Store.PutAsync(key, new MemoryStream("segundo"u8.ToArray()), new BlobWriteOptions("text/csv"), Ct);

        await using var read = await Store.OpenReadAsync(key, Ct);
        Assert.Equal("segundo"u8.ToArray(), await ReadAllAsync(read!.Content));
        Assert.Equal("text/csv", read.Info.ContentType);
    }

    [Fact]
    public async Task A_key_that_does_not_exist_is_null_and_deleting_it_is_harmless()
    {
        var key = Key("nao-existe.pdf");

        Assert.Null(await Store.OpenReadAsync(key, Ct));
        Assert.Null(await Store.GetInfoAsync(key, Ct));
        await Store.DeleteAsync(key, Ct);
    }

    [Fact]
    public async Task Deleting_removes_the_file()
    {
        var key = Key("apagar.txt");
        await Store.PutAsync(key, new MemoryStream("x"u8.ToArray()), new BlobWriteOptions("text/plain"), Ct);

        await Store.DeleteAsync(key, Ct);

        Assert.Null(await Store.GetInfoAsync(key, Ct));
    }

    [Fact]
    public async Task Deleting_a_prefix_leaves_the_neighbour_with_a_similar_name()
    {
        foreach (var relative in new[] { "tenant/1/a.txt", "tenant/1/sub/b.txt", "tenant/10/c.txt" })
        {
            await Store.PutAsync(Key(relative), new MemoryStream("x"u8.ToArray()), new BlobWriteOptions("text/plain"), Ct);
        }

        var removed = await Store.DeletePrefixAsync(Prefix("tenant/1/"), Ct);

        Assert.Equal(2, removed);
        Assert.Null(await Store.GetInfoAsync(Key("tenant/1/sub/b.txt"), Ct));
        Assert.NotNull(await Store.GetInfoAsync(Key("tenant/10/c.txt"), Ct));
    }

    [Fact]
    public async Task Listing_brings_what_is_under_the_prefix_in_key_order()
    {
        foreach (var relative in new[] { "list/b.txt", "list/a/z.txt", "list/c.txt", "other/d.txt" })
        {
            await Store.PutAsync(Key(relative), new MemoryStream("abc"u8.ToArray()), new BlobWriteOptions("text/plain"), Ct);
        }

        var listed = new List<BlobListItem>();
        await foreach (var item in Store.ListAsync(Prefix("list/"), Ct))
        {
            listed.Add(item);
        }

        Assert.Equal([Key("list/a/z.txt"), Key("list/b.txt"), Key("list/c.txt")], listed.Select(item => item.Key));
        Assert.All(listed, item => Assert.Equal(3, item.Size));
    }

    [Fact]
    public async Task Reserved_or_unsafe_metadata_is_refused_before_writing()
    {
        var key = Key("meta.txt");

        await Assert.ThrowsAsync<ArgumentException>(() => Store.PutAsync(
            key, new MemoryStream("x"u8.ToArray()), new BlobWriteOptions("text/plain", Metadata: new Dictionary<string, string> { ["sha256"] = "falso" }), Ct));
        await Assert.ThrowsAsync<ArgumentException>(() => Store.PutAsync(
            key, new MemoryStream("x"u8.ToArray()), new BlobWriteOptions("text/plain", Metadata: new Dictionary<string, string> { ["nome"] = "João" }), Ct));
        Assert.Null(await Store.GetInfoAsync(key, Ct));
    }

    protected static async Task<byte[]> ReadAllAsync(Stream stream)
    {
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, Ct);
        return buffer.ToArray();
    }

    /// <summary>Um stream que só anda para a frente, como o corpo de uma requisição.</summary>
    private sealed class ForwardOnlyStream(byte[] bytes) : MemoryStream(bytes, writable: false)
    {
        public override bool CanSeek => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override long Seek(long offset, SeekOrigin loc) => throw new NotSupportedException();
    }
}
