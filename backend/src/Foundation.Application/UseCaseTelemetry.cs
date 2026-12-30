using System.Diagnostics;

namespace Foundation.Application;

/// <summary>
/// Spans dos casos de uso. O app registra o nome no OpenTelemetry (<c>AddSource(UseCaseTelemetry.Name)</c>);
/// métricas de negócio ficam na telemetria do próprio app. Não se chama ApplicationTelemetry porque
/// esse é o nome que os apps dão à telemetria deles, e os dois no mesmo arquivo ficariam ambíguos.
/// </summary>
public static class UseCaseTelemetry
{
    public const string Name = "Foundation.Application";

    /// <summary>Código do erro (<see cref="Domain.Error.Code"/>) no span do caso de uso recusado.</summary>
    public const string ErrorCodeTag = TelemetryTags.ErrorCode;

    internal static readonly ActivitySource ActivitySource = new(Name);
}
