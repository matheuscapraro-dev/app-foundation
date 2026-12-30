using System.Text;

namespace Foundation.Contracts;

/// <summary>O que um app pode publicar e assinar no NATS.</summary>
public sealed record AppPermissions(string App, IReadOnlyList<string> Publish, IReadOnlyList<string> Subscribe);

/// <summary>
/// As permissões de cada app no NATS, derivadas do catálogo: publica só nos streams de que é dono, na
/// própria fila de falhas e nos comandos que pode pedir (no assunto com o nome dele); consome só pelos consumidores duráveis declarados; administra só os streams
/// que cria. É a fonte de <c>nats/permissions.conf</c>, que o NATS do servidor inclui.
/// </summary>
/// <remarks>
/// A API do JetStream é um assunto por operação (<c>$JS.API.&lt;operação&gt;.&lt;stream&gt;[.&lt;consumidor&gt;]</c>),
/// e o curinga do NATS vale só para um token inteiro: por isso o nome exato de cada consumidor.
/// </remarks>
public static class NatsPermissions
{
    /// <summary>O stream da fila de falhas e o prefixo dos assuntos dela (os padrões de <c>MessagingOptions</c>).</summary>
    public const string DeadLetterStream = "DLQ";

    public const string DeadLetterPrefix = "foundation.dlq";


    public static AppPermissions For(string app)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(app);
        var publish = new List<string>
        {
            // Saúde (informação da conta) e a própria fila de falhas.
            "$JS.API.INFO",
            $"{DeadLetterPrefix}.{app}.>",
        };

        // Streams que o app cria e mantém, mais os da plataforma (todo app garante a fila de falhas).
        var owned = ContractCatalog.StreamsOwnedBy(app);
        foreach (var stream in owned.Concat(ContractCatalog.StreamsOwnedBy(ContractCatalog.PlatformOwner)))
        {
            publish.Add($"$JS.API.STREAM.CREATE.{stream.Name}");
            publish.Add($"$JS.API.STREAM.UPDATE.{stream.Name}");
            publish.Add($"$JS.API.STREAM.INFO.{stream.Name}");
        }

        // Os fatos do domínio do app, e ver quem os lê (consumidores e a posição de cada um).
        foreach (var stream in owned)
        {
            publish.AddRange(stream.Subjects);
            publish.Add($"$JS.API.STREAM.MSG.GET.{stream.Name}");
            publish.Add($"$JS.API.CONSUMER.LIST.{stream.Name}");
            publish.Add($"$JS.API.CONSUMER.NAMES.{stream.Name}");
            publish.Add($"$JS.API.CONSUMER.INFO.{stream.Name}.*");
        }

        // Os comandos que o app pede a outro e os fatos compartilhados que ele conta: só no assunto que
        // termina com o nome dele.
        foreach (var message in ContractCatalog.MessagesSentBy(app))
        {
            publish.Add(Subjects.For(message.Type, app));
        }

        // A fila de falhas guarda o corpo das mensagens (dado pessoal) de todos os apps num stream só.
        // Listar: consumidor efêmero filtrado só no assunto do próprio app (o filtro vai no nome da
        // operação, CONSUMER.CREATE.<stream>.<consumidor>.<filtro>). Abrir e apagar por sequência não
        // tem filtro no NATS: só quem opera a fila (o console de integrações) faz.
        publish.Add($"$JS.API.CONSUMER.CREATE.{DeadLetterStream}.*.{DeadLetterPrefix}.{app}.>");
        foreach (var operation in new[] { "INFO", "DELETE", "MSG.NEXT" })
        {
            publish.Add($"$JS.API.CONSUMER.{operation}.{DeadLetterStream}.>");
        }

        if (ContractCatalog.DeadLetterOperators.Contains(app, StringComparer.Ordinal))
        {
            publish.Add($"$JS.API.STREAM.MSG.GET.{DeadLetterStream}");
            publish.Add($"$JS.API.STREAM.MSG.DELETE.{DeadLetterStream}");
        }

        // Observar o barramento: o estado de cada stream e a posição de cada consumidor declarado, com o
        // nome exato. Só leitura de metadados: nada de pegar mensagem, criar ou apagar.
        if (ContractCatalog.BusObservers.Contains(app, StringComparer.Ordinal))
        {
            foreach (var stream in ContractCatalog.Streams)
            {
                publish.Add($"$JS.API.STREAM.INFO.{stream.Name}");
            }

            foreach (var consumer in ContractCatalog.DurableConsumers)
            {
                publish.Add($"$JS.API.CONSUMER.INFO.{consumer.Stream}.{consumer.Name}");
            }
        }

        // Consumir: só pelos consumidores duráveis declarados, com o nome exato.
        foreach (var consumer in ContractCatalog.DurableConsumers.Where(consumer => consumer.App == app))
        {
            var target = $"{consumer.Stream}.{consumer.Name}";
            publish.Add($"$JS.API.STREAM.INFO.{consumer.Stream}");
            publish.Add($"$JS.API.CONSUMER.CREATE.{target}");
            publish.Add($"$JS.API.CONSUMER.CREATE.{target}.>");
            publish.Add($"$JS.API.CONSUMER.DURABLE.CREATE.{target}");
            publish.Add($"$JS.API.CONSUMER.INFO.{target}");
            publish.Add($"$JS.API.CONSUMER.MSG.NEXT.{target}");
            publish.Add($"$JS.ACK.{target}.>");
        }

        // As respostas de toda requisição (confirmação de publicação, API do JetStream, mensagens puxadas).
        return new AppPermissions(app, [.. publish.Distinct(StringComparer.Ordinal)], ["_INBOX.>"]);
    }

    /// <summary>
    /// O arquivo de configuração do NATS: uma variável <c>PERMISSIONS_&lt;APP&gt;</c> por app, que o
    /// <c>accounts.conf</c> gerado no servidor usa em cada usuário.
    /// </summary>
    public static string Render()
    {
        var builder = new StringBuilder();
        builder.Append("# Gerado de catalog.json e streams.json (NatsPermissions.Render). Não edite:\n");
        builder.Append("# mude o catálogo e rode os testes, que reescrevem este arquivo. O NATS do servidor inclui este\n");
        builder.Append("# arquivo, e cada usuário usa a sua (permissions: $PERMISSIONS_<APP>).\n");
        foreach (var app in ContractCatalog.Apps)
        {
            var permissions = For(app);
            builder.Append('\n').Append(VariableName(app)).Append(" = {\n");
            AppendList(builder, "publish", permissions.Publish);
            AppendList(builder, "subscribe", permissions.Subscribe);
            builder.Append("}\n");
        }

        return builder.ToString();
    }

    public static string VariableName(string app) => "PERMISSIONS_" + app.ToUpperInvariant().Replace('-', '_');

    private static void AppendList(StringBuilder builder, string name, IReadOnlyList<string> subjects)
    {
        builder.Append("  ").Append(name).Append(": {\n    allow: [\n");
        foreach (var subject in subjects)
        {
            builder.Append("      \"").Append(subject).Append("\"\n");
        }

        builder.Append("    ]\n  }\n");
    }
}
