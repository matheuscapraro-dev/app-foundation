using System.Reflection;
using System.Text.RegularExpressions;
using Mediator;
using NetArchTest.Rules;
using Foundation.Application;

namespace TemplateApp.ArchitectureTests;

/// <summary>
/// Regras de arquitetura verificadas no build. Se uma prova daqui quebrar, a mudança cruzou uma
/// fronteira de camada ou fugiu de uma convenção que o resto do código assume.
/// </summary>
public class ArchitectureTests
{
    private const string DomainNamespace = "TemplateApp.Domain";
    private const string ApplicationNamespace = "TemplateApp.Application";
    private const string InfrastructureNamespace = "TemplateApp.Infrastructure";
    private const string ApiNamespace = "TemplateApp.Api";
    private const string WorkerNamespace = "TemplateApp.Worker";

    // Entity e os outros tipos de base vêm da plataforma, em outro assembly: a âncora é um tipo do app.
    private static readonly Assembly DomainAssembly = typeof(Domain.Tenancy.Tenant).Assembly;
    private static readonly Assembly ApplicationAssembly = typeof(Application.DependencyInjection).Assembly;
    private static readonly Assembly InfrastructureAssembly = typeof(Infrastructure.DependencyInjection).Assembly;
    private static readonly Assembly ApiAssembly = typeof(Program).Assembly;
    private static readonly Assembly WorkerAssembly = Assembly.Load(WorkerNamespace);

