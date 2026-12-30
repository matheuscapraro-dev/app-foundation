using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Foundation.Application;
using Foundation.Domain;
using Foundation.Storage;

namespace Foundation.Files.Tests;

/// <summary>O ciclo de um arquivo enviado pela tela: reservar, enviar, conferir, baixar e a limpeza.</summary>
public sealed class FilesTests(FilesApp app) : IClassFixture<FilesApp>
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.7\n1 0 obj\n<<>>\nendobj\n%%EOF");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_pdf_sent_to_the_signed_link_is_checked_by_its_bytes_and_becomes_available()
    {
        var (tenant, ana) = await app.NewCompanyAsync();

        var reserved = await ReserveAsync(tenant, ana, "Proposta Comercial (v2).pdf", "application/pdf", Pdf.Length);
        Assert.Equal("PUT", reserved.Upload.Method);
        var key = await KeyOfAsync(tenant, reserved.FileId);
        Assert.StartsWith($"{tenant:N}/task-attachment/proposta-comercial-v2-", key, StringComparison.Ordinal);

        await PutAsync(key, Pdf);
        var completed = await CompleteAsync(tenant, ana, reserved.FileId);

        Assert.True(completed.IsSuccess);
        Assert.Equal(
            (StoredFileStatus.Available, (long)Pdf.Length, "application/pdf", "Proposta Comercial (v2).pdf"),
            (completed.Value.Status, completed.Value.Size, completed.Value.ContentType, completed.Value.FileName));
        Assert.NotNull(completed.Value.Sha256);
    }

    [Fact]
    public async Task A_program_renamed_to_pdf_is_refused_and_its_bytes_leave_the_storage()
    {
        var (tenant, ana) = await app.NewCompanyAsync();
        var reserved = await ReserveAsync(tenant, ana, "contrato.pdf", "application/pdf", 4);
        var key = await KeyOfAsync(tenant, reserved.FileId);
        await PutAsync(key, "MZ\u0090\0"u8.ToArray());

        var completed = await CompleteAsync(tenant, ana, reserved.FileId);

        Assert.Equal(ErrorType.Validation, completed.Error.Type);
        Assert.DoesNotContain(key, app.Storage.Keys);
        Assert.Equal(StoredFileStatus.Rejected, await StatusOfAsync(tenant, reserved.FileId));
    }

    [Fact]
    public async Task Only_who_sent_it_completes_the_upload()
    {
        var (tenant, ana) = await app.NewCompanyAsync();
        var reserved = await ReserveAsync(tenant, ana, "a.pdf", "application/pdf", Pdf.Length);
        await PutAsync(await KeyOfAsync(tenant, reserved.FileId), Pdf);

        var completed = await CompleteAsync(tenant, Guid.NewGuid(), reserved.FileId);

        Assert.Equal(FileErrors.NotFound, completed.Error);
    }

    [Fact]
    public async Task Type_size_and_the_company_quota_are_checked_before_the_link()
    {
        var (tenant, ana) = await app.NewCompanyAsync();

        var exe = await TryReserveAsync(tenant, ana, "setup.exe", "application/octet-stream", 10);
        var huge = await TryReserveAsync(tenant, ana, "a.pdf", "application/pdf", 2 * 1024 * 1024);
        Assert.Equal(ErrorType.Validation, exe.Error.Type);
        Assert.Equal(ErrorType.Validation, huge.Error.Type);

        // A cota (3 MB na prova) conta também o que está a caminho.
        for (var i = 0; i < 2; i++)
        {
            Assert.True((await TryReserveAsync(tenant, ana, "a.pdf", "application/pdf", 1024 * 1024)).IsSuccess);
        }

        Assert.Equal(FileErrors.QuotaExceeded, (await TryReserveAsync(tenant, ana, "a.pdf", "application/pdf", 1024 * 1024)).Error);
    }

    [Fact]
    public async Task The_janitor_removes_abandoned_and_unused_uploads_and_keeps_what_is_used()
    {
        var (tenant, ana) = await app.NewCompanyAsync();
        var abandoned = await ReserveAsync(tenant, ana, "nunca.pdf", "application/pdf", Pdf.Length);
        var unused = await UploadAsync(tenant, ana, "solto.pdf");
        var used = await UploadAsync(tenant, ana, "usado.pdf");
        await app.InScopeAsync(tenant, ana, async services =>
        {
            var db = services.GetRequiredService<FilesTestContext>();
            db.Attachments.Add(new Attachment { FileId = used });
            return await db.SaveChangesAsync(Ct);
        });

        app.Clock.Advance(TimeSpan.FromDays(2));
        await using (var scope = app.Services.CreateAsyncScope())
        {
            await scope.ServiceProvider.GetRequiredService<FileJanitor<FilesTestContext>>().RunAsync(Ct);
        }

        Assert.Null(await StatusOfAsync(tenant, abandoned.FileId));
        Assert.Null(await StatusOfAsync(tenant, unused));
        Assert.Equal(StoredFileStatus.Available, await StatusOfAsync(tenant, used));
    }

    [Fact]
    public void The_same_purpose_with_different_rules_is_a_configuration_error()
    {
        var services = new ServiceCollection();
        services.AddFilePolicy(TestPolicies.Attachment);
        services.AddFilePolicy(TestPolicies.Attachment with { MaxBytes = 1 });
        services.AddSingleton<IFilePolicies>(provider => new FilePolicyRegistry(provider.GetServices<FilePolicy>()));

        using var provider = services.BuildServiceProvider();
        Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<IFilePolicies>());
    }

    private async Task<Guid> UploadAsync(Guid tenant, Guid person, string name)
    {
        var reserved = await ReserveAsync(tenant, person, name, "application/pdf", Pdf.Length);
        await PutAsync(await KeyOfAsync(tenant, reserved.FileId), Pdf);
        Assert.True((await CompleteAsync(tenant, person, reserved.FileId)).IsSuccess);
        return reserved.FileId;
    }

    private async Task<FileUploadResponse> ReserveAsync(Guid tenant, Guid person, string name, string type, long size)
    {
        var reserved = await TryReserveAsync(tenant, person, name, type, size);
        Assert.True(reserved.IsSuccess, reserved.IsFailure ? reserved.Error.Message : null);
        return reserved.Value;
    }

    private Task<Result<FileUploadResponse>> TryReserveAsync(Guid tenant, Guid person, string name, string type, long size) =>
        app.InScopeAsync(tenant, person, async services =>
        {
            var result = await services.GetRequiredService<FileUploads>().ReserveAsync(TestPolicies.Attachment, null, name, type, size, Ct);
            await services.GetRequiredService<FilesTestContext>().SaveChangesAsync(Ct);
            return result;
        });

    private Task<Result<StoredFile>> CompleteAsync(Guid tenant, Guid person, Guid fileId) =>
        app.InScopeAsync(tenant, person, async services =>
        {
            var result = await services.GetRequiredService<FileUploads>().CompleteAsync(TestPolicies.Attachment, fileId, Ct);
            await services.GetRequiredService<FilesTestContext>().SaveChangesAsync(Ct);
            return result;
        });

    private Task<string> KeyOfAsync(Guid tenant, Guid fileId) =>
        app.InScopeAsync(tenant, null, services => services.GetRequiredService<FilesTestContext>().StoredFiles
            .Where(file => file.Id == fileId).Select(file => file.Key).SingleAsync(Ct));

    private Task<StoredFileStatus?> StatusOfAsync(Guid tenant, Guid fileId) =>
        app.InScopeAsync(tenant, null, services => services.GetRequiredService<FilesTestContext>().StoredFiles
            .IgnoreQueryFilters([QueryFilters.Tenant])
            .Where(file => file.Id == fileId).Select(file => (StoredFileStatus?)file.Status).SingleOrDefaultAsync(Ct));

    private async Task PutAsync(string key, byte[] content)
    {
        using var stream = new MemoryStream(content);
        await app.Storage.PutAsync(BlobKey.From(key), stream, new BlobWriteOptions("application/octet-stream"), Ct);
    }
}
