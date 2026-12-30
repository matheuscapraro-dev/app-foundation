using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Npgsql;
using Foundation.Application.Email;
using Foundation.Identity;
using Foundation.Identity.Testing;
using Foundation.Mcp;
using Foundation.ServiceAuth;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(TemplateApp.Api.IntegrationTests.ApiFactory))]

namespace TemplateApp.Api.IntegrationTests;

/// <summary>
/// Sobe a API inteira em memória contra um Postgres de verdade, compartilhada por todas as provas.
/// Por padrão cria um container (Docker). Sem Docker, aponte <c>FOUNDATION_TEST_DATABASE</c> para um
/// Postgres existente: cada execução cria e apaga um banco próprio nele. As provas não limpam dados
/// entre si; cada uma cadastra a própria empresa, e o isolamento por empresa faz o resto. O Foundation
/// ID é de mentira (<see cref="Oidc"/>, em memória).
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string ConnectionStringVariable = "FOUNDATION_TEST_DATABASE";
    public const string AllowedOrigin = "http://app.test";

    /// <summary>A audiência do app nos tokens do provedor de identidade de mentira (o que o MCP aceita).</summary>
    public const string McpAudience = "templateapp-mcp-test";
    public const string McpClient = "agente-de-prova";

    /// <summary>A conta de serviço de outro app, que pergunta aqui em nome de uma pessoa.</summary>
    public const string ServiceClient = "svc-sample-prova";
    public const string ServiceAudience = "projeto-foundation-prova";

    /// <summary>A chave do provedor de identidade em <c>Auth:Providers</c>.</summary>
    public const string Provider = "foundation";

    private PostgreSqlContainer? _container;
    private string? _adminConnectionString;
    private string? _databaseName;
    private string _connectionString = string.Empty;

    /// <summary>O provedor de identidade de mentira, com que todas as provas entram.</summary>
    public static FakeOidcProvider Oidc { get; } = new() { AccessTokenClient = McpClient };

    /// <summary>Os e-mails que a API "enviou" (convites), para as provas lerem os links.</summary>
    public TestMailbox Mailbox { get; } = new();


    public async ValueTask InitializeAsync()
    {
        var configured = Environment.GetEnvironmentVariable(ConnectionStringVariable);
        if (string.IsNullOrWhiteSpace(configured))
        {
            _container = new PostgreSqlBuilder("postgres:17-alpine").Build();
            await _container.StartAsync();
            _connectionString = _container.GetConnectionString();
        }
        else
        {
            _databaseName = $"templateapp_test_{Guid.NewGuid():N}";
            _adminConnectionString = new NpgsqlConnectionStringBuilder(configured) { Database = "postgres" }.ConnectionString;
            _connectionString = new NpgsqlConnectionStringBuilder(configured) { Database = _databaseName }.ConnectionString;
        }

        // Sobe a API (e aplica as migrations) aqui, uma única vez. A criação preguiçosa do
        // WebApplicationFactory não é thread-safe, e as classes de prova rodam em paralelo.
        _ = Services;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();

        if (_container is not null)
        {
            await _container.DisposeAsync();
        }

        if (_adminConnectionString is not null && _databaseName is not null)
        {
            try
            {
                NpgsqlConnection.ClearAllPools();
                await using var connection = new NpgsqlConnection(_adminConnectionString);
                await connection.OpenAsync();
#pragma warning disable CA2100 // O nome do banco é gerado aqui (GUID), não vem de entrada externa.
                await using var command = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)", connection);
#pragma warning restore CA2100
                await command.ExecuteNonQueryAsync();
            }
            catch (NpgsqlException exception)
            {
                // Um banco de prova que sobrou não invalida as provas que já passaram: avisa e segue.
                await Console.Error.WriteLineAsync($"[ApiFactory] Não foi possível apagar o banco {_databaseName}: {exception}");
            }
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Database", _connectionString);
        builder.UseSetting("Database:MigrateOnStartup", "true");
        builder.UseSetting("Auth:AllowSelfSignup", "true");
        builder.UseSetting("Auth:CentralProvider", Provider);
        builder.UseSetting($"Auth:Providers:{Provider}:Authority", FakeOidcProvider.Issuer);
        builder.UseSetting($"Auth:Providers:{Provider}:ClientId", FakeOidcProvider.ClientId);
        builder.UseSetting($"Auth:Providers:{Provider}:ClientSecret", FakeOidcProvider.ClientSecret);
        builder.UseSetting($"Auth:Providers:{Provider}:DisplayName", "provedor de identidade");
        builder.UseSetting($"Auth:Providers:{Provider}:AccountUrl", $"{FakeOidcProvider.Issuer}/conta");
        builder.UseSetting($"Auth:Providers:{Provider}:EndSessionHint", "LoginName");
        builder.UseSetting($"Auth:Providers:{Provider}:OrganizationClaim", "org_id");
        builder.UseSetting("Mcp:Enabled", "true");
        builder.UseSetting("Mcp:Audiences:0", McpAudience);
        builder.UseSetting("Mcp:AllowedClients:0", McpClient);
        builder.UseSetting("ServiceAuth:Audiences:0", ServiceAudience);
        builder.UseSetting($"ServiceAuth:Callers:{ServiceClient}", "sample");
        builder.UseSetting("App:BaseUrl", AllowedOrigin);
        // Barramento ligado sem NATS de verdade: a outbox das mensagens é gravada; nada é publicado (o
        // despachante é do worker).
        builder.UseSetting("Nats:Url", "nats://127.0.0.1:1");
        builder.UseSetting("Auth:Session:SecureCookie", "false");
        // Sessão (quase) sem cache: as provas mexem no banco e querem ver o efeito na hora.
        builder.UseSetting("Auth:Session:CacheDuration", "00:00:00.001");
        builder.UseSetting("Security:AllowedOrigins:0", AllowedOrigin);
        builder.UseSetting("RateLimiting:AuthPermitsPerMinute", "100000");
        builder.UseSetting("RateLimiting:GlobalPermitsPerMinute", "100000");
        builder.UseSetting("RateLimiting:TenantPermitsPerMinute", "100000");
        // Cada resposta diz quantas consultas fez (TestClient.DatabaseQueries): as provas pegam o N+1.
        builder.UseSetting("DatabaseQueries:ServerTiming", "true");
        builder.UseSetting("Outbox:Enabled", "true");
        // Intervalo longo de propósito: as provas só passam se o aviso do banco (NOTIFY) acordar a outbox.
        builder.UseSetting("Outbox:PollingInterval", "00:00:30");
        builder.UseSetting("Logging:LogLevel:Default", "Warning");
        // Os arquivos em memória: as provas não escrevem no disco.
        builder.UseSetting("Storage:Containers:files:Provider", "InMemory");

        builder.ConfigureTestServices(services =>
        {
            UseTestDoubles(services);
            UseProvider(services, Oidc);
        });
    }

    /// <summary>Troca o que fala com o mundo de fora pelas peças de mentira desta fábrica.</summary>
    public void UseTestDoubles(IServiceCollection services)
    {
        services.RemoveAll<IEmailSender>();
        services.AddSingleton<IEmailSender>(Mailbox);
    }

    /// <summary>Aponta o login e o MCP para um provedor de mentira em vez da internet.</summary>
    public static void UseProvider(IServiceCollection services, FakeOidcProvider provider)
    {
        services.PostConfigure<OpenIdConnectOptions>(Provider, options =>
        {
            options.Configuration = provider.Configuration;
            options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(provider.Configuration);
            options.Backchannel = new HttpClient(provider);
        });

        foreach (var scheme in new[] { McpAuthenticationDefaults.Scheme, ServiceAuthDefaults.Scheme })
        {
            services.PostConfigure<JwtBearerOptions>(scheme, options =>
            {
                options.Configuration = provider.Configuration;
                options.ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(provider.Configuration);
            });
        }
    }
}
