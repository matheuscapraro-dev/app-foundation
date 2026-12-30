namespace Foundation.RecordSearch;

/// <summary>Um registro achado, do jeito que a fonte descreve.</summary>
/// <param name="Title">O que identifica o registro: o código e o nome ("PED-0006 · Eixo do redutor").</param>
/// <param name="Subtitle">Uma linha de contexto: o cliente, a situação.</param>
/// <param name="Path">O caminho no front do app, começando por barra.</param>
public sealed record RecordMatch(string Id, string Title, string? Subtitle, string Path)
{
    /// <summary>As partes que existem, separadas por um ponto: "Acme · Em produção".</summary>
    public static string Line(params ReadOnlySpan<string?> parts)
    {
        var present = new List<string>(parts.Length);
        foreach (var part in parts)
        {
            if (!string.IsNullOrWhiteSpace(part))
            {
                present.Add(part);
            }
        }

        return string.Join(" · ", present);
    }
}

/// <summary>
/// Um tipo de registro que o app acha pelo código ou pelo nome. A fonte usa a mesma consulta da tela, então acha o
/// que a tela acharia e respeita o que a pessoa pode ver. Registre com <c>AddRecordSource</c>.
/// </summary>
public interface IRecordSource
{
    /// <summary>Curto e estável (<c>order</c>, <c>supplier</c>): a tela escolhe o ícone por ele.</summary>
    string Kind { get; }

    /// <summary>O nome curto do tipo, para as pessoas ("Pedido").</summary>
    string Label { get; }

    /// <summary>A permissão que a tela desse registro exige; nula quando basta estar logado. Sem ela, a fonte não é consultada.</summary>
    string? Permission { get; }

    /// <summary>Os primeiros registros que casam com o texto, no máximo <paramref name="limit"/>, na ordem da tela.</summary>
    Task<IReadOnlyList<RecordMatch>> SearchAsync(string text, int limit, CancellationToken cancellationToken);
}
