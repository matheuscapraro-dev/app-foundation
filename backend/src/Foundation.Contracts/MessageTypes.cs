using System.Buffers;

namespace Foundation.Contracts;

/// <summary>
/// Os tipos de mensagem do barramento (o campo <c>type</c> do envelope). Fato:
/// <c>foundation.&lt;domínio&gt;.&lt;entidade&gt;.&lt;acontecido&gt;.v&lt;n&gt;</c>. Comando:
/// <c>foundation.&lt;app&gt;.cmd.&lt;ação&gt;.v&lt;n&gt;</c>. Nome publicado nunca muda: mudança incompatível
/// é versão nova, publicada em paralelo.
/// </summary>
public static class MessageTypes
{
    // Exemplos (domínio sample e app worker): troque pelos fatos e comandos do seu projeto.
    public const string SampleContactCreatedV1 = "foundation.sample.contact.created.v1";
    public const string WorkerReportGenerateV1 = "foundation.worker.cmd.report.generate.v1";
    public const string WorkerReportGeneratedV1 = "foundation.worker.report.generated.v1";

    // Como cada app descreve os registros que outros apps citam.
    public const string RefsEntityChangedV1 = "foundation.refs.entity.changed.v1";
    public const string RefsEntityDeletedV1 = "foundation.refs.entity.deleted.v1";
}

/// <summary>
/// Assunto no NATS: o tipo seguido da chave da entidade (<c>foundation.crm.contact.created.v1.&lt;id&gt;</c>).
/// A chave no último token permite ordem por entidade (partição pelo token) e filtro por entidade.
/// </summary>
public static class Subjects
{
    /// <summary>Separador de token, espaço e curingas do NATS: proibidos dentro da chave.</summary>
    private static readonly SearchValues<char> Forbidden = SearchValues.Create(". *>\t\r\n");

    /// <exception cref="ArgumentException">Chave vazia ou com caractere que o NATS usa como separador ou curinga.</exception>
    public static string For(string type, string key)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        if (key.AsSpan().IndexOfAny(Forbidden) >= 0)
        {
            throw new ArgumentException("A chave do assunto não pode ter '.', espaço, '*' ou '>'.", nameof(key));
        }

        return $"{type}.{key}";
    }

    /// <summary>Filtro que pega todas as entidades de um tipo (<c>foundation.crm.contact.created.v1.*</c>).</summary>
    public static string AllOf(string type)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        return $"{type}.*";
    }

    /// <summary>Assunto da fila de falhas de um app: <c>foundation.dlq.&lt;app&gt;.&lt;tipo original&gt;</c>.</summary>
    public static string DeadLetter(string app, string type)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(app);
        ArgumentException.ThrowIfNullOrWhiteSpace(type);
        return $"foundation.dlq.{app}.{type}";
    }
}
