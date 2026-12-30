using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using Foundation.Notifications.AspNetCore;

namespace Foundation.Notifications.Tests;

/// <summary>Os avisos de ponta a ponta: quem recebe, motivos somados, central, preferências, e-mail e stream.</summary>
public sealed class NotificationsTests(NotificationsApp app) : IClassFixture<NotificationsApp>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Task(string id) => $"tasks/task/{id}";

    [Fact]
    public async Task Who_did_it_and_who_left_the_company_are_never_notified()
    {
        var (tenant, people) = await app.NewCompanyAsync(2);
        var (_, outsiders) = await app.NewCompanyAsync(1);

        var touched = await app.NotifyAsync(tenant, new NotificationRequest(
            TestKinds.Assigned.Name, Task("1"), [people[0], people[1], outsiders[0]], ActorId: people[0]));

        Assert.Equal([people[1]], touched.Select(notification => notification.RecipientId));
        Assert.Empty(await app.NotificationsOfAsync(people[0]));
        Assert.Empty(await app.NotificationsOfAsync(outsiders[0]));
    }

    [Fact]
    public async Task An_identity_that_is_not_a_person_is_never_notified()
    {
        var (tenant, people) = await app.NewCompanyAsync(2);
        var brain = await app.NewServiceMemberAsync(tenant);

        var touched = await app.NotifyAsync(tenant, new NotificationRequest(
            TestKinds.Assigned.Name, Task("service"), [people[1], brain], ActorId: people[0]));

        Assert.Equal([people[1]], touched.Select(notification => notification.RecipientId));
        Assert.Empty(await app.NotificationsOfAsync(brain));
    }

    [Fact]
    public async Task Reasons_about_the_same_target_add_up_in_one_notice_of_the_strongest_kind_keeping_the_email()
    {
        var (tenant, people) = await app.NewCompanyAsync(3, "Ana", "Bia", "Caio");
        var (ana, bia, caio) = (people[0], people[1], people[2]);

        await app.NotifyAsync(tenant, new NotificationRequest(TestKinds.Completed.Name, Task("2"), [bia], ana));
        await app.NotifyAsync(tenant, new NotificationRequest(TestKinds.Assigned.Name, Task("2"), [bia], caio, Anchor: "comment/9"));
        await app.NotifyAsync(tenant, new NotificationRequest(TestKinds.Commented.Name, Task("2"), [bia], ana));

        var notice = Assert.Single(await app.NotificationsOfAsync(bia));
        Assert.Equal((TestKinds.Assigned.Name, caio, 3, "comment/9"), (notice.Kind, notice.ActorId, notice.Count, notice.Anchor));
        Assert.NotNull(notice.EmailDueAt);

        // Lido, o próximo motivo nasce num aviso novo.
        await app.InScopeAsync(tenant, async services =>
        {
            await services.GetRequiredService<INotifier>().MarkTargetReadAsync(bia, Task("2"), Ct);
            await services.GetRequiredService<NotificationsTestContext>().SaveChangesAsync(Ct);
        });
        await app.NotifyAsync(tenant, new NotificationRequest(TestKinds.Commented.Name, Task("2"), [bia], ana));

        var all = await app.NotificationsOfAsync(bia);
        Assert.Equal(2, all.Count);
        Assert.Null(all[0].EmailDueAt);
        Assert.NotNull(all[0].ReadAt);
        Assert.Equal((TestKinds.Commented.Name, 1), (all[1].Kind, all[1].Count));
    }

    [Fact]
    public async Task Withdrawing_removes_only_the_unread_notices_of_the_target()
    {
        var (tenant, people) = await app.NewCompanyAsync(3);
        await app.NotifyAsync(tenant, new NotificationRequest(TestKinds.Assigned.Name, Task("3"), [people[1], people[2]], people[0]));

        await app.InScopeAsync(tenant, async services =>
        {
            await services.GetRequiredService<INotifier>().WithdrawAsync(Task("3"), [people[1]], [TestKinds.Assigned.Name], Ct);
            await services.GetRequiredService<NotificationsTestContext>().SaveChangesAsync(Ct);
        });

        Assert.Empty(await app.NotificationsOfAsync(people[1]));
        Assert.Single(await app.NotificationsOfAsync(people[2]));
    }

    [Fact]
    public async Task A_notice_right_after_withdrawing_one_on_the_same_target_is_a_new_one_not_the_removed_one()
    {
        var (tenant, people) = await app.NewCompanyAsync(2);
        await app.NotifyAsync(tenant, new NotificationRequest(TestKinds.Assigned.Name, Task("4"), [people[1]], people[0]));

        // Como num repasse: sai o "chegou para você" e entra outro aviso, na mesma gravação.
        await app.InScopeAsync(tenant, async services =>
        {
            var notifier = services.GetRequiredService<INotifier>();
            await notifier.WithdrawAsync(Task("4"), [people[1]], [TestKinds.Assigned.Name], Ct);
            await notifier.NotifyAsync(new NotificationRequest(TestKinds.Commented.Name, Task("4"), [people[1]], people[0]), Ct);
            await services.GetRequiredService<NotificationsTestContext>().SaveChangesAsync(Ct);
        });

        var notice = Assert.Single(await app.NotificationsOfAsync(people[1]));
        Assert.Equal((TestKinds.Commented.Name, 1), (notice.Kind, notice.Count));
    }

    [Fact]
    public async Task The_center_lists_written_notices_pages_them_and_reads_archives_and_restores_only_the_persons_own()
    {
        var (tenant, people) = await app.NewCompanyAsync(2, "Ana", "Bia");
        var (ana, bia) = (people[0], people[1]);
        await app.NotifyAsync(tenant, new NotificationRequest(TestKinds.Assigned.Name, "tasks/task/gone", [bia], ana));
        for (var i = 0; i < 3; i++)
        {
            await app.NotifyAsync(tenant, new NotificationRequest(TestKinds.Assigned.Name, Task($"list-{i}"), [bia], ana));
        }

        var first = await GetAsync<NotificationPageResponse>("/notifications?limit=2", bia, tenant);
        Assert.Equal(2, first.Items.Count);
        Assert.Equal("Ana: task.assigned em tasks/task/list-2 (1)", first.Items[0].Title);
        Assert.Equal(("/tasks/task/list-2", "assignment", "Ana"), (first.Items[0].Path, first.Items[0].Topic, first.Items[0].Actor!.Name));
        var second = await GetAsync<NotificationPageResponse>($"/notifications?limit=2&cursor={first.NextCursor}", bia, tenant);

        // O aviso que o app não sabe mais escrever (o alvo sumiu) sai da lista.
        Assert.Equal(["tasks/task/list-0"], second.Items.Select(item => item.Target));

        var target = first.Items[0].Id;
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Post, $"/notifications/{target}/read", ana, tenant)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"/notifications/{target}/archive", bia, tenant)).StatusCode);
        Assert.DoesNotContain(target, (await GetAsync<NotificationPageResponse>("/notifications", bia, tenant)).Items.Select(item => item.Id));
        Assert.Contains(target, (await GetAsync<NotificationPageResponse>("/notifications?archived=true", bia, tenant)).Items.Select(item => item.Id));
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"/notifications/{target}/restore", bia, tenant)).StatusCode);

        var summary = await GetAsync<NotificationSummaryResponse>("/notifications/summary", bia, tenant);
        Assert.Equal((3, 3, 3), (summary.Unread, summary.Unseen, summary.UnreadByTopic["assignment"]));
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, "/notifications/read", bia, tenant, JsonContent.Create(new MarkAllNotificationsRead(Topic: "assignment")))).StatusCode);
        Assert.Equal(0, (await GetAsync<NotificationSummaryResponse>("/notifications/summary", bia, tenant)).Unread);
    }

    [Fact]
    public async Task Preferences_start_from_the_kinds_and_turning_email_off_stops_the_email_of_that_topic()
    {
        var (tenant, people) = await app.NewCompanyAsync(2);
        var (ana, bia) = (people[0], people[1]);

        var preferences = await GetAsync<NotificationPreferencesResponse>("/notifications/preferences", bia, tenant);
        var assignment = preferences.Topics.Single(topic => topic.Topic == "assignment");
        Assert.True(assignment.Channels[NotificationChannels.Email]);

        var update = new UpdateNotificationPreferences([new NotificationTopicPreference("assignment", new Dictionary<string, bool> { [NotificationChannels.Email] = false })]);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Put, "/notifications/preferences", bia, tenant, JsonContent.Create(update))).StatusCode);
        var unknown = new UpdateNotificationPreferences([new NotificationTopicPreference("nope", new Dictionary<string, bool> { [NotificationChannels.Email] = false })]);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Put, "/notifications/preferences", bia, tenant, JsonContent.Create(unknown))).StatusCode);

        await app.NotifyAsync(tenant, new NotificationRequest(TestKinds.Assigned.Name, Task("pref"), [bia], ana));
        Assert.Null(Assert.Single(await app.NotificationsOfAsync(bia)).EmailDueAt);
    }

    [Fact]
    public async Task Unread_notices_become_one_email_per_person_and_are_not_sent_twice()
    {
        var (tenant, people) = await app.NewCompanyAsync(2, "Ana", "Bia");
        var (ana, bia) = (people[0], people[1]);
        await app.NotifyAsync(tenant, new NotificationRequest(TestKinds.Assigned.Name, Task("mail-1"), [bia], ana));
        await app.NotifyAsync(tenant, new NotificationRequest(TestKinds.Commented.Name, Task("mail-2"), [bia], ana, Anchor: "Olha isso"));

        await using (var scope = app.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NotificationsTestContext>();
            await db.Database.ExecuteSqlAsync($"UPDATE notifications SET email_due_at = now() - interval '1 minute' WHERE recipient_id = {bia}", Ct);
        }

        var sweep = app.Services.GetRequiredService<NotificationEmailSweep<NotificationsTestContext>>();
        await sweep.RunAsync(Ct);
        await sweep.RunAsync(Ct);

        var email = Assert.Single(app.Emails.Sent, sent => sent.Subject == "Você tem 2 avisos sem ler");
        Assert.Contains("https://app.exemplo.test/tasks/task/mail-1", email.Text, StringComparison.Ordinal);
        Assert.Contains("Olha isso", email.Text, StringComparison.Ordinal);
        Assert.All(await app.NotificationsOfAsync(bia), notification => Assert.NotNull(notification.EmailedAt));
    }

    [Fact]
    public async Task The_new_notice_reaches_the_recipient_and_its_receipt_reaches_who_mentioned()
    {
        var (tenant, people) = await app.NewCompanyAsync(2);
        var (ana, bia) = (people[0], people[1]);
        await app.NotifyAsync(tenant, new NotificationRequest(TestKinds.Mentioned.Name, Task("live"), [bia], ana));
        var notice = Assert.Single(await app.NotificationsOfAsync(bia));
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Post, $"/notifications/{notice.Id}/read", bia, tenant)).StatusCode);

        var deadline = DateTimeOffset.UtcNow.AddSeconds(15);
        List<(string Type, Guid? Recipient)> events;
        do
        {
            await System.Threading.Tasks.Task.Delay(100, Ct);
            await using var scope = app.Services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<NotificationsTestContext>();
            events = [.. (await db.Database
                    .SqlQuery<StreamRow>($"SELECT type AS \"Type\", recipient_id AS \"Recipient\" FROM stream_events WHERE tenant_id = {tenant} ORDER BY seq")
                    .ToListAsync(Ct))
                .Select(row => (row.Type, row.Recipient))];
        }
        while (events.Count < 4 && DateTimeOffset.UtcNow < deadline);

        Assert.Contains((NotificationRealtimeEvents.Created, (Guid?)bia), events);
        Assert.Contains((NotificationRealtimeEvents.Changed, (Guid?)bia), events);
        Assert.Contains((NotificationRealtimeEvents.ReceiptsChanged, (Guid?)ana), events);
        Assert.DoesNotContain(events, row => row.Recipient is null);
    }

    public sealed record StreamRow(string Type, Guid? Recipient);

    [Fact]
    public async Task An_agent_reads_in_the_mcp_the_same_unread_count_the_bell_shows_and_only_the_persons_own()
    {
        var (tenant, people) = await app.NewCompanyAsync(2, "Ana", "Bia");
        var (ana, bia) = (people[0], people[1]);
        await app.NotifyAsync(tenant, new NotificationRequest(TestKinds.Assigned.Name, Task("mcp-1"), [bia], ana));
        await app.NotifyAsync(tenant, new NotificationRequest(TestKinds.Commented.Name, Task("mcp-2"), [bia], ana, Anchor: "Olha isso"));

        var mine = await SummaryByMcpAsync(bia, tenant);
        Assert.Equal((2, 2), (mine.GetProperty("unread").GetInt32(), mine.GetProperty("unseen").GetInt32()));
        Assert.Equal(1, mine.GetProperty("unreadByTopic").GetProperty("assignment").GetInt32());

        // Quem avisou não tem nada a ler: o resumo é sempre o de quem pede.
        Assert.Equal(0, (await SummaryByMcpAsync(ana, tenant)).GetProperty("unread").GetInt32());
    }

    private async Task<JsonElement> SummaryByMcpAsync(Guid user, Guid tenant)
    {
        var transport = new HttpClientTransport(
            new HttpClientTransportOptions
            {
                Endpoint = new Uri("http://localhost/mcp"),
                TransportMode = HttpTransportMode.StreamableHttp,
                AdditionalHeaders = new Dictionary<string, string> { ["X-User"] = user.ToString(), ["X-Tenant"] = tenant.ToString() },
            },
            app.Client,
            ownsHttpClient: true);
        await using var client = await McpClient.CreateAsync(transport, cancellationToken: Ct);
        var tool = (await client.ListToolsAsync(cancellationToken: Ct)).Single(tool => tool.Name == "notifications_summary");
        Assert.True(tool.ProtocolTool.Annotations!.ReadOnlyHint);
        var result = await client.CallToolAsync("notifications_summary", cancellationToken: Ct);
        Assert.NotEqual(true, result.IsError);
        return result.StructuredContent!.Value;
    }

    private async Task<T> GetAsync<T>(string path, Guid user, Guid tenant)
    {
        using var response = await SendAsync(HttpMethod.Get, path, user, tenant);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>(Json, Ct))!;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, Guid user, Guid tenant, HttpContent? content = null)
    {
        using var request = NotificationsApp.As(method, path, user, tenant, content);
        return await app.Client.SendAsync(request, Ct);
    }
}
