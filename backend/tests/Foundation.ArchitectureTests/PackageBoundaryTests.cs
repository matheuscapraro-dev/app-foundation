using System.Reflection;

namespace Foundation.ArchitectureTests;

/// <summary>
/// Fronteiras dos pacotes. Pacote da plataforma não conhece app nenhum, e cada um só puxa o que
/// declara: quem usa só os contratos não carrega SDK de nuvem nem ASP.NET.
/// </summary>
public class PackageBoundaryTests
{
    private static readonly Assembly Domain = typeof(Foundation.Domain.Entity).Assembly;
    private static readonly Assembly Application = typeof(Foundation.Application.ITenantContext).Assembly;
    private static readonly Assembly Persistence = typeof(Foundation.Persistence.PlatformDbContext).Assembly;
    private static readonly Assembly IdentityDomain = typeof(Foundation.Identity.User).Assembly;
    private static readonly Assembly Identity = typeof(Foundation.Identity.SessionManager).Assembly;
    private static readonly Assembly IdentityAspNetCore = typeof(Foundation.Identity.AspNetCore.IdentityEndpoints).Assembly;
    private static readonly Assembly IdentityTesting = typeof(Foundation.Identity.Testing.FakeOidcProvider).Assembly;
    private static readonly Assembly Email = typeof(Foundation.Email.EmailDependencyInjection).Assembly;
    private static readonly Assembly Mcp = typeof(Foundation.Mcp.McpServer).Assembly;
    private static readonly Assembly ServiceAuth = typeof(Foundation.ServiceAuth.ServiceAuthentication).Assembly;
    private static readonly Assembly Observability = typeof(Foundation.Observability.TelemetryConventions).Assembly;
    private static readonly Assembly Web = typeof(Foundation.Web.ApiResults).Assembly;
    private static readonly Assembly References = typeof(Foundation.References.ReferenceOutboxInterceptor).Assembly;
    private static readonly Assembly Audit = typeof(Foundation.Audit.AuditInterceptor).Assembly;
    private static readonly Assembly AuditAspNetCore = typeof(Foundation.Audit.AspNetCore.AuditEndpoints).Assembly;
    private static readonly Assembly Realtime = typeof(Foundation.Realtime.IRealtimePublisher).Assembly;
    private static readonly Assembly RealtimeAspNetCore = typeof(Foundation.Realtime.AspNetCore.StreamEndpoints).Assembly;
    private static readonly Assembly Notifications = typeof(Foundation.Notifications.INotifier).Assembly;
    private static readonly Assembly NotificationsAspNetCore = typeof(Foundation.Notifications.AspNetCore.NotificationsEndpoints).Assembly;
    private static readonly Assembly Files = typeof(Foundation.Files.FileUploads).Assembly;
    private static readonly Assembly Notes = typeof(Foundation.Notes.NoteEditor).Assembly;
    private static readonly Assembly NotesAspNetCore = typeof(Foundation.Notes.AspNetCore.NotesEndpoints).Assembly;
    private static readonly Assembly Labels = typeof(Foundation.Labels.LabelCatalog).Assembly;
    private static readonly Assembly LabelsAspNetCore = typeof(Foundation.Labels.AspNetCore.LabelsEndpoints).Assembly;
    private static readonly Assembly Assignment = typeof(Foundation.Assignment.AssignmentRouter).Assembly;
    private static readonly Assembly AssignmentAspNetCore = typeof(Foundation.Assignment.AspNetCore.AssignmentEndpoints).Assembly;
    private static readonly Assembly Views = typeof(Foundation.Views.SavedViewBook).Assembly;
    private static readonly Assembly ViewsAspNetCore = typeof(Foundation.Views.AspNetCore.ViewsEndpoints).Assembly;
    private static readonly Assembly Help = typeof(Foundation.Help.HelpBook).Assembly;
    private static readonly Assembly HelpAspNetCore = typeof(Foundation.Help.AspNetCore.HelpEndpoints).Assembly;
    private static readonly Assembly Search = typeof(Foundation.Search.ContentSearch).Assembly;
    private static readonly Assembly SearchAspNetCore = typeof(Foundation.Search.AspNetCore.SearchEndpoints).Assembly;
    private static readonly Assembly RecordSearch = typeof(Foundation.RecordSearch.RecordFinder).Assembly;
    private static readonly Assembly RecordSearchAspNetCore = typeof(Foundation.RecordSearch.AspNetCore.RecordSearchEndpoints).Assembly;
    private static readonly Assembly StorageAbstractions = typeof(Foundation.Storage.IBlobStore).Assembly;
    private static readonly Assembly Storage = typeof(Foundation.Storage.Hosting.StorageBuilder).Assembly;
    private static readonly Assembly StorageS3 = typeof(Foundation.Storage.S3.S3BlobOptions).Assembly;
    private static readonly Assembly StorageAspNetCore = typeof(Foundation.Storage.AspNetCore.LocalBlobEndpoints).Assembly;

