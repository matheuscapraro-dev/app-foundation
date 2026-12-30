namespace Foundation.Realtime;

/// <summary>
/// Um evento gravado no stream da empresa. <c>Seq</c> cresce de 1 em 1, sem buracos, por empresa:
/// é a posição que a tela informa para retomar de onde parou.
/// </summary>
/// <param name="Seq">Posição do evento no stream da empresa.</param>
/// <param name="Type">Nome estável do evento (o app mantém a lista, espelhada no front).</param>
/// <param name="Payload">Conteúdo em JSON, já serializado.</param>
/// <param name="Permission">Permissão exigida para receber o evento; nulo = todos da empresa.</param>
/// <param name="RecipientId">A única pessoa que recebe o evento; nulo = todos da empresa (com a permissão).</param>
public sealed record RealtimeEvent(long Seq, string Type, string Payload, string? Permission, Guid? RecipientId = null)
{
    /// <summary>A pessoa <paramref name="userId"/>, que tem as permissões que <paramref name="hasPermission"/> diz, recebe o evento?</summary>
    public bool IsFor(Guid userId, Func<string, bool> hasPermission)
    {
        ArgumentNullException.ThrowIfNull(hasPermission);
        return (RecipientId is null || RecipientId == userId) && (Permission is null || hasPermission(Permission));
    }
}

/// <summary>O que a empresa ainda tem guardado: do evento mais antigo ao último <c>seq</c> emitido.</summary>
public readonly record struct RealtimeWindow(long? OldestSeq, long LastSeq)
{
    /// <summary>
    /// Dá para retomar a partir de <paramref name="seq"/> sem perder nada? Não dá quando a posição
    /// é do futuro (o banco voltou no tempo) ou quando os eventos seguintes já foram apagados.
    /// </summary>
    public bool CanResumeFrom(long seq) =>
        seq >= 0 && (seq == LastSeq || (seq < LastSeq && OldestSeq is { } oldest && oldest <= seq + 1));
}

/// <summary>
/// Avisa as telas abertas de que algo mudou. A entrega é "pelo menos uma vez" e sem garantia de
/// leitura: o evento é uma dica para a tela se atualizar, nunca a fonte da verdade. Mantenha o
/// conteúdo pequeno (ids), sem dado sensível. O evento entra na transação do contexto do app: só
/// chega às telas se ela confirmar.
/// </summary>
public interface IRealtimePublisher
{
    /// <summary>Para todos da empresa do escopo atual que tiverem <paramref name="requiredPermission"/> (nulo: todos).</summary>
    Task PublishAsync<TPayload>(
        string type,
        TPayload payload,
        string? requiredPermission,
        CancellationToken cancellationToken);

    /// <summary>
    /// Só para as telas de uma pessoa, na empresa do escopo (os avisos dela, por exemplo). O evento
    /// passa pelo stream da empresa como os outros, e as demais pessoas só veem a posição andar.
    /// </summary>
    Task PublishToUserAsync<TPayload>(
        Guid recipientId,
        string type,
        TPayload payload,
        CancellationToken cancellationToken);

    /// <summary>
    /// Para as telas de uma pessoa numa empresa dada, de fora do escopo de uma empresa (o que é da
    /// pessoa muda em todas as empresas dela de uma vez).
    /// </summary>
    Task PublishToUserInTenantAsync<TPayload>(
        Guid tenantId,
        Guid recipientId,
        string type,
        TPayload payload,
        CancellationToken cancellationToken);

    /// <summary>
    /// Para todos de uma empresa dada que tiverem <paramref name="requiredPermission"/>, de fora do
    /// escopo de uma empresa: uma dica que chegou de outro app pelo barramento, por exemplo.
    /// </summary>
    Task PublishInTenantAsync<TPayload>(
        Guid tenantId,
        string type,
        TPayload payload,
        string? requiredPermission,
        CancellationToken cancellationToken);
}

/// <summary>Leitura do stream de uma empresa, para quem o transmite (o endpoint SSE).</summary>
public interface IRealtimeFeed
{
    Task<long> GetLastSeqAsync(Guid tenantId, CancellationToken cancellationToken);

    Task<RealtimeWindow> GetWindowAsync(Guid tenantId, CancellationToken cancellationToken);

    /// <summary>Eventos com <c>seq</c> maior que <paramref name="afterSeq"/>, em ordem.</summary>
    Task<IReadOnlyList<RealtimeEvent>> ReadAfterAsync(
        Guid tenantId,
        long afterSeq,
        int limit,
        CancellationToken cancellationToken);

    /// <summary>
    /// Passa a ser avisado de eventos novos da empresa. Assine ANTES da primeira leitura: o aviso
    /// fica guardado até a próxima espera, então nada se perde entre ler e esperar.
    /// </summary>
    IRealtimeSubscription Subscribe(Guid tenantId);
}

public interface IRealtimeSubscription : IDisposable
{
    /// <summary>
    /// Espera um aviso de evento novo. Devolve <c>false</c> se o tempo acabou sem aviso (hora de
    /// mandar um sinal de vida e conferir o banco mesmo assim).
    /// </summary>
    Task<bool> WaitAsync(TimeSpan timeout, CancellationToken cancellationToken);
}
