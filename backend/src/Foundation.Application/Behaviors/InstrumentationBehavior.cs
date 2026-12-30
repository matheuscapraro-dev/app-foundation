using System.Diagnostics;
using Mediator;
using Microsoft.Extensions.Logging;
using Foundation.Domain;

namespace Foundation.Application.Behaviors;

/// <summary>
/// Abre um span por caso de uso e registra o desfecho. Nunca loga o conteúdo da mensagem
/// (pode conter senha ou dado pessoal), só o nome e o código do erro.
/// </summary>
public sealed class InstrumentationBehavior<TMessage, TResponse>(
    ILogger<InstrumentationBehavior<TMessage, TResponse>> logger)
    : IPipelineBehavior<TMessage, TResponse>
    where TMessage : notnull, IMessage
    where TResponse : IOperationResult
{
    private static readonly string MessageName = MessageNames.For(typeof(TMessage));

    public async ValueTask<TResponse> Handle(
        TMessage message,
        MessageHandlerDelegate<TMessage, TResponse> next,
        CancellationToken cancellationToken)
    {
        using var activity = UseCaseTelemetry.ActivitySource.StartActivity(MessageName);
        var startedAt = Stopwatch.GetTimestamp();

        try
        {
            var response = await next(message, cancellationToken);
            var elapsedMs = Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds;

            if (response.IsFailure)
            {
                activity?.SetTag(UseCaseTelemetry.ErrorCodeTag, response.Error.Code);
                logger.UseCaseFailed(MessageName, response.Error.Code, response.Error.Type, elapsedMs);
            }
            else
            {
                logger.UseCaseSucceeded(MessageName, elapsedMs);
            }

            return response;
        }
        catch (Exception exception)
        {
            // O log do erro fica com o handler global de exceções; aqui só marcamos o span.
            activity?.SetStatus(ActivityStatusCode.Error, exception.Message);
            activity?.AddException(exception);
            throw;
        }
    }
}

internal static class MessageNames
{
    /// <summary>"CreateContact.Command" em vez de só "Command" para tipos aninhados.</summary>
    public static string For(Type type) =>
        type.DeclaringType is { } declaring ? $"{declaring.Name}.{type.Name}" : type.Name;
}

internal static partial class ApplicationLog
{
    [LoggerMessage(EventId = 1000, Level = LogLevel.Debug, Message = "{UseCase} concluído em {ElapsedMs:0.0} ms")]
    public static partial void UseCaseSucceeded(this ILogger logger, string useCase, double elapsedMs);

    [LoggerMessage(
        EventId = 1001,
        Level = LogLevel.Information,
        Message = "{UseCase} recusado: {ErrorCode} ({ErrorType}) em {ElapsedMs:0.0} ms")]
    public static partial void UseCaseFailed(
        this ILogger logger,
        string useCase,
        string errorCode,
        ErrorType errorType,
        double elapsedMs);
}
