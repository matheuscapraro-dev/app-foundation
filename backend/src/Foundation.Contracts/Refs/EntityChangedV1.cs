namespace Foundation.Contracts.Refs;

/// <summary>
/// Dados de <see cref="MessageTypes.RefsEntityChangedV1"/>: o resumo de um registro que outros apps citam.
/// Schema: <c>schemas/refs/entity.changed.v1.json</c>.
/// </summary>
/// <param name="Ref">A referência (<see cref="EntityRef"/> escrita como texto).</param>
/// <param name="Url">Caminho no app dono, relativo ao endereço dele.</param>
/// <param name="Version">Cresce a cada mudança; resumo mais velho não sobrescreve um mais novo.</param>
public sealed record EntityChangedV1(
    string Ref,
    string Type,
    string Title,
    string? Subtitle,
    string? Status,
    string Url,
    long Version);
