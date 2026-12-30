using Foundation.Domain;

namespace Foundation.Application.Reports;

/// <summary>Como os pontos de uma série no tempo se agrupam: por dia, semana (começando na segunda) ou mês.</summary>
public enum ReportGranularity
{
    Day = 0,
    Week = 1,
    Month = 2,
}

/// <summary>Com que período os números se comparam.</summary>
public enum ReportComparison
{
    /// <summary>O mesmo número de dias, logo antes.</summary>
    PreviousPeriod = 0,

    /// <summary>As mesmas datas, um ano antes: tira da conta a época do ano.</summary>
    LastYear = 1,
}

/// <summary>Um número do período e o do período com que se compara; nulo quando não há base para ele.</summary>
public sealed record ReportMetric(decimal? Current, decimal? Previous);

/// <summary>O período como a API o devolve: as datas, as duas inclusivas, e o tamanho dos pontos da série.</summary>
public sealed record ReportPeriodResponse(DateOnly From, DateOnly To, ReportGranularity Granularity);

/// <summary>
/// Um período do calendário no fuso da empresa, igual nos relatórios de todos os apps. Sabe o período com que se
/// compara, os instantes em que começa e termina e em que ponto da série cai cada instante.
/// </summary>
public sealed class ReportPeriod
{
    /// <summary>Sem datas, vale este tanto de dias até hoje.</summary>
    public const int DefaultDays = 30;

    /// <summary>Dois anos: o maior intervalo que um relatório aceita.</summary>
    public const int MaxDays = 732;

    private readonly TimeZoneInfo _zone;

    private ReportPeriod(DateOnly from, DateOnly to, ReportComparison comparison, TimeZoneInfo zone)
    {
        From = from;
        To = to;
        Comparison = comparison;
        _zone = zone;
    }

    public DateOnly From { get; }

    public DateOnly To { get; }

    public ReportComparison Comparison { get; }

    public int Days => To.DayNumber - From.DayNumber + 1;

    /// <summary>O período com que este se compara.</summary>
    public ReportPeriod Previous => Comparison == ReportComparison.LastYear
        ? With(From.AddYears(-1), To.AddYears(-1))
        : With(From.AddDays(-Days), From.AddDays(-1));

    public DateTimeOffset Start => StartOf(From);

    /// <summary>O primeiro instante depois do período (exclusivo).</summary>
    public DateTimeOffset End => StartOf(To.AddDays(1));

    /// <summary>Até um mês, por dia; até um trimestre, por semana; acima, por mês.</summary>
    public ReportGranularity Granularity => Days switch
    {
        <= 31 => ReportGranularity.Day,
        <= 92 => ReportGranularity.Week,
        _ => ReportGranularity.Month,
    };

    /// <summary>
    /// O período pedido, ou os últimos <see cref="DefaultDays"/> dias sem as datas. Só uma das datas, o fim antes do
    /// começo ou mais que <see cref="MaxDays"/> dias dão erro no campo (<c>from</c> ou <c>to</c>).
    /// </summary>
    public static Result<ReportPeriod> Create(
        DateOnly? from,
        DateOnly? to,
        ReportComparison comparison,
        DateTimeOffset now,
        TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (!Enum.IsDefined(comparison))
        {
            return Invalid("compare", "Comparação desconhecida.");
        }

        if (from is null && to is null)
        {
            var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
            return new ReportPeriod(today.AddDays(1 - DefaultDays), today, comparison, zone);
        }

        if (from is not { } start || to is not { } end)
        {
            return Invalid(from is null ? "from" : "to", "Informe o início e o fim do período.");
        }

        if (end < start)
        {
            return Invalid("to", "O fim do período não pode ser antes do início.");
        }

        return end.DayNumber - start.DayNumber < MaxDays
            ? new ReportPeriod(start, end, comparison, zone)
            : Invalid("to", "O período pode ter no máximo dois anos.");
    }

    public bool Contains(DateTimeOffset instant) => instant >= Start && instant < End;

    public bool Contains(DateOnly day) => day >= From && day <= To;

    /// <summary>O dia de um instante no fuso da empresa.</summary>
    public DateOnly DayOf(DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, _zone).DateTime);

    /// <summary>O primeiro dia do ponto da série em que o instante cai.</summary>
    public DateOnly BucketOf(DateTimeOffset instant) => BucketOf(DayOf(instant));

    /// <summary>O primeiro dia do ponto da série em que o dia cai.</summary>
    public DateOnly BucketOf(DateOnly day) => Granularity switch
    {
        ReportGranularity.Day => day,
        ReportGranularity.Week => day.AddDays(-(((int)day.DayOfWeek + 6) % 7)),
        _ => new DateOnly(day.Year, day.Month, 1),
    };

    /// <summary>Os pontos da série, em ordem, cobrindo o período inteiro (inclusive os vazios).</summary>
    public IReadOnlyList<DateOnly> Buckets()
    {
        var buckets = new List<DateOnly>();
        for (var bucket = BucketOf(From); bucket <= To; bucket = Next(bucket))
        {
            buckets.Add(bucket);
        }

        return buckets;
    }

    public ReportPeriodResponse ToResponse() => new(From, To, Granularity);

    private ReportPeriod With(DateOnly from, DateOnly to) => new(from, to, Comparison, _zone);

    private DateOnly Next(DateOnly bucket) => Granularity switch
    {
        ReportGranularity.Day => bucket.AddDays(1),
        ReportGranularity.Week => bucket.AddDays(7),
        _ => bucket.AddMonths(1),
    };

    private DateTimeOffset StartOf(DateOnly day)
    {
        var midnight = day.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(midnight, _zone.GetUtcOffset(midnight)).ToUniversalTime();
    }

    private static Error Invalid(string field, string message) =>
        Error.Validation(new Dictionary<string, string[]> { [field] = [message] });
}

/// <summary>As contas que todo relatório repete.</summary>
public static class ReportMath
{
    /// <summary>A parte sobre o todo; nulo sem todo (e não zero, que diria que houve base).</summary>
    public static decimal? Ratio(decimal part, decimal whole) => whole == 0 ? null : part / whole;

    /// <summary>A mediana: metade dos valores fica abaixo dela. Um valor fora da curva não a muda. Nulo sem valores.</summary>
    public static decimal? Median(IEnumerable<decimal> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var sorted = values.Order().ToList();
        if (sorted.Count == 0)
        {
            return null;
        }

        var middle = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }
}
