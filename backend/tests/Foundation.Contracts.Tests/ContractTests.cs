using System.Text.Json;
using System.Text.Json.Nodes;
using Foundation.Contracts;
using Foundation.Contracts.Refs;

namespace Foundation.Contracts.Tests;

/// <summary>O catálogo, os schemas e os exemplos contam a mesma história, e o que foi publicado só evolui de forma compatível.</summary>
public sealed class ContractTests
{
    private static readonly JsonSerializerOptions DataOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.Never,
    };

    public static TheoryData<string> CatalogTypes => [.. ContractCatalog.Messages.Select(message => message.Type)];

    [Theory]
    [MemberData(nameof(CatalogTypes))]
    public void Every_example_matches_its_schema_and_the_envelope(string type)
    {
        var entry = ContractCatalog.Find(type)!;
        using var example = JsonDocument.Parse(ContractCatalog.ReadResource(entry.Example));

        var violations = ContractSchemas.Validate(example.RootElement);

        Assert.True(violations.Count == 0, string.Join("; ", violations.Select(violation => $"{violation.Location} {violation.Message}")));
        Assert.Equal(type, example.RootElement.GetProperty("type").GetString());
    }

    [Theory]
    [MemberData(nameof(CatalogTypes))]
    public void Every_example_reads_into_its_record_and_writes_back_the_same_fields(string type)
    {
        // O tipo do record sai do nome da mensagem: foundation.sample.contact.created.v1 -> ContactCreatedV1 (sem o "cmd").
        var name = string.Concat(type.Split('.').Skip(2).Where(part => part != "cmd").Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
        // O mesmo nome em dois domínios desempata pelo namespace do domínio.
        var domain = type.Split('.')[1];
        var candidates = typeof(MessageTypes).Assembly.GetExportedTypes().Where(candidate => candidate.Name == name).ToList();
        var record = candidates.Count == 1
            ? candidates[0]
            : Assert.Single(candidates, candidate => candidate.Namespace?.EndsWith($".{domain}", StringComparison.OrdinalIgnoreCase) == true);
        var data = JsonNode.Parse(ContractCatalog.ReadResource(ContractCatalog.Find(type)!.Example))!["data"]!;

        // As mesmas opções da mensageria (CloudEvent.DataAs): JSON da web, nulos escritos.
        var read = data.Deserialize(record, DataOptions);
        var written = JsonSerializer.SerializeToNode(read, record, DataOptions)!.AsObject();

        Assert.All(data.AsObject(), field => Assert.True(SameValue(field.Value, written[field.Key]), $"{name}.{field.Key}"));
    }

    /// <summary>Igual, ou o mesmo instante escrito de outro jeito (<c>Z</c> e <c>+00:00</c>).</summary>
    private static bool SameValue(JsonNode? expected, JsonNode? actual) =>
        JsonNode.DeepEquals(expected, actual)
        || (expected is JsonValue first && actual is JsonValue second
            && first.TryGetValue<DateTimeOffset>(out var left) && second.TryGetValue<DateTimeOffset>(out var right) && left == right);

    [Theory]
    [MemberData(nameof(CatalogTypes))]
    public void Every_message_lands_in_the_stream_the_catalog_says(string type)
    {
        var entry = ContractCatalog.Find(type)!;
        var stream = Assert.Single(ContractCatalog.Streams, candidate => candidate.Name == entry.Stream);
        var subject = Subjects.For(type, "0192f3a4-6b0d-7e11-8a2c-1b2c3d4e5f60");

        Assert.Contains(stream.Subjects, filter => Matches(filter, subject));
        Assert.StartsWith(type + ".", entry.Subject, StringComparison.Ordinal);
    }

    /// <summary>As telas (o mapa do ecossistema na Central) mostram o catálogo pelos nomes daqui, sem lista própria.</summary>
    [Fact]
    public void Every_message_stream_and_app_has_a_name_for_people()
    {
        Assert.All(ContractCatalog.Messages, message => Assert.False(string.IsNullOrWhiteSpace(message.Title), $"{message.Type} sem title"));
        Assert.All(ContractCatalog.Streams, stream => Assert.False(string.IsNullOrWhiteSpace(stream.Title), $"stream {stream.Name} sem title"));
        Assert.All(ContractCatalog.Apps, app => Assert.True(ContractCatalog.AppTitles.ContainsKey(app), $"app {app} sem nome em apps"));
        Assert.Equal("Exemplo", ContractCatalog.AppTitle("sample"));
        Assert.Equal("desconhecido", ContractCatalog.AppTitle("desconhecido"));
    }

    [Fact]
    public void Message_types_are_unique_and_every_schema_is_in_the_catalog()
    {
        Assert.Equal(ContractCatalog.Messages.Count, ContractCatalog.Messages.Select(message => message.Type).Distinct(StringComparer.Ordinal).Count());

        var schemas = Directory.GetFiles(Path.Combine(RepositoryRoot(), "schemas"), "*.json", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(RepositoryRoot(), path).Replace('\\', '/'))
            .Where(path => path != ContractSchemas.EnvelopeSchema);
        Assert.All(schemas, schema => Assert.Contains(ContractCatalog.Messages, message => message.Schema == schema));
    }

    [Fact]
    public void Commands_say_who_may_ask_and_go_to_a_work_queue_keyed_by_the_asker()
    {
        Assert.All(ContractCatalog.Messages, message => Assert.Contains(message.Kind, new[] { CatalogMessage.EventKind, CatalogMessage.CommandKind }));
        var commands = ContractCatalog.Messages.Where(message => message.Kind == CatalogMessage.CommandKind).ToList();
        Assert.NotEmpty(commands);

        Assert.All(commands, command =>
        {
            Assert.NotEmpty(command.Senders!);
            Assert.EndsWith("." + CatalogMessage.SenderKey, command.Subject, StringComparison.Ordinal);
            Assert.Contains(".cmd.", command.Type, StringComparison.Ordinal);
            Assert.Equal("workqueue", ContractCatalog.Streams.Single(stream => stream.Name == command.Stream).Retention);
            // Quem executa é quem consome.
            Assert.Equal([command.Owner], command.Consumers);
        });
        // Fato com senders só no stream da plataforma: cada app conta no assunto com o próprio nome.
        Assert.All(ContractCatalog.Messages.Where(message => message.Kind == CatalogMessage.EventKind && message.Senders is not null), shared =>
        {
            Assert.NotEmpty(shared.Senders!);
            Assert.Equal(ContractCatalog.PlatformOwner, shared.Owner);
            Assert.Equal(ContractCatalog.PlatformOwner, ContractCatalog.Streams.Single(stream => stream.Name == shared.Stream).Owner);
            Assert.EndsWith("." + CatalogMessage.SenderKey, shared.Subject, StringComparison.Ordinal);
        });
        Assert.All(
            ContractCatalog.Messages.Where(message => message.Kind == CatalogMessage.EventKind && message.Owner != ContractCatalog.PlatformOwner),
            message => Assert.Null(message.Senders));
    }

    [Fact]
    public void A_reference_reads_and_writes_app_type_and_id_and_refuses_anything_else()
    {
        var reference = EntityRef.Parse("sample/deal/0192f3a4-5a0c-7d00-8b1b-0a1b2c3d4e60");
        Assert.Equal(("sample", "deal", "0192f3a4-5a0c-7d00-8b1b-0a1b2c3d4e60"), (reference.App, reference.Type, reference.Id));
        Assert.Equal("sample/deal/0192f3a4-5a0c-7d00-8b1b-0a1b2c3d4e60", reference.ToString());
        Assert.Equal(reference, EntityRef.Create("sample", "deal", Guid.Parse("0192f3a4-5a0c-7d00-8b1b-0a1b2c3d4e60")));

        Assert.All(
            ["", "sample/deal", "Sample/deal/1", "sample/deal/1/2", "sample/deal/um id", "sample/deal/a.b", "sample//1"],
            text => Assert.False(EntityRef.TryParse(text, out _), text));
        Assert.Throws<ArgumentException>(() => EntityRef.Create("sample", "Deal", "1"));
    }

    [Fact]
    public void Streams_fit_in_the_jetstream_storage_of_the_server()
    {
        // O JetStream reserva o tamanho máximo de cada stream no armazenamento do servidor (max_file_store de
        // deploy/stack/nats/nats.conf e de nats/test-server.conf, 5 GB). Passou da soma, o stream
        // novo é recusado ("insufficient storage resources") e o app que o cria não sobe.
        const int maxFileStoreMb = 5120;
        var reserved = ContractCatalog.Streams.Sum(stream => stream.MaxBytesMb);
        Assert.True(reserved <= maxFileStoreMb, $"Os streams reservam {reserved} MB, acima dos {maxFileStoreMb} MB do servidor.");
    }

    [Fact]
    public void Streams_never_overlap()
    {
        // O NATS recusa dois streams com assuntos que se cruzam.
        var filters = ContractCatalog.Streams.SelectMany(stream => stream.Subjects.Select(subject => (stream.Name, subject))).ToList();

        foreach (var (name, subject) in filters)
        {
            Assert.DoesNotContain(filters, other => other.Name != name && (Matches(other.subject, subject.Replace(">", "x.y", StringComparison.Ordinal)) || Matches(subject, other.subject.Replace(">", "x.y", StringComparison.Ordinal))));
        }
    }

    [Fact]
    public void A_message_that_breaks_the_contract_is_refused_with_the_location()
    {
        var message = JsonNode.Parse(ContractCatalog.ReadResource("examples/sample/contact.created.v1.json"))!.AsObject();
        message["data"]!.AsObject().Remove("name");
        message["data"]!["phone"] = "11 98888-7777";
        message["source"] = "sample";

        var violations = ContractSchemas.Validate(JsonSerializer.SerializeToElement(message));

        Assert.Contains(violations, violation => violation.Location == "/source");
        Assert.Contains(violations, violation => violation.Location == "/data/phone");
        Assert.Contains(violations, violation => violation.Location == "/data" && violation.Message.Contains("name", StringComparison.Ordinal));
    }

    [Fact]
    public void An_unknown_type_is_refused()
    {
        var message = JsonNode.Parse(ContractCatalog.ReadResource("examples/sample/contact.created.v1.json"))!.AsObject();
        message["type"] = "foundation.sample.contact.inventado.v1";

        var violations = ContractSchemas.Validate(JsonSerializer.SerializeToElement(message));

        Assert.Contains(violations, violation => violation.Location == "/type");
    }

    public static TheoryData<string> PublishedSchemas => [.. Directory.GetFiles(Path.Combine(RepositoryRoot(), "published"), "*.json", SearchOption.AllDirectories)
        .Select(path => Path.GetRelativePath(Path.Combine(RepositoryRoot(), "published"), path).Replace('\\', '/'))];

    /// <summary>
    /// O que já foi publicado (cópia em <c>published/</c>) só muda de forma compatível: nenhum campo some,
    /// nenhum campo novo vira obrigatório, nenhum tipo muda e nenhuma lista de valores encolhe. Mudança que
    /// quebra é versão nova, em arquivo novo.
    /// </summary>
    [Theory]
    [MemberData(nameof(PublishedSchemas))]
    public void Published_versions_only_change_compatibly(string path)
    {
        var published = JsonNode.Parse(File.ReadAllText(Path.Combine(RepositoryRoot(), "published", path)))!.AsObject();
        var currentPath = Path.Combine(RepositoryRoot(), "schemas", path);
        Assert.True(File.Exists(currentPath), $"{path} foi publicado e não pode ser apagado enquanto houver consumidor.");
        var current = JsonNode.Parse(File.ReadAllText(currentPath))!.AsObject();

        var problems = new List<string>();
        CompareObject(published, current, "", problems);

        Assert.True(problems.Count == 0, $"{path}: {string.Join("; ", problems)}");
    }

    private static void CompareObject(JsonObject old, JsonObject now, string at, List<string> problems)
    {
        var oldRequired = Strings(old["required"]);
        var newRequired = Strings(now["required"]);
        problems.AddRange(newRequired.Except(oldRequired).Select(name => $"{at}/{name} passou a ser obrigatório"));

        if (old["properties"] is JsonObject oldProperties)
        {
            var newProperties = now["properties"] as JsonObject ?? [];
            foreach (var (name, oldProperty) in oldProperties)
            {
                if (newProperties[name] is not JsonObject newProperty)
                {
                    problems.Add($"{at}/{name} foi removido");
                    continue;
                }

                var oldTypes = Strings(oldProperty!["type"]);
                var newTypes = Strings(newProperty["type"]);
                if (oldTypes.Except(newTypes).Any())
                {
                    problems.Add($"{at}/{name} mudou de tipo ({string.Join("|", oldTypes)} → {string.Join("|", newTypes)})");
                }

                var oldEnum = Strings(oldProperty["enum"]);
                if (oldEnum.Count > 0 && oldEnum.Except(Strings(newProperty["enum"])).Any())
                {
                    problems.Add($"{at}/{name} perdeu valores da lista");
                }

                if (oldProperty is JsonObject oldChild && oldChild["properties"] is not null)
                {
                    CompareObject(oldChild, newProperty, $"{at}/{name}", problems);
                }
            }
        }
    }

    private static List<string> Strings(JsonNode? node) => node switch
    {
        JsonArray array => [.. array.Select(item => item?.ToJsonString() ?? "null")],
        JsonValue value => [value.ToJsonString()],
        _ => [],
    };

    /// <summary>Casamento de assunto do NATS: <c>*</c> é um token, <c>&gt;</c> é o resto.</summary>
    private static bool Matches(string filter, string subject)
    {
        var filterTokens = filter.Split('.');
        var subjectTokens = subject.Split('.');
        for (var i = 0; i < filterTokens.Length; i++)
        {
            if (filterTokens[i] == ">")
            {
                return subjectTokens.Length > i;
            }

            if (i >= subjectTokens.Length || (filterTokens[i] != "*" && filterTokens[i] != subjectTokens[i]))
            {
                return false;
            }
        }

        return filterTokens.Length == subjectTokens.Length;
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "catalog.json")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Raiz do repositório de contratos não encontrada.");
    }

    [Fact]
    public void Data_fields_list_the_contract_with_required_and_personal_marks()
    {
        var fields = ContractSchemas.DataFields(MessageTypes.SampleContactCreatedV1).ToDictionary(field => field.Name);

        Assert.True(fields["contactId"].Required);
        Assert.False(fields["contactId"].PersonalData);
        Assert.False(fields["email"].Required);
        Assert.True(fields["email"].PersonalData);
        Assert.Throws<ArgumentException>(() => ContractSchemas.DataFields("foundation.nada.v1"));
    }

    [Fact]
    public void Validating_many_messages_at_once_works_from_the_first_call()
    {
        // O executor e a outbox validam em paralelo; a primeira carga de cada schema não pode falhar.
        var examples = ContractCatalog.Messages
            .Select(message => JsonDocument.Parse(ContractCatalog.ReadResource(message.Example)).RootElement.Clone())
            .ToList();

        Parallel.For(0, 200, index => Assert.Empty(ContractSchemas.Validate(examples[index % examples.Count])));
    }
}
