using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Foundation.Application;
using Foundation.Files;
using Foundation.Notifications;
using Foundation.Storage;

namespace Foundation.Notes.Tests;

/// <summary>As notas de ponta a ponta: escrever num alvo, menções e o recibo delas, quem pode o quê e os arquivos.</summary>
public sealed class NotesTests(NotesApp app) : IClassFixture<NotesApp>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj\n<<>>\nendobj\n%%EOF");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Task(string id) => $"tasks/task/{id}";

    [Fact]
    public void A_new_note_says_it_is_new_and_an_edit_only_that_it_changed()
    {
        var author = Guid.NewGuid();
        var note = Note.Create("tasks/task/1", "Piso trocado", author);
        var created = Assert.Single(note.DomainEvents.OfType<NoteCreated>());
        Assert.Equal((note.Id, "tasks/task/1", (Guid?)author), (created.NoteId, created.Target, created.AuthorId));

        note.ClearDomainEvents();
        Assert.True(note.Edit("Piso e rodapé trocados", author, DateTimeOffset.UtcNow).IsSuccess);
        Assert.Empty(note.DomainEvents.OfType<NoteCreated>());
        Assert.Single(note.DomainEvents.OfType<NoteChanged>());
    }

    [Fact]
    public async Task A_mention_notifies_the_person_with_the_note_and_the_author_follows_the_receipt()
    {
        var (tenant, people) = await app.NewCompanyAsync("Ana", "Bia");
        var (ana, bia) = (people[0], people[1]);
        var target = Task(Guid.NewGuid().ToString("N"));

        var note = await WriteAsync(ana, tenant, target, $"Combinado o piso, {Mentions.Token(bia)} confere a medida?");
        Assert.Equal([("Bia")], note.Mentioned.Select(person => person.Name));
        // O aviso sai por outra transação: a resposta pode chegar antes ou depois dele.
        Assert.Contains(Assert.Single(note.Receipts!).Status, new[] { MentionReceiptStatus.Pending, MentionReceiptStatus.Notified });

        var notice = await EventuallyAsync(async () =>
        {
            var list = await GetAsync<NotificationPage>(bia, tenant, "/notifications");
            return list.Items.SingleOrDefault();
        });
        Assert.Equal(NoteNames.MentionKind, notice.Kind);
        Assert.Equal(NoteNames.MentionTopic, notice.Topic);
        Assert.Equal($"Ana mencionou você em a tarefa {target[11..]}", notice.Title);
        Assert.Equal("Combinado o piso, @Bia confere a medida?", notice.Body);
        Assert.Equal($"/tasks/{target[11..]}?note={note.Id:D}", notice.Path);

        // Bia vê a nota marcada; ao abrir as notas do alvo, o aviso fica lido e Ana vê o recibo.
        var forBia = await ListAsync(bia, tenant, target);
        Assert.True(Assert.Single(forBia.Items).MentionsYouUnread);
        await SendAsync(HttpMethod.Post, "/notes/read", bia, tenant, new { target }, HttpStatusCode.NoContent);

        var forAna = await ListAsync(ana, tenant, target);
        Assert.Equal(MentionReceiptStatus.Read, Assert.Single(Assert.Single(forAna.Items).Receipts!).Status);
        Assert.False(Assert.Single((await ListAsync(bia, tenant, target)).Items).MentionsYouUnread);
    }

    [Fact]
    public async Task Only_team_members_can_be_mentioned_and_removing_the_mention_withdraws_the_notice()
    {
        var (tenant, people) = await app.NewCompanyAsync("Ana", "Bia");
        var (_, outsiders) = await app.NewCompanyAsync("Caio");
        var (ana, bia) = (people[0], people[1]);
        var target = Task(Guid.NewGuid().ToString("N"));

        await SendAsync(HttpMethod.Post, "/notes", ana, tenant, new { target, body = $"oi {Mentions.Token(outsiders[0])}" }, HttpStatusCode.BadRequest);

        var note = await WriteAsync(ana, tenant, target, $"oi {Mentions.Token(bia)}");
        await EventuallyAsync(() => app.QueryAsync(db => db.Notifications.IgnoreQueryFilters([QueryFilters.Tenant]).AnyAsync(n => n.RecipientId == bia, Ct)));

        await SendAsync(HttpMethod.Put, $"/notes/{note.Id}", ana, tenant, new { body = "oi, deixa" }, HttpStatusCode.OK);
        await EventuallyAsync(() => app.QueryAsync(async db => !await db.Notifications.IgnoreQueryFilters([QueryFilters.Tenant]).AnyAsync(n => n.RecipientId == bia, Ct)));
    }

    [Fact]
    public async Task The_app_decides_who_reads_and_writes_and_only_the_author_changes_a_note()
    {
        var (tenant, people) = await app.NewCompanyAsync("Ana", "Bia");
        var (ana, bia) = (people[0], people[1]);
        var target = Task(Guid.NewGuid().ToString("N"));

        await SendAsync(HttpMethod.Post, "/notes", ana, tenant, new { target = Task("x-readonly"), body = "a" }, HttpStatusCode.Forbidden);
        await SendAsync(HttpMethod.Post, "/notes", ana, tenant, new { target = Task("x-hidden"), body = "a" }, HttpStatusCode.NotFound);
        await SendAsync(HttpMethod.Get, $"/notes?target={Uri.EscapeDataString(Task("x-hidden"))}", ana, tenant, null, HttpStatusCode.NotFound);
        Assert.False((await ListAsync(ana, tenant, Task("x-readonly"))).CanWrite);

        var first = await WriteAsync(ana, tenant, target, "primeira");
        var second = await WriteAsync(ana, tenant, target, "segunda");
        await SendAsync(HttpMethod.Put, $"/notes/{first.Id}", bia, tenant, new { body = "mudei" }, HttpStatusCode.Forbidden);
        await SendAsync(HttpMethod.Delete, $"/notes/{first.Id}", bia, tenant, null, HttpStatusCode.Forbidden);

        // Qualquer um que lê fixa: a fixada vem primeiro, depois da mais nova para a mais antiga.
        await SendAsync(HttpMethod.Put, $"/notes/{first.Id}/pin", bia, tenant, new { pinned = true }, HttpStatusCode.OK);
        var list = await ListAsync(bia, tenant, target);
        Assert.Equal([first.Id, second.Id], list.Items.Select(note => note.Id));
        Assert.True(list.Items[0].Pinned);
        Assert.All(list.Items, note => Assert.False(note.CanEdit));

        await SendAsync(HttpMethod.Delete, $"/notes/{second.Id}", ana, tenant, null, HttpStatusCode.NoContent);
        Assert.Equal([first.Id], (await ListAsync(ana, tenant, target)).Items.Select(note => note.Id));

        // Restaura quem escreve no alvo, não só quem escreveu a nota; a que está valendo e a de outra empresa não existem ali.
        var (elsewhere, strangers) = await app.NewCompanyAsync("Caio");
        await SendAsync(HttpMethod.Post, $"/notes/{second.Id}/restore", strangers[0], elsewhere, null, HttpStatusCode.NotFound);
        await SendAsync(HttpMethod.Post, $"/notes/{first.Id}/restore", bia, tenant, null, HttpStatusCode.NotFound);
        await SendAsync(HttpMethod.Post, $"/notes/{second.Id}/restore", bia, tenant, null, HttpStatusCode.NoContent);
        Assert.Equal([first.Id, second.Id], (await ListAsync(ana, tenant, target)).Items.Select(note => note.Id));
    }

    [Fact]
    public async Task Files_go_up_before_the_note_are_checked_when_it_is_saved_and_leave_with_it()
    {
        var (tenant, people) = await app.NewCompanyAsync("Ana");
        var ana = people[0];
        var target = Task(Guid.NewGuid().ToString("N"));

        var upload = await SendAsync<FileUploadResponse>(HttpMethod.Post, "/notes/uploads", ana, tenant, new { target, fileName = "planta.pdf", contentType = "application/pdf", size = Pdf.Length });
        var key = await app.QueryAsync(db => db.StoredFiles.IgnoreQueryFilters([QueryFilters.Tenant]).Where(file => file.Id == upload.FileId).Select(file => file.Key).SingleAsync(Ct));
        using (var stream = new MemoryStream(Pdf))
        {
            await app.Storage.PutAsync(BlobKey.From(key), stream, new BlobWriteOptions("application/pdf"), Ct);
        }

        // Só o arquivo, sem texto: um print basta.
        var note = await SendAsync<NoteResponse>(HttpMethod.Post, "/notes", ana, tenant, new { target, body = "", fileIds = new[] { upload.FileId } });
        var file = Assert.Single(note.Files);
        Assert.Equal(("planta.pdf", true), (file.FileName, file.Inline));

        using (var download = await app.Client.SendAsync(NotesApp.As(HttpMethod.Get, $"/notes/{note.Id}/files/{file.Id}?inline=true", ana, tenant), Ct))
        {
            Assert.Equal(HttpStatusCode.Redirect, download.StatusCode);
        }

        // O mesmo arquivo não vai em duas notas.
        await SendAsync(HttpMethod.Post, "/notes", ana, tenant, new { target, body = "de novo", fileIds = new[] { upload.FileId } }, HttpStatusCode.BadRequest);

        // A nota excluída leva o arquivo com ela, sem apagá-lo, e volta com ele.
        await SendAsync(HttpMethod.Delete, $"/notes/{note.Id}", ana, tenant, null, HttpStatusCode.NoContent);
        Assert.Empty((await ListAsync(ana, tenant, target)).Items);
        await SendAsync(HttpMethod.Get, $"/notes/{note.Id}/files/{file.Id}", ana, tenant, null, HttpStatusCode.NotFound);
        await SendAsync(HttpMethod.Post, $"/notes/{note.Id}/restore", ana, tenant, null, HttpStatusCode.NoContent);
        Assert.Equal([file.Id], Assert.Single((await ListAsync(ana, tenant, target)).Items).Files.Select(kept => kept.Id));

        // Tirar o arquivo da nota apaga o arquivo (e, pela outbox, os bytes).
        await SendAsync(HttpMethod.Put, $"/notes/{note.Id}", ana, tenant, new { body = "sem arquivo agora", fileIds = Array.Empty<Guid>() }, HttpStatusCode.OK);
        Assert.False(await app.QueryAsync(db => db.StoredFiles.IgnoreQueryFilters([QueryFilters.Tenant]).AnyAsync(stored => stored.Id == upload.FileId, Ct)));
        await EventuallyAsync(() => System.Threading.Tasks.Task.FromResult(!app.Storage.Keys.Contains(key)));
    }

    [Fact]
    public async Task The_mentionable_people_are_the_active_members_by_name()
    {
        var (tenant, people) = await app.NewCompanyAsync("Bia", "Ana");

        var mentionable = await GetAsync<List<MentionablePersonResponse>>(people[0], tenant, "/notes/mentionable");

        Assert.Equal(["Ana", "Bia"], mentionable.Select(person => person.Name));
    }

    private Task<NoteResponse> WriteAsync(Guid user, Guid tenant, string target, string body) =>
        SendAsync<NoteResponse>(HttpMethod.Post, "/notes", user, tenant, new { target, body });

    private Task<NotesResponse> ListAsync(Guid user, Guid tenant, string target) =>
        GetAsync<NotesResponse>(user, tenant, $"/notes?target={Uri.EscapeDataString(target)}");

    private async Task<T> GetAsync<T>(Guid user, Guid tenant, string path)
    {
        using var response = await app.Client.SendAsync(NotesApp.As(HttpMethod.Get, path, user, tenant), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<T>(Json, Ct))!;
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, Guid user, Guid tenant, object body)
    {
        using var response = await app.Client.SendAsync(NotesApp.As(method, path, user, tenant, JsonContent.Create(body)), Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Json, Ct))!;
    }

    private async Task SendAsync(HttpMethod method, string path, Guid user, Guid tenant, object? body, HttpStatusCode expected)
    {
        using var response = await app.Client.SendAsync(NotesApp.As(method, path, user, tenant, body is null ? null : JsonContent.Create(body)), Ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync(Ct)}");
    }

    private static async Task<T> EventuallyAsync<T>(Func<Task<T?>> probe)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            var value = await probe();
            if (value is not null && (value is not bool flag || flag))
            {
                return value;
            }

            await System.Threading.Tasks.Task.Delay(100, Ct);
        }

        throw new TimeoutException("A outbox não entregou a tempo.");
    }

    private sealed record NotificationPage(List<NotificationResponse> Items, string? NextCursor);
}