    public static TheoryData<string> Packages() =>
        [.. new[] { Domain, Application, Persistence, IdentityDomain, Identity, IdentityAspNetCore, IdentityTesting, Email, Mcp, ServiceAuth, Observability, Web, References, Audit, AuditAspNetCore, Realtime, RealtimeAspNetCore, Notifications, NotificationsAspNetCore, Files, Notes, NotesAspNetCore, Labels, LabelsAspNetCore, Assignment, AssignmentAspNetCore, Views, ViewsAspNetCore, Help, HelpAspNetCore, Search, SearchAspNetCore, RecordSearch, RecordSearchAspNetCore, StorageAbstractions, Storage, StorageS3, StorageAspNetCore }.Select(a => a.GetName().Name!)];

    [Theory]
    [MemberData(nameof(Packages))]
    public void A_package_references_only_the_platform_the_runtime_and_known_libraries(string package)
    {
        string[] allowed = ["System", "Microsoft", "netstandard", "Foundation", "AWSSDK", "Mediator", "FluentValidation", "Npgsql", "EFCore", "OpenTelemetry", "ModelContextProtocol", "Polly", "Cronos", "JsonSchema.Net", "JsonPointer.Net", "YamlDotNet"];

        var foreign = Assembly.Load(package).GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .Where(name => !allowed.Any(prefix => name == prefix || name.StartsWith(prefix + ".", StringComparison.Ordinal)))
            .ToArray();

        Assert.Empty(foreign);
    }

    [Theory]
    [InlineData("Foundation.Domain")]
    [InlineData("Foundation.Storage.Abstractions")]
    public void Contracts_depend_on_nothing_but_the_runtime(string package)
    {
        var references = Assembly.Load(package).GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .Where(name => name != "netstandard" && !name.StartsWith("System", StringComparison.Ordinal))
            .ToArray();

        Assert.Empty(references);
    }

    [Fact]
    public void Identity_domain_depends_only_on_the_runtime_and_the_platform_domain()
    {
        var references = IdentityDomain.GetReferencedAssemblies()
            .Select(reference => reference.Name!)
            .Where(name => name != "netstandard" && !name.StartsWith("System", StringComparison.Ordinal))
            .ToArray();

        Assert.Equal(["Foundation.Domain"], references);
    }

    [Fact]
    public void Identity_core_does_not_pull_aspnet_so_a_worker_stays_lean()
    {
        var references = Identity.GetReferencedAssemblies().Select(reference => reference.Name!).ToArray();

        Assert.DoesNotContain(references, name => name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }

    [Fact]
    public void Identity_core_does_not_pull_the_bus()
    {
        var identity = Identity.GetReferencedAssemblies().Select(reference => reference.Name!).ToArray();

        Assert.DoesNotContain(identity, name => name.StartsWith("Foundation.Messaging", StringComparison.Ordinal) || name.StartsWith("NATS", StringComparison.Ordinal));
    }

    [Fact]
    public void Notifications_core_does_not_pull_aspnet_so_the_worker_delivers()
    {
        foreach (var package in new[] { Notifications })
        {
            var references = package.GetReferencedAssemblies().Select(reference => reference.Name!).ToArray();
            Assert.DoesNotContain(references, name => name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Files_and_notes_cores_do_not_pull_aspnet_so_the_worker_cleans_and_notifies()
    {
        foreach (var package in new[] { Files, Notes })
        {
            var references = package.GetReferencedAssemblies().Select(reference => reference.Name!).ToArray();
            Assert.DoesNotContain(references, name => name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Labels_assignment_views_help_and_search_cores_do_not_pull_aspnet_so_the_worker_can_use_them()
    {
        foreach (var package in new[] { Labels, Assignment, Views, Help, Search })
        {
            var references = package.GetReferencedAssemblies().Select(reference => reference.Name!).ToArray();
            Assert.DoesNotContain(references, name => name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Audit_core_does_not_pull_aspnet_so_the_worker_records_too()
    {
        var references = Audit.GetReferencedAssemblies().Select(reference => reference.Name!).ToArray();

        Assert.DoesNotContain(references, name => name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }

    [Fact]
    public void Realtime_core_does_not_pull_aspnet_so_a_worker_can_publish()
    {
        var references = Realtime.GetReferencedAssemblies().Select(reference => reference.Name!).ToArray();

        Assert.DoesNotContain(references, name => name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }

    [Fact]
    public void Email_does_not_pull_aspnet_so_a_worker_stays_lean()
    {
        var references = Email.GetReferencedAssemblies().Select(reference => reference.Name!).ToArray();

        Assert.DoesNotContain(references, name => name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }

    [Fact]
    public void Storage_core_does_not_pull_cloud_sdks_or_aspnet()
    {
        var references = Storage.GetReferencedAssemblies().Select(reference => reference.Name!).ToArray();

        Assert.DoesNotContain(references, name => name.StartsWith("AWSSDK", StringComparison.Ordinal));
        Assert.DoesNotContain(references, name => name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }

    [Fact]
    public void Telemetry_does_not_pull_aspnet_so_a_worker_stays_lean()
    {
        var references = Observability.GetReferencedAssemblies().Select(reference => reference.Name!).ToArray();

        Assert.DoesNotContain(references, name => name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
        Assert.DoesNotContain(references, name => name.StartsWith("OpenTelemetry.Instrumentation.AspNetCore", StringComparison.Ordinal));
    }
}
