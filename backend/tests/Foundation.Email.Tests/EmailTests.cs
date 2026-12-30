using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Foundation.Application.Email;

namespace Foundation.Email.Tests;

public class EmailTests
{
    private static readonly EmailMessage Message = new("ana@cliente.test", "Ana", "Convite", "<p>Olá</p>", "Olá");

    [Fact]
    public async Task Without_a_provider_the_email_goes_to_the_log_and_nothing_leaves()
    {
        using var host = Host([]);

        var sender = host.Services.GetRequiredService<IEmailSender>();
        await sender.SendAsync(Message, TestContext.Current.CancellationToken);

        Assert.IsType<LogEmailSender>(sender);
    }

    [Fact]
    public async Task Brevo_receives_sender_recipient_and_both_bodies_with_the_api_key()
    {
        var brevo = new RecordingHandler(HttpStatusCode.Created);
        using var host = Host(BrevoSettings(), brevo);

        await host.Services.GetRequiredService<IEmailSender>().SendAsync(Message, TestContext.Current.CancellationToken);

        var request = Assert.Single(brevo.Requests);
        Assert.Equal("https://api.brevo.com/v3/smtp/email", request.Uri);
        Assert.Equal("chave-de-prova", request.ApiKey);
        using var body = JsonDocument.Parse(request.Body);
        Assert.Equal("nao-responda@app.test", body.RootElement.GetProperty("sender").GetProperty("email").GetString());
        Assert.Equal("App", body.RootElement.GetProperty("sender").GetProperty("name").GetString());
        Assert.Equal("ana@cliente.test", body.RootElement.GetProperty("to")[0].GetProperty("email").GetString());
        Assert.Equal("<p>Olá</p>", body.RootElement.GetProperty("htmlContent").GetString());
        Assert.Equal("Olá", body.RootElement.GetProperty("textContent").GetString());
    }

    [Fact]
    public async Task A_refusal_from_brevo_is_an_exception_so_the_outbox_retries()
    {
        using var host = Host(BrevoSettings(), new RecordingHandler(HttpStatusCode.BadRequest));

        var error = await Assert.ThrowsAsync<HttpRequestException>(() =>
            host.Services.GetRequiredService<IEmailSender>().SendAsync(Message, TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.BadRequest, error.StatusCode);
    }

    [Fact]
    public void Brevo_without_an_api_key_does_not_start()
    {
        var settings = BrevoSettings();
        settings.Remove("Email:Brevo:ApiKey");
        using var host = Host(settings);

        var error = Assert.Throws<OptionsValidationException>(() => host.Services.GetRequiredService<IOptions<EmailOptions>>().Value);

        Assert.Contains("Email:Brevo:ApiKey", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_sender_registered_before_wins_so_tests_can_capture_emails()
    {
        var builder = new HostApplicationBuilder();
        var capturing = new CapturingSender();
        builder.Services.AddSingleton<IEmailSender>(capturing);
        builder.Services.AddFoundationEmail();
        using var host = builder.Build();

        await host.Services.GetRequiredService<IEmailSender>().SendAsync(Message, TestContext.Current.CancellationToken);

        Assert.Equal(Message, Assert.Single(capturing.Sent));
    }

    [Theory]
    [InlineData("Development", true)]
    [InlineData("Production", false)]
    [InlineData("Staging", false)]
    public async Task The_log_only_shows_the_link_in_development(string environment, bool showsBody)
    {
        var logger = new RecordingLogger();
        var sender = new LogEmailSender(logger, new FakeEnvironment(environment));
        var withLink = Message with { Text = "Aceite: https://app.test/invite?token=segredo-do-link" };

        await sender.SendAsync(withLink, TestContext.Current.CancellationToken);

        var line = Assert.Single(logger.Lines);
        Assert.Equal(showsBody, line.Contains("segredo-do-link", StringComparison.Ordinal));
        Assert.Contains("Convite", line, StringComparison.Ordinal);
    }

    private static Dictionary<string, string?> BrevoSettings() => new()
    {
        ["Email:Provider"] = "Brevo",
        ["Email:FromAddress"] = "nao-responda@app.test",
        ["Email:FromName"] = "App",
        ["Email:Brevo:ApiKey"] = "chave-de-prova",
    };

    private static IHost Host(Dictionary<string, string?> settings, HttpMessageHandler? brevo = null)
    {
        var builder = new HostApplicationBuilder();
        builder.Configuration.AddInMemoryCollection(settings);
        builder.Services.AddFoundationEmail();
        if (brevo is not null)
        {
            builder.Services.AddHttpClient<BrevoEmailSender>().ConfigurePrimaryHttpMessageHandler(() => brevo);
        }

        return builder.Build();
    }

    private sealed class RecordingHandler(HttpStatusCode status) : HttpMessageHandler
    {
        public List<(string Uri, string? ApiKey, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var apiKey = request.Headers.TryGetValues("api-key", out var values) ? values.Single() : null;
            Requests.Add((request.RequestUri!.AbsoluteUri, apiKey, await request.Content!.ReadAsStringAsync(cancellationToken)));
            return new HttpResponseMessage(status) { Content = new StringContent("{}") };
        }
    }

    private sealed class RecordingLogger : Microsoft.Extensions.Logging.ILogger<LogEmailSender>
    {
        public List<string> Lines { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(
            Microsoft.Extensions.Logging.LogLevel logLevel,
            Microsoft.Extensions.Logging.EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter) => Lines.Add(formatter(state, exception));
    }

    private sealed class FakeEnvironment(string name) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = name;

        public string ApplicationName { get; set; } = "prova";

        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;

        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } =
            new Microsoft.Extensions.FileProviders.NullFileProvider();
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
}
