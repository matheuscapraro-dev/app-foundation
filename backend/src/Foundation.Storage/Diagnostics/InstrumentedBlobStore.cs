using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace Foundation.Storage.Diagnostics;

/// <summary>Mede cada operação (Decorator): span, contagem por resultado, duração e bytes.</summary>
internal sealed class InstrumentedBlobStore(IBlobStore inner, string container, string provider) : IBlobStore
{
    public Task<BlobInfo> PutAsync(BlobKey key, Stream content, BlobWriteOptions options, CancellationToken cancellationToken) =>
        MeasureAsync("put", async () =>
        {
            var info = await inner.PutAsync(key, content, options, cancellationToken);
            StorageTelemetry.Bytes.Add(info.Size, Tags("put"));
            return info;
        });

    public Task<BlobContent?> OpenReadAsync(BlobKey key, ByteRange? range, CancellationToken cancellationToken) =>
        MeasureAsync("get", async () =>
        {
            var content = await inner.OpenReadAsync(key, range, cancellationToken);
            if (content is not null)
            {
                StorageTelemetry.Bytes.Add(content.Length, Tags("get"));
            }

            return content;
        });

    public Task<BlobInfo?> GetInfoAsync(BlobKey key, CancellationToken cancellationToken) =>
        MeasureAsync("head", () => inner.GetInfoAsync(key, cancellationToken));

    public Task DeleteAsync(BlobKey key, CancellationToken cancellationToken) =>
        MeasureAsync("delete", async () =>
        {
            await inner.DeleteAsync(key, cancellationToken);
            return true;
        });

    public Task<BlobInfo?> CopyAsync(BlobKey from, BlobKey to, CancellationToken cancellationToken) =>
        MeasureAsync("copy", () => inner.CopyAsync(from, to, cancellationToken));

    public Task<int> DeletePrefixAsync(BlobPrefix prefix, CancellationToken cancellationToken) =>
        MeasureAsync("delete_prefix", () => inner.DeletePrefixAsync(prefix, cancellationToken));

    public async IAsyncEnumerable<BlobListItem> ListAsync(BlobPrefix prefix, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // A listagem é medida como uma operação só, do primeiro ao último item entregue.
        using var activity = Start("list");
        var started = Stopwatch.GetTimestamp();
        var completed = false;
        try
        {
            await foreach (var item in inner.ListAsync(prefix, cancellationToken))
            {
                yield return item;
            }

            completed = true;
        }
        finally
        {
            // Num iterador não dá para separar falha de quem parou de ler: os dois são "incomplete".
            Record("list", completed ? "ok" : "incomplete", started, activity);
        }
    }

    private async Task<T> MeasureAsync<T>(string operation, Func<Task<T>> action)
    {
        using var activity = Start(operation);
        var started = Stopwatch.GetTimestamp();
        var outcome = "ok";
        try
        {
            return await action();
        }
        catch (OperationCanceledException)
        {
            outcome = "canceled";
            throw;
        }
        catch (BlobStoreException exception)
        {
            outcome = exception.Kind.ToString().ToLowerInvariant();
            activity?.SetStatus(ActivityStatusCode.Error, outcome);
            throw;
        }
        catch (Exception exception)
        {
            outcome = "error";
            activity?.SetStatus(ActivityStatusCode.Error, exception.GetType().Name);
            throw;
        }
        finally
        {
            Record(operation, outcome, started, activity);
        }
    }

    private Activity? Start(string operation)
    {
        var activity = StorageTelemetry.Source.StartActivity($"storage {operation}", ActivityKind.Client);
        activity?.SetTag("storage.container", container);
        activity?.SetTag("storage.provider", provider);
        return activity;
    }

    private void Record(string operation, string outcome, long started, Activity? activity)
    {
        activity?.SetTag("storage.outcome", outcome);
        var tags = Tags(operation);
        tags.Add("outcome", outcome);
        StorageTelemetry.Operations.Add(1, tags);
        StorageTelemetry.Duration.Record(Stopwatch.GetElapsedTime(started).TotalSeconds, tags);
    }

    private TagList Tags(string operation) => new()
    {
        { "operation", operation },
        { "container", container },
        { "provider", provider },
    };
}
