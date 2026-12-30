namespace Foundation.Storage.Tests;

public sealed class BlobKeyTests
{
    [Theory]
    [InlineData("a")]
    [InlineData("tenant/0198ab/deals/2026/10/file.pdf")]
    [InlineData("chat/x_y-z=1+2.eml")]
    public void Safe_keys_are_accepted(string value) => Assert.True(BlobKey.TryParse(value, out _));

    [Theory]
    [InlineData("")]
    [InlineData("/comeca-com-barra")]
    [InlineData("termina/")]
    [InlineData("a//b")]
    [InlineData("a/../b")]
    [InlineData("./a")]
    [InlineData("com espaço.pdf")]
    [InlineData("acentuação.pdf")]
    [InlineData("a\\b")]
    [InlineData("a\nb")]
    public void Unsafe_keys_are_refused(string value) => Assert.False(BlobKey.TryParse(value, out _));

    [Fact]
    public void A_key_longer_than_the_provider_limit_is_refused() =>
        Assert.False(BlobKey.TryParse(new string('a', BlobKey.MaxLength + 1), out _));

    [Fact]
    public void A_prefix_always_ends_in_a_slash()
    {
        Assert.Throws<ArgumentException>(() => BlobPrefix.From("tenant/1"));
        Assert.Equal("tenant/1/", BlobPrefix.Join("tenant", "1").Value);
        Assert.True(BlobKey.From("tenant/1/a.pdf").IsUnder(BlobPrefix.From("tenant/1/")));
        Assert.False(BlobKey.From("tenant/10/a.pdf").IsUnder(BlobPrefix.From("tenant/1/")));
        Assert.Equal("tenant/1/", BlobKey.From("tenant/1/a.pdf").Parent.Value);
    }

    [Fact]
    public void The_download_name_keeps_accents_for_modern_browsers_and_ascii_for_old_ones()
    {
        var header = ContentDisposition.Attachment("C:\\pasta\\Proposta \"final\" ção.pdf");

        Assert.Equal("attachment; filename=\"Proposta final cao.pdf\"; filename*=UTF-8''Proposta%20final%20%C3%A7%C3%A3o.pdf", header);
        Assert.Equal("inline", ContentDisposition.Inline(null));
    }
}
