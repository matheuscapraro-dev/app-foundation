using System.Text;
using Microsoft.EntityFrameworkCore;
using Foundation.Application;

namespace Foundation.Persistence.Tests;

/// <summary>A busca sem maiúscula nem acento dá o mesmo resultado em memória e no Postgres.</summary>
public sealed class TextSearchTests(PostgresDatabase database) : IClassFixture<PostgresDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("Orçamento da Peça", "orcamento", true)]
    [InlineData("Orcamento da peca", "ORÇAMENTO DA PEÇA", true)]
    [InlineData("USINAGEM À MÃO", "a mao", true)]
    [InlineData("Ação, Índio, Útil, Über, Señor", "acao, indio, util, uber, senor", true)]
    [InlineData("desconto de 10%", "10%", true)]
    [InlineData("desconto de 100", "10%", false)]
    [InlineData("peca_1", "a_1", true)]
    [InlineData("peca-1", "a_1", false)]
    [InlineData("caminho\\arquivo", "o\\a", true)]
    [InlineData("Aço", "aluminio", false)]
    public async Task Accents_and_case_do_not_matter_and_the_text_is_literal(string text, string search, bool found)
    {
        Assert.Equal(found, TextSearch.Contains(text, search));

        await using var db = database.CreateContext(new TenantContext());
        var company = new Company(Guid.CreateVersion7(), text);
        db.Companies.Add(company);
        await db.SaveChangesAsync(Ct);

        Assert.Equal(found, await db.Companies.AnyAsync(row => row.Id == company.Id && TextSearch.Contains(row.Name, search), Ct));
        Assert.Equal(!found, await db.Companies.AnyAsync(row => row.Id == company.Id && !TextSearch.Contains(row.Name, search), Ct));
    }

    [Fact]
    public async Task A_missing_text_contains_nothing()
    {
        Assert.False(TextSearch.Contains(null, "a"));

        await using var db = database.CreateContext(new TenantContext());
        db.Companies.Add(new Company(Guid.CreateVersion7(), "Sem nota"));
        await db.SaveChangesAsync(Ct);

        // O texto vem de uma junção sem par: nulo no banco.
        Assert.False(await db.Companies.AnyAsync(
            row => TextSearch.Contains(db.Companies.Where(other => other.Id == Guid.Empty).Select(other => other.Name).FirstOrDefault(), "a"),
            Ct));
    }

    [Fact]
    public void Every_accented_letter_has_its_plain_one() =>
        Assert.Equal(
            TextSearch.AccentsTo,
            string.Concat(TextSearch.AccentsFrom.Select(letter => char.ToLowerInvariant(letter.ToString().Normalize(NormalizationForm.FormD)[0]))));
}
