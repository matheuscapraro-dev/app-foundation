using Foundation.Domain;

namespace Foundation.Application;

/// <summary>Um registro que ficou de fora de uma ação em lote.</summary>
/// <param name="Title">Como a pessoa reconhece o registro.</param>
/// <param name="Reason">Por quê: a mesma frase do erro de um por um.</param>
public sealed record BulkSkipped(Guid Id, string Title, string Reason);

/// <param name="Changed">Quantos registros mudaram.</param>
/// <param name="Skipped">Os que não puderam mudar, cada um com o motivo.</param>
public sealed record BulkResult(int Changed, IReadOnlyList<BulkSkipped> Skipped);

/// <summary>
/// A mesma ação em vários registros, pelas mesmas regras de um por um: o que não pode fica de fora com o motivo e os
/// outros seguem. Aqui só se aplica e se conta; quem chama grava uma vez no fim. Por isso a regra tem de recusar antes
/// de mudar o registro: o que ela mudou e depois recusou iria junto na gravação.
/// </summary>
public static class Bulk
{
    /// <summary>Quantos de cada vez, no máximo: uma página cheia.</summary>
    public const int MaxItems = 100;

    public static async ValueTask<BulkResult> ApplyAsync<T>(
        IEnumerable<T> items,
        Func<T, (Guid Id, string Title)> describe,
        Func<T, ValueTask<Result>> apply)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(describe);
        ArgumentNullException.ThrowIfNull(apply);
        var changed = 0;
        var skipped = new List<BulkSkipped>();
        foreach (var item in items)
        {
            var result = await apply(item);
            if (result.IsSuccess)
            {
                changed++;
                continue;
            }

            var (id, title) = describe(item);
            skipped.Add(new BulkSkipped(id, title, ReasonOf(result.Error)));
        }

        return new BulkResult(changed, skipped);
    }

    /// <summary>O motivo para a pessoa: num erro de campo, a mensagem do campo, não a genérica.</summary>
    public static string ReasonOf(Error error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return error.Details?.Values.SelectMany(messages => messages).FirstOrDefault() ?? error.Message;
    }
}
