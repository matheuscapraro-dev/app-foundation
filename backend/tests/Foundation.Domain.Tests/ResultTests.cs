using Foundation.Domain;

namespace Foundation.Domain.Tests;

public class ResultTests
{
    private static readonly Error SampleError = Error.NotFound("sample.not_found", "Não encontrado.");

    [Fact]
    public void Success_carries_the_value_and_has_no_error()
    {
        Result<int> result = 42;

        Assert.True(result.IsSuccess);
        Assert.Equal(42, result.Value);
        Assert.Throws<InvalidOperationException>(() => result.Error);
    }

    [Fact]
    public void Failure_carries_the_error_and_has_no_value()
    {
        Result<int> result = SampleError;

        Assert.True(result.IsFailure);
        Assert.Same(SampleError, result.Error);
        Assert.Throws<InvalidOperationException>(() => result.Value);
    }

    [Fact]
    public void Match_picks_the_right_branch()
    {
        Result<int> success = 2;
        Result<int> failure = SampleError;

        Assert.Equal("ok:2", success.Match(value => $"ok:{value}", error => error.Code));
        Assert.Equal("sample.not_found", failure.Match(value => $"ok:{value}", error => error.Code));
    }

    [Fact]
    public void Validation_error_exposes_field_details()
    {
        var error = Error.Validation(new Dictionary<string, string[]> { ["name"] = ["Obrigatório."] });

        Assert.Equal(ErrorType.Validation, error.Type);
        Assert.Equal(Error.ValidationCode, error.Code);
        Assert.Equal(["Obrigatório."], error.Details!["name"]);
    }
}
