using Microsoft.Extensions.DependencyInjection;
using Foundation.Notifications;

namespace TemplateApp.Application.Notifications;

/// <summary>
/// Os tipos de aviso do app (sino, central, e-mail dos não lidos; ver o ADR 0003 em backend/docs/adr). O
/// nome é gravado e exposto na API: não renomear. O tópico agrupa a central e as preferências, e o front
/// mostra o texto de cada tópico (<c>features/notifications/topics.ts</c>). Tipo novo entra na lista, com o
/// texto dele em <see cref="AppNotificationRenderer"/>; quem avisa é um handler de evento de domínio que
/// chama <see cref="INotifier"/> (receita em docs/arquitetura.md).
/// </summary>
public static class AppNotificationKinds
{
    /// <summary>Os canais de fora do app que um tipo usa por padrão (a pessoa muda nas preferências).</summary>
    public static readonly IReadOnlyList<string> OutsideChannels = [NotificationChannels.Email];

    /// <summary>Do mais forte para o mais fraco: quando motivos se somam num aviso, o mais forte dá o tipo.</summary>
    public static readonly IReadOnlyList<NotificationKind> All = [];

    public static IServiceCollection AddAppNotificationKinds(this IServiceCollection services)
    {
        foreach (var kind in All)
        {
            services.AddNotificationKind(kind);
        }

        return services;
    }
}

/// <summary>
/// As referências que os avisos do app apontam (<c>templateapp/&lt;tipo&gt;/&lt;id&gt;</c>). Um aviso por alvo
/// enquanto não lido: os motivos sobre o mesmo alvo se somam nele.
/// </summary>
public static class AppTargets
{
    public const string Prefix = "templateapp/";

    /// <summary>O alvo de um registro do app (ex.: <c>Of("task", task.Id)</c>).</summary>
    public static string Of(string type, Guid id) => $"{Prefix}{type}/{id:D}";

    /// <summary>O tipo e o id de uma referência do app; falso para qualquer outra coisa.</summary>
    public static bool TryParse(string target, out string type, out Guid id)
    {
        type = string.Empty;
        id = Guid.Empty;
        if (!target.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var rest = target.AsSpan(Prefix.Length);
        var slash = rest.IndexOf('/');
        if (slash <= 0 || !Guid.TryParse(rest[(slash + 1)..], out id))
        {
            return false;
        }

        type = rest[..slash].ToString();
        return true;
    }
}
