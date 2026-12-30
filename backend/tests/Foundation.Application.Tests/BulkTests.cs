using Foundation.Domain;

namespace Foundation.Application.Tests;

public sealed class BulkTests
{
    [Fact]
    public async Task What_cannot_change_stays_out_with_the_reason_and_the_others_go_on()
    {
        var blocked = Guid.CreateVersion7();
        var invalid = Guid.CreateVersion7();
        var fine = Guid.CreateVersion7();

        var result = await Bulk.ApplyAsync(
            new[] { blocked, invalid, fine },
            id => (id, "Registro"),
            id => ValueTask.FromResult(
                id == blocked ? Error.Conflict("order.closed", "O pedido já fechou.")
                : id == invalid ? Error.Validation(new Dictionary<string, string[]> { ["dueOn"] = ["A data já passou."] })
                : Result.Success()));

        Assert.Equal(1, result.Changed);
        // Num erro de campo, o motivo é o do campo, não o "dados inválidos" de sempre.
        Assert.Equal(
            [new BulkSkipped(blocked, "Registro", "O pedido já fechou."), new BulkSkipped(invalid, "Registro", "A data já passou.")],
            result.Skipped);
    }
}
