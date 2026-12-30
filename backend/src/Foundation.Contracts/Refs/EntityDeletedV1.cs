namespace Foundation.Contracts.Refs;

/// <summary>
/// Dados de <see cref="MessageTypes.RefsEntityDeletedV1"/>: o registro citado foi apagado no app dono.
/// Schema: <c>schemas/refs/entity.deleted.v1.json</c>.
/// </summary>
public sealed record EntityDeletedV1(string Ref, string Type, long Version);
