using Foundation.Storage.InMemory;

namespace Foundation.Storage.Tests;

public sealed class BlobTransferTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Copies_everything_with_type_and_metadata_and_can_run_again()
    {
        var source = new InMemoryBlobStore();
        var target = new InMemoryBlobStore();
        await source.PutAsync(BlobKey.From("chat/a.jpg"), new MemoryStream("foto"u8.ToArray()), new BlobWriteOptions("image/jpeg", Metadata: new Dictionary<string, string> { ["message"] = "m1" }), Ct);
        await source.PutAsync(BlobKey.From("mail/b.eml"), new MemoryStream("mail"u8.ToArray()), new BlobWriteOptions("message/rfc822"), Ct);
        await target.PutAsync(BlobKey.From("mail/b.eml"), new MemoryStream("ja estava"u8.ToArray()), new BlobWriteOptions("message/rfc822"), Ct);

        var first = await BlobTransfer.CopyAllAsync(source, target, BlobPrefix.Root, Ct);
        var again = await BlobTransfer.CopyAllAsync(source, target, BlobPrefix.Root, Ct);

        Assert.Equal(new BlobTransferResult(Copied: 1, Skipped: 1, Bytes: 4), first);
        Assert.Equal(new BlobTransferResult(Copied: 0, Skipped: 2, Bytes: 0), again);
        var copied = await target.GetInfoAsync(BlobKey.From("chat/a.jpg"), Ct);
        Assert.Equal(("image/jpeg", "m1"), (copied!.ContentType, copied.Metadata["message"]));
        Assert.Equal("ja estava"u8.ToArray(), await target.ReadAllBytesAsync(BlobKey.From("mail/b.eml"), Ct));
    }
}
