using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Foundation.Assignment;
using Foundation.Identity;
using Foundation.Notifications;

namespace Foundation.Organize.Tests;

/// <summary>O responsável padrão de ponta a ponta: as regras, quem recebe ao chegar e os avisos da troca.</summary>
public sealed class AssignmentTests(OrganizeApp app) : IClassFixture<OrganizeApp>
{
    private const string Reader = TestPermissions.Read;
    private const string Admin = TestPermissions.Read + "," + TestPermissions.Write + "," + TestPermissions.Manage;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Whoever_configures_sets_who_receives_and_the_screen_lists_who_can_receive()
    {
        var (tenant, people) = await app.NewCompanyAsync("Guilherme", "Ana");
        var (guilherme, ana) = (people[0], people[1]);

        // Sem regra, tudo fica na fila; os atendentes podem receber orçamentos, mas não aprovações.
        var rules = await SendAsync<AssignmentRulesResponse>(HttpMethod.Get, "/assignment-rules", ana, tenant, Reader);
        Assert.Equal(["quote.request", "conversation.new", "approval"], rules.EntryPoints.Select(entryPoint => entryPoint.Id));
        var quotes = rules.EntryPoints[0];
        Assert.Null(quotes.Default);
        Assert.Empty(quotes.Scopes);
        Assert.Equal(["Ana", "Guilherme"], quotes.Candidates.Select(person => person.Name));
        Assert.Empty(rules.EntryPoints[2].Candidates);
        Assert.Equal(["WhatsApp comercial", "E-mail de vendas"], rules.EntryPoints[1].Scopes.Select(scope => scope.Name));

        // Só quem configura muda; a pessoa precisa poder receber; o recorte precisa existir.
        await SendAsync(HttpMethod.Put, "/assignment-rules/quote.request", ana, tenant, Reader, new AssignmentRuleInput(null, guilherme), HttpStatusCode.Forbidden);
        await SendAsync(HttpMethod.Put, "/assignment-rules/approval", ana, tenant, Admin, new AssignmentRuleInput(null, guilherme), HttpStatusCode.BadRequest);
        await SendAsync(HttpMethod.Put, "/assignment-rules/quote.request", ana, tenant, Admin, new AssignmentRuleInput(null, Guid.NewGuid()), HttpStatusCode.BadRequest);
        await SendAsync(HttpMethod.Put, "/assignment-rules/quote.request", ana, tenant, Admin, new AssignmentRuleInput("whatsapp", guilherme), HttpStatusCode.BadRequest);
        await SendAsync(HttpMethod.Put, "/assignment-rules/conversation.new", ana, tenant, Admin, new AssignmentRuleInput("telegram", guilherme), HttpStatusCode.BadRequest);
        await SendAsync(HttpMethod.Put, "/assignment-rules/nada", ana, tenant, Admin, new AssignmentRuleInput(null, guilherme), HttpStatusCode.NotFound);

        var set = await SendAsync<AssignmentEntryPointResponse>(HttpMethod.Put, "/assignment-rules/quote.request", ana, tenant, Admin, new AssignmentRuleInput(null, guilherme));
        Assert.Equal(new AssignmentPersonResponse(guilherme, "Guilherme"), set.Default);

        // Trocar e tirar a regra: a porta volta para a fila.
        set = await SendAsync<AssignmentEntryPointResponse>(HttpMethod.Put, "/assignment-rules/quote.request", ana, tenant, Admin, new AssignmentRuleInput(null, ana));
        Assert.Equal(ana, set.Default!.Id);
        set = await SendAsync<AssignmentEntryPointResponse>(HttpMethod.Put, "/assignment-rules/quote.request", ana, tenant, Admin, new AssignmentRuleInput(null, null));
        Assert.Null(set.Default);

        // Por canal: um recorte com pessoa, o outro sem.
        var channels = await SendAsync<AssignmentEntryPointResponse>(HttpMethod.Put, "/assignment-rules/conversation.new", ana, tenant, Admin, new AssignmentRuleInput("whatsapp", ana));
        Assert.Equal([ana, (Guid?)null], channels.Scopes.Select(scope => scope.Assignee?.Id));

        // Outra empresa não vê as regras desta.
        var (other, outsiders) = await app.NewCompanyAsync("Caio");
        var elsewhere = await SendAsync<AssignmentRulesResponse>(HttpMethod.Get, "/assignment-rules", outsiders[0], other, Reader);
        Assert.All(elsewhere.EntryPoints, entryPoint => Assert.Null(entryPoint.Default));
        Assert.All(elsewhere.EntryPoints[1].Scopes, scope => Assert.Null(scope.Assignee));
    }

    [Fact]
    public async Task What_arrives_goes_to_the_scope_rule_then_to_the_entry_point_rule_then_to_the_queue()
    {
        var (tenant, people) = await app.NewCompanyAsync("Guilherme", "Ana");
        var (guilherme, ana) = (people[0], people[1]);

        Assert.Null(await ResolveAsync(tenant, "quote.request", null));

        await SendAsync(HttpMethod.Put, "/assignment-rules/conversation.new", ana, tenant, Admin, new AssignmentRuleInput(null, guilherme));
        await SendAsync(HttpMethod.Put, "/assignment-rules/conversation.new", ana, tenant, Admin, new AssignmentRuleInput("whatsapp", ana));
        Assert.Equal(ana, await ResolveAsync(tenant, "conversation.new", "whatsapp"));
        Assert.Equal(guilherme, await ResolveAsync(tenant, "conversation.new", "email"));
        Assert.Equal(guilherme, await ResolveAsync(tenant, "conversation.new", null));

        // Ana sai da empresa: a regra dela cai e o WhatsApp passa para a regra da porta toda.
        await app.InTenantAsync(tenant, async services =>
        {
            var db = services.GetRequiredService<OrganizeTestContext>();
            foreach (var hook in services.GetServices<IMemberRemovalHook>())
            {
                await hook.OnRemovingAsync(ana, guilherme, Ct);
            }

            db.Memberships.Remove(await db.Memberships.SingleAsync(membership => membership.UserId == ana, Ct));
            return await db.SaveChangesAsync(Ct);
        });
        Assert.Equal(guilherme, await ResolveAsync(tenant, "conversation.new", "whatsapp"));
        Assert.False(await app.InTenantAsync(tenant, services => services.GetRequiredService<AssignmentRouter>().IsEligibleAsync("conversation.new", ana, Ct)));

        // Porta que o app não declarou é erro de programação, não fila silenciosa.
        await Assert.ThrowsAsync<InvalidOperationException>(() => ResolveAsync(tenant, "nada", null));
    }

