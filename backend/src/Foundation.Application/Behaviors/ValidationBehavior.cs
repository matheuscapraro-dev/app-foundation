using System.Text.Json;
using FluentValidation;
using Mediator;
using Foundation.Domain;

namespace Foundation.Application.Behaviors;

/// <summary>
/// Roda os validadores do FluentValidation antes do handler. Falha de validação vira um
/// <see cref="Error"/> do tipo Validation (HTTP 400 com erros por campo), sem exceção.
/// </summary>
public sealed class ValidationBehavior<TMessage, TResponse>(IEnumerable<IValidator<TMessage>> validators)
    : IPipelineBehavior<TMessage, TResponse>
    where TMessage : notnull, IMessage
    where TResponse : IOperationResult<TResponse>
{
    public async ValueTask<TResponse> Handle(
        TMessage message,
        MessageHandlerDelegate<TMessage, TResponse> next,
        CancellationToken cancellationToken)
    {
        var context = new ValidationContext<TMessage>(message);
        Dictionary<string, List<string>>? failures = null;

        foreach (var validator in validators)
        {
            var result = await validator.ValidateAsync(context, cancellationToken);
            foreach (var failure in result.Errors)
            {
                failures ??= [];
                var field = ToJsonPath(failure.PropertyName);
                if (!failures.TryGetValue(field, out var messages))
                {
                    failures[field] = messages = [];
                }

                if (!messages.Contains(failure.ErrorMessage))
                {
                    messages.Add(failure.ErrorMessage);
                }
            }
        }

        if (failures is null)
        {
            return await next(message, cancellationToken);
        }

        var details = failures.ToDictionary(pair => pair.Key, pair => pair.Value.ToArray());
        return TResponse.Failure(Error.Validation(details));
    }

    /// <summary>"Address.ZipCode" → "address.zipCode", igual ao JSON que o front enviou.</summary>
    private static string ToJsonPath(string propertyName) =>
        string.Join('.', propertyName.Split('.').Select(JsonNamingPolicy.CamelCase.ConvertName));
}
