namespace Foundation.Application;

/// <summary>
/// A ponte entre a empresa do app (o <c>Id</c> em <c>tenants</c>) e a organização do provedor de identidade, que é a
/// mesma empresa em todos os apps. Eventos e chamadas entre apps falam pela organização; dentro do app,
/// pela empresa.
/// </summary>
public interface ITenantOrganizations
{
    /// <returns>A organização da empresa; nula enquanto a empresa não foi ligada.</returns>
    ValueTask<string?> OrganizationOfAsync(Guid tenantId, CancellationToken cancellationToken);

    /// <returns>A empresa deste app daquela organização; nula se a organização não usa o app.</returns>
    ValueTask<Guid?> TenantOfAsync(string organizationId, CancellationToken cancellationToken);
}
