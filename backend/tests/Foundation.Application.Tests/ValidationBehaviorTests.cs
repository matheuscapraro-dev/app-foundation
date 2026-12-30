using FluentValidation;
using Mediator;
using Foundation.Application.Behaviors;
using Foundation.Domain;

namespace Foundation.Application.Tests;

public class ValidationBehaviorTests
{
    public sealed record Address(string ZipCode);

    public sealed record Command(string Name, Address Address) : IRequest<Result<int>>;

    private sealed class CommandValidator : AbstractValidator<Command>
    {
        public CommandValidator()
        {
            RuleFor(command => command.Name).NotEmpty().WithMessage("Informe o nome.");
            RuleFor(command => command.Address.ZipCode).Length(8).WithMessage("CEP tem 8 dígitos.");
        }
    }

    private sealed class SameRuleAgain : AbstractValidator<Command>
    {
        public SameRuleAgain() => RuleFor(command => command.Name).NotEmpty().WithMessage("Informe o nome.");
    }

    private static ValueTask<Result<int>> Handler(Command command, CancellationToken cancellationToken) =>
        ValueTask.FromResult<Result<int>>(42);

    [Fact]
    public async Task A_valid_message_reaches_the_handler()
    {
        var behavior = new ValidationBehavior<Command, Result<int>>([new CommandValidator()]);

        var result = await behavior.Handle(
            new Command("Ana", new Address("01001000")),
            Handler,
            TestContext.Current.CancellationToken);

        Assert.Equal(42, result.Value);
    }

    [Fact]
    public async Task An_invalid_message_fails_with_the_fields_as_the_front_sent_them()
    {
        var called = false;
        var behavior = new ValidationBehavior<Command, Result<int>>([new CommandValidator(), new SameRuleAgain()]);

        var result = await behavior.Handle(
            new Command("", new Address("123")),
            (command, cancellationToken) =>
            {
                called = true;
                return Handler(command, cancellationToken);
            },
            TestContext.Current.CancellationToken);

        Assert.False(called);
        Assert.Equal(ErrorType.Validation, result.Error.Type);
        var details = result.Error.Details!;
        Assert.Equal(["Informe o nome."], details["name"]);
        Assert.Equal(["CEP tem 8 dígitos."], details["address.zipCode"]);
    }
}
