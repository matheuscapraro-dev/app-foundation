namespace Foundation.References;

public sealed class ReferencesOptions
{
    public const string SectionName = "References";

    /// <summary>
    /// Publicar as mudanças dos registros citáveis. Desligado, nada vai para a outbox (app sem
    /// barramento, ou antes de o NATS dar a permissão do assunto).
    /// </summary>
    public bool Enabled { get; set; }
}