    [Fact]
    public async Task A_rule_whose_person_lost_the_permission_is_skipped()
    {
        var (tenant, people) = await app.NewCompanyAsync(Role.Manager, "Gestora");
        var gestora = people[0];
        await SendAsync(HttpMethod.Put, "/assignment-rules/approval", gestora, tenant, Admin, new AssignmentRuleInput(null, gestora));
        Assert.Equal(gestora, await ResolveAsync(tenant, "approval", null));

        await app.InTenantAsync(tenant, async services =>
        {
            var db = services.GetRequiredService<OrganizeTestContext>();
            var membership = await db.Memberships.SingleAsync(candidate => candidate.UserId == gestora, Ct);
            db.Memberships.Remove(membership);
            db.Memberships.Add(Membership.Create(tenant, gestora, Role.Agent));
            return await db.SaveChangesAsync(Ct);
        });
        Assert.Null(await ResolveAsync(tenant, "approval", null));
    }

    [Fact]
    public async Task Handoff_notices_the_new_person_and_the_one_who_lost_it_but_not_whoever_did_it()
    {
        var (ana, bia, caio) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        const string Target = "app/quote/1";

        // A regra mandou para Ana: só Ana é avisada.
        var notifier = new RecordingNotifier();
        await new AssignmentNotices(notifier).NotifyAsync(new AssignmentHandoff(Target, null, ana, null, "assigned", "taken"), Ct);
        Assert.Equal(["notify assigned " + ana], notifier.Calls);

        // Ana repassa para Bia: sai o aviso não lido de Ana, Bia é avisada; Ana fez, então o notificador a tira do "saiu de você".
        notifier = new RecordingNotifier();
        await new AssignmentNotices(notifier).NotifyAsync(new AssignmentHandoff(Target, ana, bia, ana, "assigned", "taken"), Ct);
        Assert.Equal(["withdraw assigned " + ana, "notify taken " + ana + " by " + ana, "notify assigned " + bia + " by " + ana], notifier.Calls);

        // Caio pega de Bia: Bia perde e é avisada; Caio não se avisa (é quem fez).
        notifier = new RecordingNotifier();
        await new AssignmentNotices(notifier).NotifyAsync(new AssignmentHandoff(Target, bia, caio, caio, "assigned", "taken"), Ct);
        Assert.Equal(["withdraw assigned " + bia, "notify taken " + bia + " by " + caio, "notify assigned " + caio + " by " + caio], notifier.Calls);

        // Sem troca, nada.
        notifier = new RecordingNotifier();
        await new AssignmentNotices(notifier).NotifyAsync(new AssignmentHandoff(Target, caio, caio, caio, "assigned", "taken"), Ct);
        Assert.Empty(notifier.Calls);
    }

    private Task<Guid?> ResolveAsync(Guid tenant, string entryPoint, string? scope) =>
        app.InTenantAsync(tenant, services => services.GetRequiredService<AssignmentRouter>().ResolveAsync(entryPoint, scope, Ct));

    private async Task<T> SendAsync<T>(HttpMethod method, string path, Guid user, Guid tenant, string permissions, object? body = null)
    {
        var response = await SendAsync(method, path, user, tenant, permissions, body);
        return (await response.Content.ReadFromJsonAsync<T>(Json, Ct))!;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, Guid user, Guid tenant, string permissions, object? body, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var content = body is null ? null : JsonContent.Create(body, body.GetType(), options: Json);
        var response = await app.Client.SendAsync(OrganizeApp.As(method, path, user, tenant, permissions, content), Ct);
        Assert.True(response.StatusCode == expected, $"{method} {path}: {(int)response.StatusCode} {await response.Content.ReadAsStringAsync(Ct)}");
        return response;
    }

    /// <summary>Anota as chamadas, sem o filtro de quem fez (que é do notificador de verdade).</summary>
    private sealed class RecordingNotifier : INotifier
    {
        public List<string> Calls { get; } = [];

        public Task<IReadOnlyList<Notification>> NotifyAsync(NotificationRequest request, CancellationToken cancellationToken)
        {
            Calls.Add($"notify {request.Kind} {string.Join(",", request.Recipients)}{(request.ActorId is { } actor ? " by " + actor : "")}");
            return Task.FromResult<IReadOnlyList<Notification>>([]);
        }

        public Task WithdrawAsync(string target, IReadOnlyCollection<Guid>? recipients, IReadOnlyCollection<string>? kinds, CancellationToken cancellationToken)
        {
            Calls.Add($"withdraw {string.Join(",", kinds ?? [])} {string.Join(",", recipients ?? [])}");
            return Task.CompletedTask;
        }

        public Task MarkTargetReadAsync(Guid recipientId, string target, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task RemoveForTargetAsync(string target, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