    [Fact]
    public void Domain_depends_on_nothing_but_the_base_library()
    {
        var result = Types.InAssembly(DomainAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(
                ApplicationNamespace,
                InfrastructureNamespace,
                ApiNamespace,
                WorkerNamespace,
                "Microsoft.EntityFrameworkCore",
                "Microsoft.AspNetCore",
                "Mediator",
                "FluentValidation",
                "Npgsql")
            .GetResult();

        AssertSuccessful(result);
    }

    [Fact]
    public void Application_does_not_depend_on_infrastructure_web_or_database_driver()
    {
        var result = Types.InAssembly(ApplicationAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(InfrastructureNamespace, ApiNamespace, WorkerNamespace, "Microsoft.AspNetCore", "Npgsql")
            .GetResult();

        AssertSuccessful(result);
    }

    [Fact]
    public void Infrastructure_does_not_depend_on_the_hosts()
    {
        var result = Types.InAssembly(InfrastructureAssembly)
            .ShouldNot()
            .HaveDependencyOnAny(ApiNamespace, WorkerNamespace)
            .GetResult();

        AssertSuccessful(result);
    }

    [Fact]
    public void Hosts_do_not_depend_on_each_other()
    {
        // API e worker são duas composições das mesmas camadas; o que for comum mora nas camadas.
        AssertSuccessful(Types.InAssembly(ApiAssembly).ShouldNot().HaveDependencyOn(WorkerNamespace).GetResult());
        AssertSuccessful(Types.InAssembly(WorkerAssembly).ShouldNot().HaveDependencyOn(ApiNamespace).GetResult());
    }

    [Fact]
    public void The_worker_does_not_serve_http()
    {
        var result = Types.InAssembly(WorkerAssembly)
            .ShouldNot()
            .HaveDependencyOnAny("Microsoft.AspNetCore.Builder", "Microsoft.AspNetCore.Http", "Microsoft.AspNetCore.Routing")
            .GetResult();

        AssertSuccessful(result);
    }

    [Fact]
    public void Use_case_handlers_are_sealed()
    {
        var result = Types.InAssembly(ApplicationAssembly)
            .That()
            .ImplementInterface(typeof(ICommandHandler<,>))
            .Or()
            .ImplementInterface(typeof(IQueryHandler<,>))
            .Should()
            .BeSealed()
            .GetResult();

        AssertSuccessful(result);
    }

    [Fact]
    public void Domain_event_handlers_are_sealed_and_internal()
    {
        // Um handler é um detalhe da aplicação: ninguém de fora o chama nem herda dele. Cada reação
        // nova a um evento é uma classe nova, não uma subclasse.
        var offenders = ApplicationAssembly.GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false })
            .Where(type => type.GetInterfaces().Any(candidate =>
                candidate.IsGenericType
                && candidate.GetGenericTypeDefinition() == typeof(IDomainEventHandler<>)))
            .Where(type => !type.IsSealed || type.IsPublic)
            .Select(type => type.FullName)
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void Every_use_case_returns_a_Result()
    {
        // O pipeline (validação, instrumentação) e a conversão para HTTP assumem Result/Result<T>.
        var offenders = ApplicationAssembly.GetTypes()
            .Where(type => type is { IsAbstract: false, IsInterface: false })
            .SelectMany(type => type.GetInterfaces()
                .Where(candidate => candidate.IsGenericType
                    && (candidate.GetGenericTypeDefinition() == typeof(ICommand<>)
                        || candidate.GetGenericTypeDefinition() == typeof(IQuery<>)))
                .Where(candidate => !typeof(IOperationResult).IsAssignableFrom(candidate.GetGenericArguments()[0]))
                .Select(_ => type.FullName))
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void Every_domain_event_has_a_unique_stable_name_in_the_public_convention()
    {
        // "assunto.acontecimento", minúsculo: é o que fica gravado na outbox.
        var pattern = new Regex(@"^[a-z][a-z_]*(\.[a-z][a-z_]*)+$");
        var names = DomainAssembly.GetTypes()
            .Where(type => typeof(IDomainEvent).IsAssignableFrom(type) && type is { IsAbstract: false, IsInterface: false })
            .Select(type => (Type: type, Name: type.GetCustomAttribute<DomainEventAttribute>()?.Name))
            .ToList();

        Assert.All(names, entry => Assert.False(
            string.IsNullOrWhiteSpace(entry.Name),
            $"{entry.Type.FullName} precisa de [DomainEvent(\"nome\")]."));
        Assert.All(names, entry => Assert.Matches(pattern, entry.Name!));
        Assert.Equal(names.Count, names.Select(entry => entry.Name).Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Tenant_owned_entities_keep_TenantId_read_only_from_the_outside()
    {
        // Só o interceptor de persistência (via EF) pode preencher a empresa de um registro.
        var offenders = DomainAssembly.GetTypes()
            .Where(type => typeof(ITenantOwned).IsAssignableFrom(type) && type is { IsAbstract: false, IsInterface: false })
            .Where(type => type.GetProperty(nameof(ITenantOwned.TenantId))?.SetMethod is { IsPublic: true })
            .Select(type => type.FullName)
            .ToList();

        Assert.Empty(offenders);
    }

    private static void AssertSuccessful(NetArchTest.Rules.TestResult result) =>
        Assert.True(
            result.IsSuccessful,
            $"Tipos que violam a regra: {string.Join(", ", result.FailingTypeNames ?? [])}");

    /// <summary>
    /// <c>ExecuteUpdate</c>, <c>ExecuteDelete</c> e SQL cru gravam por fora do contexto, e a auditoria não vê. O
    /// arquivo que usa registra a ação (<c>AuditTrail.Record</c>) ou diz, num comentário
    /// <c>// Auditoria:</c>, por que aquilo não é mudança de ninguém.
    /// </summary>
    [Fact]
    public void Writes_that_bypass_the_context_say_what_happens_to_the_audit()
    {
        var separator = Path.DirectorySeparatorChar;
        var source = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(ThisFile())!, "..", "..", "src"));
        var silent = Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{separator}obj{separator}", StringComparison.Ordinal)
                && !file.Contains($"{separator}Migrations{separator}", StringComparison.Ordinal))
            .Where(file =>
            {
                var text = File.ReadAllText(file);
                return (text.Contains(".ExecuteUpdateAsync(", StringComparison.Ordinal) || text.Contains(".ExecuteDeleteAsync(", StringComparison.Ordinal)
                        || text.Contains(".ExecuteSql", StringComparison.Ordinal))
                    && !text.Contains("// Auditoria:", StringComparison.Ordinal)
                    && !text.Contains("audit.Record", StringComparison.Ordinal);
            })
            .Select(file => Path.GetRelativePath(source, file))
            .ToList();

        Assert.True(silent.Count == 0, $"Gravação por fora do contexto sem dizer o que acontece com a auditoria: {string.Join(", ", silent)}");
    }

    private static string ThisFile([System.Runtime.CompilerServices.CallerFilePath] string path = "") => path;
}
