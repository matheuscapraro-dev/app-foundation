namespace Foundation.Domain;

public enum ErrorType
{
    Failure = 0,
    Validation,
    NotFound,
    Conflict,
    Unauthorized,
    Forbidden,

    /// <summary>Uma dependência de fora (ex.: um gateway externo) não respondeu; vale tentar de novo.</summary>
    Unavailable,
}

/// <summary>
/// Erro de negócio esperado. <see cref="Code"/> é estável e legível por máquina (o front decide o que
/// fazer com ele); <see cref="Message"/> é o texto para a pessoa.
/// </summary>
public sealed record Error(
    string Code,
    string Message,
    ErrorType Type,
    IReadOnlyDictionary<string, string[]>? Details = null)
{
    public const string ValidationCode = "validation.failed";

    public static Error Failure(string code, string message) => new(code, message, ErrorType.Failure);

    public static Error NotFound(string code, string message) => new(code, message, ErrorType.NotFound);

    public static Error Conflict(string code, string message) => new(code, message, ErrorType.Conflict);

    public static Error Unauthorized(string code, string message) => new(code, message, ErrorType.Unauthorized);

    public static Error Forbidden(string code, string message) => new(code, message, ErrorType.Forbidden);

    public static Error Unavailable(string code, string message) => new(code, message, ErrorType.Unavailable);

    /// <summary>Erros por campo; as chaves seguem o nome do campo no JSON (camelCase).</summary>
    public static Error Validation(IReadOnlyDictionary<string, string[]> details) =>
        new(ValidationCode, "Um ou mais campos são inválidos.", ErrorType.Validation, details);
}
