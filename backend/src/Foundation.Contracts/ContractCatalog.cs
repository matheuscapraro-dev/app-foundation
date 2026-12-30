using System.Text.Json;
using System.Text.Json.Serialization;

namespace Foundation.Contracts;

/// <summary>Uma mensagem publicada no barramento, como está em <c>catalog.json</c>.</summary>
/// <param name="Kind"><c>event</c> (fato) ou <c>command</c>.</param>
/// <param name="Owner">O app que publica (fato) ou que executa (comando).</param>
/// <param name="Subject">Modelo do assunto, com a chave entre chaves (<c>foundation.crm.contact.created.v1.{contactId}</c>).</param>
/// <param name="Consumers">Apps que consomem. Enquanto houver um, a versão não pode ser removida.</param>
/// <param name="Senders">
/// Os apps que podem publicar: em comando, quem pode pedir; em fato compartilhado (stream da
/// plataforma), quem pode contar. O assunto termina em <c>{app}</c>, e cada um publica só no
/// próprio (<c>...v1.sample</c>): quem recebe sabe quem mandou sem confiar no corpo.
/// </param>
public sealed record CatalogMessage(
    string Type,
    string Kind,
    string Schema,
    string Example,
    string Owner,
    string Stream,
    string Subject,
    IReadOnlyList<string> Consumers,
    IReadOnlyList<string>? Senders = null)
{
    /// <summary>O nome da mensagem para pessoas (<c>Venda ganha</c>), o que as telas mostram no lugar do tipo.</summary>
    public string? Title { get; init; }

    public const string EventKind = "event";

    public const string CommandKind = "command";

    /// <summary>O fim do assunto de um comando: a chave é o app que pede.</summary>
    public const string SenderKey = "{app}";
}

/// <summary>Um consumidor durável, como está em <c>catalog.json</c> (<c>durableConsumers</c>).</summary>
/// <param name="App">O app que consome (o mesmo id de <see cref="CatalogMessage.Consumers"/>).</param>
/// <param name="Name">O nome durável, exato: <c>&lt;app&gt;-&lt;finalidade&gt;</c>. A permissão no NATS sai dele.</param>
public sealed record DurableConsumer(string App, string Name, string Stream);

/// <summary>Um stream do JetStream, como está em <c>streams.json</c>.</summary>
/// <param name="Owner">Quem cria e atualiza o stream na subida (o app dono do domínio, ou <c>platform</c>).</param>
/// <param name="Retention"><c>limits</c> (fatos, guardados por tempo) ou <c>workqueue</c> (comandos, apagados ao confirmar).</param>
public sealed record StreamDefinition(
    string Name,
    string Owner,
    IReadOnlyList<string> Subjects,
    string Retention,
    int MaxAgeDays,
    int MaxBytesMb,
    int DuplicateWindowMinutes)
{
    /// <summary>O nome do stream para pessoas (<c>Exemplo</c>).</summary>
    public string? Title { get; init; }
}

