using System.Net;
using Foundation.Notes;
using Foundation.Notifications;

namespace TemplateApp.Api.IntegrationTests;

/// <summary>
/// O tempo real e os avisos que todo app recebe da plataforma: o stream das telas abertas e o sino, a
/// central e as preferências de quem está logado.
/// </summary>
public class RealtimeAndNotificationsTests(ApiFactory factory)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task The_stream_opens_for_the_signed_in_person_and_says_hello()
    {
        using var browser = factory.CreateBrowser();
        var me = await browser.RegisterAsync();
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        lifetime.CancelAfter(TimeSpan.FromSeconds(10));

        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/stream?since={me.StreamSeq}");
        using var response = await browser.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, lifetime.Token);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/event-stream", response.Content.Headers.ContentType?.MediaType);
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(lifetime.Token));
        string? line;
        do
        {
            line = await reader.ReadLineAsync(lifetime.Token);
        }
        while (line is not null && line != "event: hello");
        Assert.Equal("event: hello", line);
    }

    [Fact]
    public async Task Without_a_session_the_stream_and_the_notifications_answer_401()
    {
        using var browser = factory.CreateBrowser();

        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/v1/stream", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await browser.GetAsync("/api/v1/notifications/summary", Ct)).StatusCode);
    }

    [Fact]
    public async Task A_new_person_starts_with_an_empty_bell_and_the_app_topics_in_the_preferences()
    {
        using var browser = factory.CreateBrowser();
        await browser.RegisterAsync();

        var summary = await (await browser.GetAsync("/api/v1/notifications/summary", Ct)).ReadAsync<NotificationSummaryResponse>();
        var preferences = await (await browser.GetAsync("/api/v1/notifications/preferences", Ct))
            .ReadAsync<NotificationPreferencesResponse>();

        Assert.Equal(0, summary.Unread);
        // Os do app e a menção das notas (registrada pela plataforma).
        Assert.Equal(
            Application.Notifications.AppNotificationKinds.All.Select(kind => kind.Topic).Append(NoteNames.MentionTopic).Distinct().Order(),
            preferences.Topics.Select(topic => topic.Topic).Order());
    }
}
