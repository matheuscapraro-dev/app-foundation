namespace Foundation.Application;

/// <summary>
/// Nomes das marcas que todo app põe em spans e logs, iguais em todos para um painel servir a todos.
/// O que é só de um app segue "&lt;app&gt;.&lt;coisa&gt;.id" (ex.: um id de entrega, de conversa).
/// No Loki, os pontos viram sublinhados: <c>foundation.tenant.id</c> se filtra como <c>foundation_tenant_id</c>.
/// </summary>
public static class TelemetryTags
{
    /// <summary>A empresa (tenant) da operação.</summary>
    public const string TenantId = "foundation.tenant.id";

    /// <summary>A pessoa da operação (convenção semântica do OpenTelemetry).</summary>
    public const string UserId = "enduser.id";

    /// <summary>Código estável do erro (o <c>Error.Code</c> do domínio, ou um do trabalho de fundo).</summary>
    public const string ErrorCode = "foundation.error.code";

    /// <summary>O tipo da exceção (convenção semântica do OpenTelemetry).</summary>
    public const string ErrorType = "error.type";

    /// <summary>A operação de uma unidade de trabalho de fundo (<see cref="WorkScope"/>).</summary>
    public const string WorkOperation = "foundation.work.operation";

    /// <summary>O desfecho dela (<see cref="WorkOutcomes"/>).</summary>
    public const string WorkOutcome = "foundation.work.outcome";

    /// <summary>A duração dela, em milissegundos, na linha de resumo.</summary>
    public const string WorkDurationMs = "foundation.work.duration_ms";

    /// <summary>Por que não houve o que fazer (desfecho "skipped").</summary>
    public const string WorkReason = "foundation.work.reason";

    /// <summary>Qual tentativa é esta, quando o trabalho tem novas tentativas.</summary>
    public const string WorkAttempt = "foundation.work.attempt";
}
