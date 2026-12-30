namespace Foundation.Contracts.Tests;

/// <summary>As permissões do NATS saem do catálogo, e o arquivo gerado está em dia.</summary>
public sealed class NatsPermissionsTests
{
    private const string Generated = "nats/permissions.conf";

    [Fact]
    public void The_permissions_file_is_what_the_catalog_says()
    {
        var path = Path.Combine(RepositoryRoot(), Generated);
        var expected = NatsPermissions.Render();
        var current = File.Exists(path) ? File.ReadAllText(path).ReplaceLineEndings("\n") : null;

        if (current != expected)
        {
            // Reescreve para o commit; no CI o arquivo defasado falha aqui.
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, expected);
        }

        Assert.True(current == expected, $"{Generated} estava defasado e foi reescrito: confira e commite.");
    }

    [Fact]
    public void Every_consumer_of_a_message_has_a_durable_consumer_on_its_stream()
    {
        foreach (var message in ContractCatalog.Messages)
        {
            foreach (var app in message.Consumers)
            {
                Assert.Contains(ContractCatalog.DurableConsumers, consumer => consumer.App == app && consumer.Stream == message.Stream);
            }
        }

        Assert.All(ContractCatalog.DurableConsumers, consumer =>
        {
            Assert.StartsWith(consumer.App + "-", consumer.Name, StringComparison.Ordinal);
            Assert.Contains(ContractCatalog.Streams, stream => stream.Name == consumer.Stream);
            Assert.DoesNotContain('.', consumer.Name);
        });
    }

    [Fact]
    public void An_app_publishes_only_in_its_own_domain_and_consumes_only_by_name()
    {
        var sample = NatsPermissions.For("sample");
        var worker = NatsPermissions.For("worker");

        Assert.Contains("foundation.sample.>", sample.Publish);
        Assert.Contains("foundation.dlq.sample.>", sample.Publish);
        Assert.DoesNotContain("foundation.dlq.worker.>", sample.Publish);
        // Confirma só o que lê pelo próprio consumidor, nunca o do worker.
        Assert.Equal(["$JS.ACK.WORKER.sample-reports.>"], sample.Publish.Where(subject => subject.StartsWith("$JS.ACK.", StringComparison.Ordinal)));

        Assert.DoesNotContain("foundation.sample.>", worker.Publish);
        Assert.DoesNotContain("$JS.API.STREAM.CREATE.SAMPLE", worker.Publish);
        Assert.Contains("$JS.API.CONSUMER.MSG.NEXT.SAMPLE.worker-deliveries-sample", worker.Publish);
        Assert.Contains("$JS.ACK.SAMPLE.worker-deliveries-sample.>", worker.Publish);
        Assert.All([sample, worker], permissions => Assert.Equal(["_INBOX.>"], permissions.Subscribe));
    }

    [Fact]
    public void The_bus_observer_sees_every_stream_and_declared_consumer_but_no_message()
    {
        var worker = NatsPermissions.For("worker");
        var sample = NatsPermissions.For("sample");

        Assert.Equal(["worker"], ContractCatalog.BusObservers);
        Assert.Contains("$JS.API.CONSUMER.INFO.WORKER.sample-reports", worker.Publish);
        // Ver não é ler: nada de consumir ou confirmar pelo consumidor dos outros.
        Assert.DoesNotContain("$JS.API.CONSUMER.MSG.NEXT.WORKER.sample-reports", worker.Publish);
        Assert.DoesNotContain("$JS.ACK.WORKER.sample-reports.>", worker.Publish);
        // Quem não observa não ganha nada além do que já tinha.
        Assert.DoesNotContain("$JS.API.CONSUMER.INFO.REFS.worker-refs", sample.Publish);
    }

    [Fact]
    public void A_command_is_published_only_under_the_name_of_who_asks()
    {
        var sample = NatsPermissions.For("sample");

        Assert.Contains($"{MessageTypes.WorkerReportGenerateV1}.sample", sample.Publish);
        Assert.DoesNotContain("foundation.worker.cmd.>", sample.Publish);
        Assert.Contains("$JS.API.CONSUMER.MSG.NEXT.WORKER.sample-reports", sample.Publish);
        Assert.Contains("$JS.API.CONSUMER.MSG.NEXT.WORKER_CMD.worker-report-commands", NatsPermissions.For("worker").Publish);
    }

    [Fact]
    public void A_shared_fact_is_published_only_under_the_name_of_who_tells_it()
    {
        var sample = NatsPermissions.For("sample");
        var worker = NatsPermissions.For("worker");

        Assert.Contains($"{MessageTypes.RefsEntityChangedV1}.sample", sample.Publish);
        Assert.Contains($"{MessageTypes.RefsEntityDeletedV1}.sample", sample.Publish);
        Assert.DoesNotContain("foundation.refs.>", sample.Publish);
        Assert.DoesNotContain(worker.Publish, subject => subject.StartsWith("foundation.refs.", StringComparison.Ordinal));
        // O stream é da plataforma: todo app o garante na subida.
        Assert.All([sample, worker], permissions => Assert.Contains("$JS.API.STREAM.CREATE.REFS", permissions.Publish));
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
}
