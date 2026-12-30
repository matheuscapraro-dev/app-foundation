using System.Globalization;

namespace Foundation.RecordSearch;

/// <summary>Valores e dias escritos como as pessoas leem no Brasil, para o título e o contexto de um registro achado.</summary>
public static class RecordText
{
    private static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>"R$ 1.234,50".</summary>
    public static string Money(decimal value) => string.Create(Culture, $"R$ {value:N2}");

    /// <summary>"05/12/2026".</summary>
    public static string Day(DateOnly day) => day.ToString("dd/MM/yyyy", Culture);
}