/// <summary>
/// O catálogo do barramento: quais mensagens existem, quem publica, quem consome e em que stream ficam.
/// É a mesma fonte que o CI deste repositório confere e que as permissões do NATS usam.
/// </summary>
public static class ContractCatalog
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private static readonly Lazy<CatalogFile> Catalog = new(() => Read<CatalogFile>("catalog.json"));
    private static readonly Lazy<StreamsFile> StreamList = new(() => Read<StreamsFile>("streams.json"));

    public static IReadOnlyList<CatalogMessage> Messages => Catalog.Value.Messages;

    public static IReadOnlyList<StreamDefinition> Streams => StreamList.Value.Streams;

    /// <summary>Dono dos streams comuns a todos os apps (a fila de falhas): cada app os garante na subida.</summary>
    public const string PlatformOwner = "platform";

    /// <summary>Os consumidores duráveis de cada app: quem lê o quê, com o nome que o NATS conhece.</summary>
    public static IReadOnlyList<DurableConsumer> DurableConsumers => Catalog.Value.DurableConsumers ?? [];

    /// <summary>
    /// Os apps que abrem, devolvem e descartam mensagens da fila de falhas por sequência (o console de
    /// integrações). Os demais só listam a própria.
    /// </summary>
    public static IReadOnlyList<string> DeadLetterOperators => Catalog.Value.DeadLetterOperators ?? [];

    /// <summary>
    /// Os apps que observam o barramento inteiro (o console de integrações, que desenha o mapa do
    /// ecossistema): veem o estado de todo stream e a posição de todo consumidor declarado, nunca o
    /// conteúdo de uma mensagem.
    /// </summary>
    public static IReadOnlyList<string> BusObservers => Catalog.Value.BusObservers ?? [];

    /// <summary>Os apps do ecossistema que aparecem no catálogo (publicando, consumindo ou donos de stream).</summary>
    public static IReadOnlyList<string> Apps =>
        [.. Messages.SelectMany(message => message.Consumers.Append(message.Owner).Concat(message.Senders ?? []))
            .Concat(Streams.Select(stream => stream.Owner))
            .Concat(DurableConsumers.Select(consumer => consumer.App))
            .Where(app => app != PlatformOwner)
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];

    /// <summary>
    /// O nome de cada app para pessoas (<c>sample</c> → <c>Sample</c>), pela seção <c>apps</c> do catálogo.
    /// Todo app de <see cref="Apps"/> tem nome (o CI confere): telas como o mapa do ecossistema mostram tudo que o
    /// catálogo traz sem lista própria para manter.
    /// </summary>
    public static IReadOnlyDictionary<string, string> AppTitles =>
        Catalog.Value.Apps ?? new Dictionary<string, string>(StringComparer.Ordinal);

    /// <summary>O nome do app para pessoas, ou o próprio id se o catálogo não o nomeia.</summary>
    public static string AppTitle(string app) => AppTitles.TryGetValue(app, out var title) ? title : app;

    /// <summary>A mensagem do tipo, ou nulo se o tipo não está no catálogo.</summary>
    public static CatalogMessage? Find(string type) =>
        Messages.FirstOrDefault(message => string.Equals(message.Type, type, StringComparison.Ordinal));

    /// <summary>Os comandos que um app pode pedir (é um dos <see cref="CatalogMessage.Senders"/>).</summary>
    public static IReadOnlyList<CatalogMessage> CommandsSentBy(string app) =>
        [.. Messages.Where(message => message.Kind == CatalogMessage.CommandKind && (message.Senders ?? []).Contains(app, StringComparer.Ordinal))];

    /// <summary>Comandos e fatos compartilhados que um app pode publicar no assunto com o próprio nome.</summary>
    public static IReadOnlyList<CatalogMessage> MessagesSentBy(string app) =>
        [.. Messages.Where(message => (message.Senders ?? []).Contains(app, StringComparer.Ordinal))];

    /// <summary>Os streams que um app cria e mantém na subida.</summary>
    public static IReadOnlyList<StreamDefinition> StreamsOwnedBy(string owner) =>
        [.. Streams.Where(stream => string.Equals(stream.Owner, owner, StringComparison.Ordinal))];

    /// <summary>Um arquivo embutido (<c>schemas/crm/contact.created.v1.json</c>), com <c>/</c> como separador.</summary>
    /// <exception cref="FileNotFoundException">O arquivo não faz parte dos contratos desta versão.</exception>
    public static string ReadResource(string path)
    {
        var assembly = typeof(ContractCatalog).Assembly;
        var wanted = path.Replace('\\', '/');

        // O MSBuild no Windows grava o caminho com '\': compara normalizado.
        var name = assembly.GetManifestResourceNames()
            .FirstOrDefault(candidate => string.Equals(candidate.Replace('\\', '/'), wanted, StringComparison.Ordinal))
            ?? throw new FileNotFoundException($"{path} não está nos contratos embutidos.", path);

        using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static T Read<T>(string path) =>
        JsonSerializer.Deserialize<T>(ReadResource(path), JsonOptions)
        ?? throw new InvalidDataException($"{path} está vazio.");

    private sealed record CatalogFile(
        [property: JsonPropertyName("messages")] IReadOnlyList<CatalogMessage> Messages,
        [property: JsonPropertyName("durableConsumers")] IReadOnlyList<DurableConsumer>? DurableConsumers,
        [property: JsonPropertyName("deadLetterOperators")] IReadOnlyList<string>? DeadLetterOperators = null,
        [property: JsonPropertyName("busObservers")] IReadOnlyList<string>? BusObservers = null,
        [property: JsonPropertyName("apps")] IReadOnlyDictionary<string, string>? Apps = null);

    private sealed record StreamsFile([property: JsonPropertyName("streams")] IReadOnlyList<StreamDefinition> Streams);
}
