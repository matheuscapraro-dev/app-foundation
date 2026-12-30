namespace TemplateApp.Infrastructure.Persistence;

/// <summary>
/// Canais de LISTEN/NOTIFY usados para acordar processos sem esperar o próximo ciclo (escuta pelo
/// <c>PostgresListener</c> da plataforma; os gatilhos estão nas migrations, com
/// <c>CreateInsertNotifyTrigger</c>).
/// </summary>
internal static class PostgresChannels
{
    /// <summary>Evento novo na outbox (disparado por gatilho na tabela). Sem conteúdo.</summary>
    public const string Outbox = "templateapp_outbox";
}
