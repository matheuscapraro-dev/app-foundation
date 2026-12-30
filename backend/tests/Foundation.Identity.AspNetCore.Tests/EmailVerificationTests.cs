using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Foundation.Identity.AspNetCore.Tests;

/// <summary>Quando o e-mail que o provedor manda vale como confirmado (o Microsoft Entra ID não manda <c>email_verified</c>).</summary>
public class EmailVerificationTests
{
    [Theory]
    [InlineData(false, null, false)]
    [InlineData(true, null, true)]
    [InlineData(false, "true", true)]
    [InlineData(true, "false", false)]
    public void Silence_only_counts_as_verified_when_the_directory_is_trusted(bool trustEmail, string? claim, bool expected)
    {
        var settings = new ExternalProviderSettings { TrustEmail = trustEmail };

        Assert.Equal(expected, IdentityWebDependencyInjection.IsEmailVerified(settings, claim));
    }

    [Theory]
    [InlineData("https://login.microsoftonline.com/common/v2.0", true)]
    [InlineData("https://login.microsoftonline.com/Organizations/v2.0", true)]
    [InlineData("https://login.microsoftonline.com/consumers/v2.0/", true)]
    [InlineData("https://login.microsoftonline.com/8f3b2c1a-0000-4000-8000-000000000001/v2.0", false)]
    [InlineData("https://id.example.com", false)]
    public void Only_a_single_directory_may_be_trusted_with_the_email(string authority, bool anyDirectory) =>
        Assert.Equal(anyDirectory, IdentityWebDependencyInjection.AcceptsAnyDirectory(authority));

    [Fact]
    public void Trusting_the_email_of_any_directory_stops_the_app_from_starting()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Auth:CentralProvider"] = "microsoft",
            ["Auth:Providers:microsoft:Authority"] = "https://login.microsoftonline.com/common/v2.0",
            ["Auth:Providers:microsoft:ClientId"] = "id",
            ["Auth:Providers:microsoft:ClientSecret"] = "segredo",
            ["Auth:Providers:microsoft:TrustEmail"] = "true",
        }).Build();
        var services = new ServiceCollection();

        var error = Assert.Throws<InvalidOperationException>(() => services.AddAuthentication().AddFoundationIdentityWeb(configuration));

        Assert.Contains("TrustEmail", error.Message, StringComparison.Ordinal);
    }
}
