namespace Foundation.Contracts.Sample;

/// <summary>Dados de <see cref="MessageTypes.SampleContactCreatedV1"/>. Schema: <c>schemas/sample/contact.created.v1.json</c>.</summary>
/// <param name="Phone">E.164 (<c>+5511988887777</c>).</param>
public sealed record ContactCreatedV1(Guid ContactId, string Name, string? Email, string? Phone);
