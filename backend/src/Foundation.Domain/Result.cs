namespace Foundation.Domain;

public interface IOperationResult
{
    bool IsSuccess { get; }

    bool IsFailure { get; }

    Error Error { get; }
}

/// <summary>
/// Permite que código genérico (ex.: o behavior de validação) crie uma falha do tipo certo
/// sem reflection.
/// </summary>
public interface IOperationResult<TSelf> : IOperationResult
    where TSelf : IOperationResult<TSelf>
{
    static abstract TSelf Failure(Error error);
}

public sealed class Result : IOperationResult<Result>
{
    private static readonly Result SuccessInstance = new(null);
    private readonly Error? _error;

    private Result(Error? error) => _error = error;

    public bool IsSuccess => _error is null;

    public bool IsFailure => !IsSuccess;

    public Error Error => _error ?? throw new InvalidOperationException("Um resultado de sucesso não tem erro.");

    public static Result Success() => SuccessInstance;

    public static Result Failure(Error error) => new(error);

    public static implicit operator Result(Error error) => Failure(error);
}

public sealed class Result<T> : IOperationResult<Result<T>>
{
    private readonly T? _value;
    private readonly Error? _error;

    private Result(T? value, Error? error)
    {
        _value = value;
        _error = error;
    }

    public bool IsSuccess => _error is null;

    public bool IsFailure => !IsSuccess;

    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException("Um resultado de falha não tem valor.");

    public Error Error => _error ?? throw new InvalidOperationException("Um resultado de sucesso não tem erro.");

    public static Result<T> Success(T value) => new(value, null);

    public static Result<T> Failure(Error error) => new(default, error);

    public TOut Match<TOut>(Func<T, TOut> onSuccess, Func<Error, TOut> onFailure) =>
        IsSuccess ? onSuccess(_value!) : onFailure(_error!);

    public static implicit operator Result<T>(T value) => Success(value);

    public static implicit operator Result<T>(Error error) => Failure(error);
}
