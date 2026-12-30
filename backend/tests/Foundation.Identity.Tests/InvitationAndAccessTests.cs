using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Foundation.Application.Email;

namespace Foundation.Identity.Tests;

/// <summary>O convite padrão e o registro de acesso no provedor de identidade, sem banco.</summary>
public class InvitationAndAccessTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_default_invitation_names_the_product_escapes_outside_text_and_links_to_the_invite_screen()
    {
        var sender = new CapturingSender();
        using var services = Services(
            new() { ["App:BaseUrl"] = "https://app.test/", ["App:ProductName"] = "Produto" },
            collection => collection.AddSingleton<IEmailSender>(sender));
        await using var scope = services.CreateAsyncScope();

        await scope.ServiceProvider.GetRequiredService<IInvitationMailer>()
            .SendAsync(new InvitationEmail("bia@cliente.test", "Ana <script>", "Fábrica & Cia", "tok/en+1"), Ct);

        var email = Assert.Single(sender.Sent);
        Assert.Equal("bia@cliente.test", email.ToAddress);
        Assert.Equal("Ana <script> convidou você para a Fábrica & Cia no Produto", email.Subject);
        Assert.Contains("https://app.test/invite?token=tok%2Fen%2B1", email.Text, StringComparison.Ordinal);
        Assert.Contains("Ana &lt;script&gt;", email.Html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script>", email.Html, StringComparison.Ordinal);
        Assert.Contains("&amp; Cia", email.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_invitation_mailer_from_the_app_replaces_the_default()
    {
        var sender = new CapturingSender();
        var mailer = new AppMailer();
        using var services = Services([], collection =>
        {
            collection.AddSingleton<IEmailSender>(sender);
            collection.AddSingleton<IInvitationMailer>(mailer);
        });

        await services.GetRequiredService<IInvitationMailer>()
            .SendAsync(new InvitationEmail("bia@cliente.test", "Ana", "Empresa", "token"), Ct);

        Assert.Single(mailer.Sent);
        Assert.Empty(sender.Sent);
    }

    private static IConfiguration Configuration(Dictionary<string, string?> settings) =>
        new ConfigurationBuilder().AddInMemoryCollection(settings).Build();

    private static ServiceProvider Services(
        Dictionary<string, string?> settings,
        Action<IServiceCollection> configure)
    {
        var collection = new ServiceCollection();
        collection.AddLogging();
        collection.AddSingleton(Configuration(settings));
        collection.AddFoundationIdentity();
        configure(collection);

        return collection.BuildServiceProvider();
    }

    private sealed class CapturingSender : IEmailSender
    {
        public List<EmailMessage> Sent { get; } = [];

        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            Sent.Add(message);
            return Task.CompletedTask;
        }
    }

    private sealed class AppMailer : IInvitationMailer
    {
        public List<InvitationEmail> Sent { get; } = [];

        public Task SendAsync(InvitationEmail invitation, CancellationToken cancellationToken)
        {
            Sent.Add(invitation);
            return Task.CompletedTask;
        }
    }
}
