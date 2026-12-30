using System.Text.Json.Nodes;
using Foundation.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Foundation.Persistence;

namespace Foundation.Audit.Tests;

/// <summary>A trilha de auditoria gravada pelo interceptor e lida pelo leitor, contra o Postgres.</summary>
public sealed class AuditTrailTests(AuditDatabase database) : IClassFixture<AuditDatabase>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static TenantContext NewTenant()
    {
        var tenant = new TenantContext();
        tenant.Set(Guid.CreateVersion7());
        return tenant;
    }

    private async Task<IReadOnlyList<AuditEntryResponse>> TrailAsync(TenantContext tenant, AuditQuery query)
    {
        await using var db = database.CreateContext(tenant);
        return (await new AuditReader(db, tenant).ListAsync(query with { PageSize = 100 }, Ct)).Items;
    }

    private Task<IReadOnlyList<AuditEntryResponse>> TrailOfAsync(TenantContext tenant, Deal deal, bool wholeRecord = true) =>
        TrailAsync(tenant, new AuditQuery("deal", deal.Id.ToString(), wholeRecord));

    private async Task<Deal> NewDealAsync(TenantContext tenant, TestActor? actor = null, Action<Deal>? fill = null)
    {
        var deal = new Deal("Peças usinadas") { Value = 10_000m };
        fill?.Invoke(deal);
        await using var db = database.CreateContext(tenant, actor);
        db.Deals.Add(deal);
        await db.SaveChangesAsync(Ct);
        return deal;
    }

    private static AuditChangeResponse Change(AuditEntryResponse entry, string field) =>
        Assert.Single(entry.Changes, change => change.Field == field);

    [Fact]
    public async Task Creating_records_who_when_and_every_filled_field_without_keys_or_stamps()
    {
        var tenant = NewTenant();
        var user = Guid.CreateVersion7();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 25, 12, 0, 0, TimeSpan.Zero));
        var deal = new Deal("Peças usinadas") { Value = 10_000m, OwnerId = user, Status = DealStatus.Open };

        await using (var db = database.CreateContext(tenant, new TestActor { UserId = user }, clock: clock))
        {
            db.Deals.Add(deal);
            await db.SaveChangesAsync(Ct);
        }

        var entry = Assert.Single(await TrailOfAsync(tenant, deal));
        Assert.Equal(AuditOperation.Created, entry.Operation);
        Assert.Equal(("deal", deal.Id.ToString(), "deal", deal.Id.ToString()), (entry.EntityType, entry.EntityId, entry.RootType, entry.RootId));
        Assert.Equal(clock.GetUtcNow(), entry.OccurredAt);
        Assert.Equal(new AuditActorResponse(AuditActorKinds.Person, user, null, null), entry.Actor);

        Assert.Equal("Peças usinadas", Change(entry, "Title").After!.Value.GetString());
        Assert.Null(Change(entry, "Title").Before);
        Assert.Equal(10_000m, Change(entry, "Value").After!.Value.GetDecimal());
        Assert.Equal("Open", Change(entry, "Status").After!.Value.GetString());
        Assert.Equal(user, Change(entry, "OwnerId").After!.Value.GetGuid());

        var fields = entry.Changes.Select(change => change.Field).ToArray();
        Assert.DoesNotContain("Id", fields);
        Assert.DoesNotContain("TenantId", fields);
        Assert.DoesNotContain("CreatedAt", fields);
        Assert.DoesNotContain("UpdatedBy", fields);
        Assert.DoesNotContain("Notes", fields);
        Assert.DoesNotContain("Views", fields);
    }

    [Fact]
    public async Task Changing_records_only_the_fields_that_changed_with_before_and_after()
    {
        var tenant = NewTenant();
        var (first, second) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var deal = await NewDealAsync(tenant, new TestActor { UserId = first }, deal => deal.OwnerId = first);

        await using (var db = database.CreateContext(tenant, new TestActor { UserId = second }))
        {
            var stored = await db.Deals.SingleAsync(row => row.Id == deal.Id, Ct);
            stored.OwnerId = second;
            stored.Value = 11_000m;
            await db.SaveChangesAsync(Ct);
        }

        var trail = await TrailOfAsync(tenant, deal);
        Assert.Equal([AuditOperation.Updated, AuditOperation.Created], trail.Select(entry => entry.Operation));

        var update = trail[0];
        Assert.Equal(second, update.Actor.Id);
        Assert.Equal(["OwnerId", "Value"], update.Changes.Select(change => change.Field).Order());
        Assert.Equal((10_000m, 11_000m), (Change(update, "Value").Before!.Value.GetDecimal(), Change(update, "Value").After!.Value.GetDecimal()));
        Assert.Equal((first, second), (Change(update, "OwnerId").Before!.Value.GetGuid(), Change(update, "OwnerId").After!.Value.GetGuid()));
    }

    [Fact]
    public async Task A_save_that_changes_nothing_worth_auditing_writes_no_line()
    {
        var tenant = NewTenant();
        var deal = await NewDealAsync(tenant);

        await using (var db = database.CreateContext(tenant))
        {
            var stored = await db.Deals.SingleAsync(row => row.Id == deal.Id, Ct);
            stored.Views++;
            stored.Title = "Peças usinadas";
            db.Entry(stored).Property(row => row.Title).IsModified = true;
            await db.SaveChangesAsync(Ct);
        }

        Assert.Equal([AuditOperation.Created], (await TrailOfAsync(tenant, deal)).Select(entry => entry.Operation));
    }

    [Fact]
    public async Task Deleting_keeps_who_did_it_and_a_picture_of_what_was_there()
    {
        var tenant = NewTenant();
        var user = Guid.CreateVersion7();
        var deal = await NewDealAsync(tenant);

        await using (var db = database.CreateContext(tenant, new TestActor { UserId = user }))
        {
            db.Deals.Remove(await db.Deals.SingleAsync(row => row.Id == deal.Id, Ct));
            await db.SaveChangesAsync(Ct);
        }

        await using (var db = database.CreateContext(tenant))
        {
            Assert.False(await db.Deals.AnyAsync(row => row.Id == deal.Id, Ct));
        }

        var deletion = (await TrailOfAsync(tenant, deal))[0];
        Assert.Equal(AuditOperation.Deleted, deletion.Operation);
        Assert.Equal(user, deletion.Actor.Id);
        Assert.Equal("Peças usinadas", Change(deletion, "Title").Before!.Value.GetString());
        Assert.Null(Change(deletion, "Title").After);
        Assert.Equal(10_000m, Change(deletion, "Value").Before!.Value.GetDecimal());

        var deletions = await TrailAsync(tenant, new AuditQuery(Operation: AuditOperation.Deleted));
        Assert.Equal(deal.Id.ToString(), Assert.Single(deletions).EntityId);
    }

    [Fact]
    public async Task A_soft_deleted_record_stays_in_the_database_leaves_the_queries_and_comes_back()
    {
        var tenant = NewTenant();
        var user = Guid.CreateVersion7();
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 26, 9, 0, 0, TimeSpan.Zero));
        var customer = new Customer("Metalúrgica Aurora") { Address = new Address { Street = "Rua A", City = "Joinville" } };
        await using (var db = database.CreateContext(tenant, clock: clock))
        {
            db.Customers.Add(customer);
            await db.SaveChangesAsync(Ct);
        }

        clock.Advance(TimeSpan.FromMinutes(1));
        await using (var db = database.CreateContext(tenant, new TestActor { UserId = user }, clock: clock))
        {
            db.Customers.Remove(await db.Customers.SingleAsync(row => row.Id == customer.Id, Ct));
            await db.SaveChangesAsync(Ct);
        }

        var deletedAt = clock.GetUtcNow();
        clock.Advance(TimeSpan.FromMinutes(1));
        await using (var db = database.CreateContext(tenant, clock: clock))
        {
            Assert.False(await db.Customers.AnyAsync(row => row.Id == customer.Id, Ct));
            var kept = await db.Customers.IgnoreQueryFilters(QueryFilters.DeletedOnly).SingleAsync(row => row.Id == customer.Id, Ct);
            Assert.Equal((deletedAt, user), (kept.DeletedAt, kept.DeletedBy));
            // O valor composto saiu do contexto junto com o dono e voltou com ele.
            Assert.Equal("Joinville", kept.Address!.City);

            db.Restore(kept);
            kept.Name = "Metalúrgica Aurora (voltou)";
            await db.SaveChangesAsync(Ct);
        }

        await using (var db = database.CreateContext(tenant))
        {
            var back = await db.Customers.SingleAsync(row => row.Id == customer.Id, Ct);
            Assert.Equal((null, null), (back.DeletedAt, back.DeletedBy));
        }

        var trail = await TrailAsync(tenant, new AuditQuery("customer", customer.Id.ToString()));
        Assert.Equal([AuditOperation.Restored, AuditOperation.Deleted, AuditOperation.Created], trail.Select(entry => entry.Operation));

        var deletion = trail[1];
        Assert.Equal(user, deletion.Actor.Id);
        Assert.Equal("Metalúrgica Aurora", Change(deletion, "Name").Before!.Value.GetString());
        Assert.Null(Change(deletion, "Name").After);
        Assert.DoesNotContain(deletion.Changes, change => change.Field is "DeletedAt" or "DeletedBy");
        // A restauração conta só o que mudou para ele voltar, sem as marcas da exclusão.
        Assert.Equal("Metalúrgica Aurora (voltou)", Assert.Single(trail[0].Changes).After!.Value.GetString());
    }

    [Fact]
    public async Task A_soft_deleted_record_of_another_company_stays_hidden_even_when_asking_for_the_deleted()
    {
        var tenant = NewTenant();
        var customer = new Customer("Usinagem Sul");
        await using (var db = database.CreateContext(tenant))
        {
            db.Customers.Add(customer);
            await db.SaveChangesAsync(Ct);
            db.Customers.Remove(customer);
            await db.SaveChangesAsync(Ct);
        }

        await using var other = database.CreateContext(NewTenant());
        Assert.False(await other.Customers.IgnoreQueryFilters(QueryFilters.DeletedOnly).AnyAsync(row => row.Id == customer.Id, Ct));
    }

    [Fact]
    public async Task A_purged_record_leaves_the_database_for_real()
    {
        var tenant = NewTenant();
        var customer = new Customer("Duplicada");
        await using (var db = database.CreateContext(tenant))
        {
            db.Customers.Add(customer);
            await db.SaveChangesAsync(Ct);
        }

        var deletions = new SoftDeleteScope();
        await using (var db = database.CreateContext(tenant, deletions: deletions))
        {
            var row = await db.Customers.SingleAsync(candidate => candidate.Id == customer.Id, Ct);
            deletions.Purge(row);
            db.Customers.Remove(row);
            await db.SaveChangesAsync(Ct);
        }

        await using (var db = database.CreateContext(tenant))
        {
            Assert.False(await db.Customers.IgnoreQueryFilters(QueryFilters.DeletedOnly).AnyAsync(row => row.Id == customer.Id, Ct));
        }

        var trail = await TrailAsync(tenant, new AuditQuery("customer", customer.Id.ToString()));
        Assert.Equal(AuditOperation.Deleted, trail[0].Operation);
        Assert.Equal("Duplicada", Change(trail[0], "Name").Before!.Value.GetString());
    }

    [Fact]
    public async Task A_sensitive_field_says_it_changed_and_never_its_value()
    {
        var tenant = NewTenant();
        var deal = await NewDealAsync(tenant, fill: deal =>
        {
            deal.ApiToken = "segredo-1";
            deal.Pin = "1234";
        });

        await using (var db = database.CreateContext(tenant))
        {
            var stored = await db.Deals.SingleAsync(row => row.Id == deal.Id, Ct);
            stored.ApiToken = "segredo-2";
            await db.SaveChangesAsync(Ct);
        }

        var trail = await TrailOfAsync(tenant, deal);
        foreach (var change in new[] { Change(trail[0], "ApiToken"), Change(trail[1], "ApiToken"), Change(trail[1], "Pin") })
        {
            Assert.True(change.Masked);
            Assert.Null(change.Before);
            Assert.Null(change.After);
        }

        await using var raw = database.CreateContext(tenant);
        var stored2 = await raw.AuditEntries.Where(entry => entry.TenantId == tenant.TenantId).Select(entry => entry.Changes).ToListAsync(Ct);
        Assert.DoesNotContain(stored2, json => json.Contains("segredo", StringComparison.Ordinal) || json.Contains("1234", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_unfolded_value_records_each_part_that_changed_and_keeps_a_list_whole()
    {
        var tenant = NewTenant();
        var terms = new DealTerms(
            1.3m,
            new DealFreight("CIF", 5),
            [new PriceRow("Aço", 10m), new PriceRow("Inox", 30m)],
            new Dictionary<string, double> { ["corte"] = 1.5, ["dobra"] = 2 });
        var deal = await NewDealAsync(tenant, fill: row => row.Terms = terms);

        await using (var db = database.CreateContext(tenant))
        {
            var stored = await db.Deals.SingleAsync(row => row.Id == deal.Id, Ct);
            stored.Terms = terms with
            {
                Freight = new DealFreight("CIF", 8),
                Prices = [new PriceRow("Aço", 12m), new PriceRow("Inox", 30m)],
                Options = new Dictionary<string, double> { ["corte"] = 1.5, ["dobra"] = 2.5 },
            };
            await db.SaveChangesAsync(Ct);
        }

        var trail = await TrailOfAsync(tenant, deal);

        // Só o que mudou, pelo caminho; a margem e o modo do frete, iguais, não entram.
        var updated = trail[0];
        Assert.Equal(["Terms.Freight.Days", "Terms.Prices", "Terms.Options.Dobra"], updated.Changes.Select(change => change.Field));
        Assert.Equal((5, 8), (Change(updated, "Terms.Freight.Days").Before!.Value.GetInt32(), Change(updated, "Terms.Freight.Days").After!.Value.GetInt32()));
        Assert.Equal(2, Change(updated, "Terms.Prices").After!.Value.GetArrayLength());
        Assert.Equal(12m, Change(updated, "Terms.Prices").After!.Value[0].GetProperty("price").GetDecimal());

        // Na criação, cada parte preenchida é um campo, e não há o valor inteiro repetido.
        var created = trail[1];
        Assert.Equal(1.3m, Change(created, "Terms.Margin").After!.Value.GetDecimal());
        Assert.Equal("CIF", Change(created, "Terms.Freight.Mode").After!.Value.GetString());
        Assert.DoesNotContain(created.Changes, change => change.Field == "Terms");
    }

    [Fact]
    public async Task A_list_of_named_items_says_which_item_changed_and_what_in_it()
    {
        static RouteStage Step(string name, int days, params RouteStage[] steps) => new(name, days, steps);
        var tenant = NewTenant();
        var deal = await NewDealAsync(tenant, fill: row => row.Route =
            [Step("Usinagem", 5, Step("Comprar", 1), Step("Fazer", 4)), Step("Corte 2.5", 1), Step("Expedir", 1)]);

        async Task<AuditEntryResponse> ChangeAsync(params RouteStage[] route)
        {
            await using var db = database.CreateContext(tenant);
            (await db.Deals.SingleAsync(row => row.Id == deal.Id, Ct)).Route = route;
            await db.SaveChangesAsync(Ct);
            return (await TrailOfAsync(tenant, deal))[0];
        }

        var changed = await ChangeAsync(Step("Pintura", 3), Step("Usinagem", 5, Step("Comprar", 2), Step("Fazer", 4)), Step("Corte 2.5", 2));

        // O que mudou diz o caminho pelo nome; o que entrou e o que saiu vão inteiros.
        Assert.Equal(["Route.Usinagem.Steps.Comprar.Days", "Route.Corte 2\u20245.Days", "Route.Expedir", "Route.Pintura"], changed.Changes.Select(change => change.Field));
        Assert.Null(Change(changed, "Route.Pintura").Before);
        Assert.Equal(3, Change(changed, "Route.Pintura").After!.Value.GetProperty("days").GetInt32());
        Assert.Null(Change(changed, "Route.Expedir").After);

        // Só a ordem mudou: os nomes, na ordem de antes e na de agora.
        var moved = await ChangeAsync(Step("Corte 2.5", 2), Step("Pintura", 3), Step("Usinagem", 5, Step("Comprar", 2), Step("Fazer", 4)));
        Assert.Equal("Corte 2.5", Change(moved, "Route").After!.Value[0].GetString());

        // Nome repetido não identifica: a lista entra inteira.
        var repeated = await ChangeAsync(Step("Pintura", 3), Step("Pintura", 4));
        Assert.Equal(2, Assert.Single(repeated.Changes, change => change.Field == "Route").After!.Value.GetArrayLength());
    }

    [Fact]
    public async Task A_part_of_a_part_climbs_to_the_record_at_the_top_while_its_owner_is_loaded()
    {
        var tenant = NewTenant();
        var deal = await NewDealAsync(tenant);
        var document = new DealDocument(deal.Id, "desenho.pdf");
        var page = new DocumentPage(document.Id, "Página 1");
        await using (var db = database.CreateContext(tenant))
        {
            db.AddRange(document, page);
            await db.SaveChangesAsync(Ct);
        }

        // Dono e parte saindo juntos também contam como carregados.
        await using (var db = database.CreateContext(tenant))
        {
            db.RemoveRange(await db.Set<DocumentPage>().SingleAsync(item => item.Id == page.Id, Ct), await db.Set<DealDocument>().SingleAsync(item => item.Id == document.Id, Ct));
            await db.SaveChangesAsync(Ct);
        }

        var pages = (await TrailOfAsync(tenant, deal)).Where(entry => entry.EntityType == "document-page").ToList();
        Assert.Equal([AuditOperation.Created, AuditOperation.Deleted], pages.Select(entry => entry.Operation).Order());

        // Sem o dono carregado, a linha fica no dono direto: nada some e nada vai ao banco para descobrir.
        var loose = new DocumentPage(document.Id, "Página 2");
        await using (var db = database.CreateContext(tenant))
        {
            db.Add(loose);
            await db.SaveChangesAsync(Ct);
        }

        var line = Assert.Single(await TrailAsync(tenant, new AuditQuery("document-page", loose.Id.ToString())));
        Assert.Equal(document.Id.ToString(), line.RootId);
    }

    [Fact]
    public async Task A_record_that_points_by_a_text_reference_belongs_to_whatever_it_names()
    {
        var tenant = NewTenant();
        var customer = new Customer("Silva");
        var deal = await NewDealAsync(tenant);
        var loose = new Comment("other-app/1", "de fora");
        await using (var db = database.CreateContext(tenant))
        {
            db.Customers.Add(customer);
            db.Comments.AddRange(new Comment($"deal/{deal.Id}", "na venda"), new Comment($"customer/{customer.Id}", "no cliente"), loose);
            await db.SaveChangesAsync(Ct);
        }

        var onDeal = Assert.Single(await TrailOfAsync(tenant, deal), entry => entry.EntityType == "comment");
        Assert.Equal("na venda", onDeal.EntityLabel);
        // A referência é o endereço, não um campo.
        Assert.Equal([nameof(Comment.Body)], onDeal.Changes.Select(change => change.Field));
        var onCustomer = await TrailAsync(tenant, new AuditQuery("customer", customer.Id.ToString()));
        Assert.Equal("no cliente", Assert.Single(onCustomer, entry => entry.EntityType == "comment").EntityLabel);

        // A que não é de um registro daqui é a própria raiz: não some.
        var alone = Assert.Single(await TrailAsync(tenant, new AuditQuery("comment", loose.Id.ToString())));
        Assert.Equal(("comment", loose.Id.ToString()), (alone.RootType, alone.RootId));
    }

    [Fact]
    public async Task What_belongs_to_a_record_shows_in_its_trail_under_the_stable_name()
    {
        var tenant = NewTenant();
        var deal = await NewDealAsync(tenant);
        var document = new DealDocument(deal.Id, "proposta.pdf");

        await using (var db = database.CreateContext(tenant))
        {
            db.Documents.Add(document);
            await db.SaveChangesAsync(Ct);
        }

        await using (var db = database.CreateContext(tenant))
        {
            db.Documents.Remove(await db.Documents.SingleAsync(row => row.Id == document.Id, Ct));
            await db.SaveChangesAsync(Ct);
        }

        var whole = await TrailOfAsync(tenant, deal);
        Assert.Equal(
            [("document", AuditOperation.Deleted), ("document", AuditOperation.Created), ("deal", AuditOperation.Created)],
            whole.Select(entry => (entry.EntityType, entry.Operation)));
        Assert.All(whole, entry => Assert.Equal(("deal", deal.Id.ToString()), (entry.RootType, entry.RootId)));
        Assert.Equal(document.Id.ToString(), whole[0].EntityId);

        Assert.Equal(["deal"], (await TrailOfAsync(tenant, deal, wholeRecord: false)).Select(entry => entry.EntityType));
        Assert.Equal(2, (await TrailAsync(tenant, new AuditQuery("document", document.Id.ToString()))).Count);
    }

    [Fact]
    public async Task A_composite_value_and_a_list_line_are_changes_of_their_owner()
    {
        var tenant = NewTenant();
        var deal = await NewDealAsync(tenant, fill: deal =>
        {
            deal.Address = new Address { Street = "Rua A", City = "Joinville" };
            deal.Items.Add(new DealItem { Name = "Eixo", Quantity = 2 });
        });

        await using (var db = database.CreateContext(tenant))
        {
            var stored = await db.Deals.SingleAsync(row => row.Id == deal.Id, Ct);
            stored.Address!.City = "Curitiba";
            stored.Items[0].Quantity = 5;
            await db.SaveChangesAsync(Ct);
        }

        var trail = await TrailOfAsync(tenant, deal);
        Assert.Equal(2, trail.Count);

        var created = trail[1];
        Assert.Equal("Joinville", Change(created, "Address.City").After!.Value.GetString());
        Assert.Equal("Eixo", Change(created, "Items").After!.Value.GetProperty("Name").GetString());

        var updated = trail[0];
        Assert.Equal(["Address.City", "Items"], updated.Changes.Select(change => change.Field).Order());
        Assert.Equal(("Joinville", "Curitiba"), (Change(updated, "Address.City").Before!.Value.GetString(), Change(updated, "Address.City").After!.Value.GetString()));
        Assert.Equal((2, 5), (Change(updated, "Items").Before!.Value.GetProperty("Quantity").GetInt32(), Change(updated, "Items").After!.Value.GetProperty("Quantity").GetInt32()));
    }

    [Fact]
    public async Task Queues_and_projections_stay_out_of_the_trail()
    {
        var tenant = NewTenant();
        await using (var db = database.CreateContext(tenant))
        {
            db.Queue.Add(new QueueItem("trabalho"));
            db.Projections.Add(new Projection("cópia de outro app"));
            await db.SaveChangesAsync(Ct);
        }

        Assert.Empty(await TrailAsync(tenant, new AuditQuery()));
    }

    [Fact]
    public async Task The_scope_says_who_acts_when_it_is_not_the_person_on_screen()
    {
        var tenant = NewTenant();
        var owner = Guid.CreateVersion7();
        var scope = new AuditScope();
        var deal = new Deal("Venda da rotina");

        await using (var db = database.CreateContext(tenant, scope: scope))
        {
            using (scope.ActAs(new AuditActor(AuditActorKinds.Agent, owner, "Ana", "assistant")))
            {
                db.Deals.Add(deal);
                await db.SaveChangesAsync(Ct);
            }

            deal.Title = "Venda corrigida pelo sistema";
            await db.SaveChangesAsync(Ct);
        }

        var trail = await TrailOfAsync(tenant, deal);
        Assert.Equal(new AuditActorResponse(AuditActorKinds.Agent, owner, "Ana", "assistant"), trail[1].Actor);
        Assert.Equal(new AuditActorResponse(AuditActorKinds.System, null, null, null), trail[0].Actor);
        Assert.Equal(owner, Assert.Single(await TrailAsync(tenant, new AuditQuery(ActorId: owner))).Actor.Id);
    }

    [Fact]
    public async Task The_person_goes_with_the_name_the_app_knows_asked_once_per_scope()
    {
        var tenant = NewTenant();
        var ana = Guid.CreateVersion7();
        var stranger = Guid.CreateVersion7();
        var names = new TestNames(new() { [ana] = "Ana Souza" });
        var deal = new Deal("Venda da Ana");

        await using (var db = database.CreateContext(tenant, new TestActor { UserId = ana }, names: names))
        {
            db.Deals.Add(deal);
            await db.SaveChangesAsync(Ct);
            deal.Value = 11_000m;
            await db.SaveChangesAsync(Ct);
        }

        var other = await NewDealAsync(tenant, new TestActor { UserId = stranger });

        Assert.All(await TrailOfAsync(tenant, deal), entry => Assert.Equal(new AuditActorResponse(AuditActorKinds.Person, ana, "Ana Souza", null), entry.Actor));
        Assert.Equal(1, names.Asked);
        // Sem quem diga o nome, a linha fica com o id.
        Assert.Equal(new AuditActorResponse(AuditActorKinds.Person, stranger, null, null), Assert.Single(await TrailOfAsync(tenant, other)).Actor);
    }

    [Fact]
    public async Task An_agent_or_another_app_goes_with_its_own_name_and_the_person_it_acts_for()
    {
        var tenant = NewTenant();
        var ana = Guid.CreateVersion7();
        var names = new TestNames(new() { [ana] = "Ana Souza" });
        var actors = new ActorScope([]);
        var deal = new Deal("Venda mexida por três");

        await using (var db = database.CreateContext(tenant, new TestActor { UserId = ana }, names: names, actors: actors))
        {
            db.Deals.Add(deal);
            using (actors.Assume(new ActorStamp(ActorKinds.Agent, ana, Origin: "Agente")))
            {
                await db.SaveChangesAsync(Ct);
            }

            // Outro app, em nome da empresa: sem pessoa.
            deal.Value = 11_000m;
            using (actors.Assume(new ActorStamp(ActorKinds.Integration, Origin: "orcamentos")))
            {
                await db.SaveChangesAsync(Ct);
            }

            // O worker reagindo ao que a pessoa fez: do sistema, com ela como causa.
            deal.Value = 11_500m;
            using (actors.Assume(ActorStamp.Person(ana).AsCause()))
            {
                await db.SaveChangesAsync(Ct);
            }

            deal.Value = 12_000m;
            await db.SaveChangesAsync(Ct);
        }

        var trail = await TrailOfAsync(tenant, deal);
        Assert.Equal(
            [
                new AuditActorResponse(AuditActorKinds.Person, ana, "Ana Souza", null),
                new AuditActorResponse(AuditActorKinds.System, ana, "Ana Souza", null),
                new AuditActorResponse(AuditActorKinds.Integration, null, null, "orcamentos"),
                new AuditActorResponse(AuditActorKinds.Agent, ana, "Ana Souza", "Agente"),
            ],
            trail.Select(entry => entry.Actor));
    }

    [Fact]
    public async Task A_save_that_fails_and_is_tried_again_records_the_change_once()
    {
        var tenant = NewTenant();
        var deal = new Deal(null!);

        await using (var db = database.CreateContext(tenant))
        {
            db.Deals.Add(deal);
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync(Ct));
            Assert.DoesNotContain(db.ChangeTracker.Entries<AuditEntry>(), entry => entry.State == EntityState.Added);

            deal.Title = "Venda que entrou na segunda tentativa";
            await db.SaveChangesAsync(Ct);
        }

        var created = Assert.Single(await TrailOfAsync(tenant, deal));
        Assert.Equal(AuditOperation.Created, created.Operation);
    }

    [Fact]
    public async Task A_bulk_load_keeps_one_line_per_record_without_fields_and_off_keeps_nothing()
    {
        var tenant = NewTenant();
        var scope = new AuditScope();
        var (summarized, silent) = (new Deal("Carga"), new Deal("Projeção refeita"));

        await using (var db = database.CreateContext(tenant, scope: scope))
        {
            using (scope.Use(AuditMode.Summary))
            {
                db.Deals.Add(summarized);
                await db.SaveChangesAsync(Ct);
            }

            using (scope.Use(AuditMode.Off))
            {
                db.Deals.Add(silent);
                await db.SaveChangesAsync(Ct);
            }
        }

        var entry = Assert.Single(await TrailOfAsync(tenant, summarized));
        Assert.Equal(AuditOperation.Created, entry.Operation);
        Assert.Empty(entry.Changes);
        Assert.Empty(await TrailOfAsync(tenant, silent));
    }

    [Fact]
    public async Task A_recorded_line_cannot_be_changed_or_removed()
    {
        var tenant = NewTenant();
        var deal = await NewDealAsync(tenant);

        await using var db = database.CreateContext(tenant);
        var entry = await db.AuditEntries.SingleAsync(row => row.EntityId == deal.Id.ToString(), Ct);
        db.AuditEntries.Remove(entry);

        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync(Ct));
    }

    [Fact]
    public async Task An_action_that_changes_no_data_enters_with_the_reason_and_the_details()
    {
        var tenant = NewTenant();
        var user = Guid.CreateVersion7();
        var deal = await NewDealAsync(tenant);
        var settings = Options.Create(AuditDatabase.AppOptions());
        var actor = new TestActor { UserId = user };

        await using (var db = database.CreateContext(tenant, actor))
        {
            var trail = new AuditTrail(db, settings, new AuditScope(), new CurrentActorAuditProvider(actor), tenant, TimeProvider.System);
            trail.Record<Deal>("deal.exported", deal.Id, "pedido do cliente", new { rows = 12 });
            await db.SaveChangesAsync(Ct);
        }

        var action = (await TrailOfAsync(tenant, deal))[0];
        Assert.Equal((AuditOperation.Action, "deal.exported", "pedido do cliente"), (action.Operation, action.Action, action.Reason));
        Assert.Equal(12, action.Details!.Value.GetProperty("rows").GetInt32());
        Assert.Equal(user, action.Actor.Id);
        Assert.Empty(action.Changes);
    }

    [Fact]
    public async Task An_action_on_a_loaded_record_carries_its_name_and_the_search_finds_it()
    {
        var tenant = NewTenant();
        var deal = await NewDealAsync(tenant);
        var settings = Options.Create(AuditDatabase.AppOptions());

        await using (var db = database.CreateContext(tenant))
        {
            var trail = new AuditTrail(db, settings, new AuditScope(), new CurrentActorAuditProvider(new TestActor()), tenant, TimeProvider.System, new AuditModel(settings));
            var loaded = await db.Deals.SingleAsync(candidate => candidate.Id == deal.Id, Ct);
            trail.Record<Deal>("deal.resumed", loaded.Id, "voltou a responder");
            // Fora do contexto não há o que consultar: fica o id.
            trail.Record<Deal>("deal.exported", Guid.CreateVersion7());
            await db.SaveChangesAsync(Ct);
        }

        var found = Assert.Single(await TrailAsync(tenant, new AuditQuery { Operation = AuditOperation.Action, Search = "usinadas" }));
        Assert.Equal(("deal.resumed", "Peças usinadas"), (found.Action, found.EntityLabel));
    }

    [Fact]
    public async Task A_readable_key_names_the_record_and_a_private_column_can_stay_out()
    {
        var tenant = NewTenant();
        var deal = await NewDealAsync(tenant);
        await using (var db = database.CreateContext(tenant))
        {
            var secret = new DealSecret { DealId = deal.Id, Slot = "webhook" };
            db.Add(secret);
            await db.SaveChangesAsync(Ct);
            secret.See("resposta");
            await db.SaveChangesAsync(Ct);
            secret.Turn = 1;
            await db.SaveChangesAsync(Ct);
        }

        var lines = (await TrailOfAsync(tenant, deal)).Where(line => line.EntityType == "deal-secret").ToList();
        Assert.Equal([AuditOperation.Updated, AuditOperation.Created], lines.Select(line => line.Operation));
        Assert.All(lines, line => Assert.Equal("webhook", line.EntityLabel));
        Assert.DoesNotContain(lines.SelectMany(line => line.Changes), change => change.Field is "_seen" or nameof(DealSecret.Slot));
    }

    [Fact]
    public async Task A_document_outside_the_database_enters_field_by_field_under_its_root()
    {
        var tenant = NewTenant();
        var deal = await NewDealAsync(tenant);
        var settings = Options.Create(AuditDatabase.AppOptions());
        var page = new AuditDocument("page", "servicos/usinagem.md", "Usinagem", "deal", deal.Id.ToString());
        var before = JsonNode.Parse("""{"title":"Usinagem","seo":{"title":"A","noindex":false},"steps":[{"name":"Corte","days":2}],"blocks":[{"kind":"hero"},{"kind":"text","body":"X"}],"api_token":"a"}""")!.AsObject();
        var after = JsonNode.Parse("""{"title":"Usinagem CNC","seo":{"title":"A","noindex":true},"steps":[{"name":"Corte","days":3}],"blocks":[{"kind":"hero"},{"kind":"text","body":"Y"},{"kind":"faq"}],"api_token":"b"}""")!.AsObject();

        await using (var db = database.CreateContext(tenant))
        {
            var trail = new AuditTrail(db, settings, new AuditScope(), new CurrentActorAuditProvider(new TestActor()), tenant, TimeProvider.System, new AuditModel(settings));
            trail.RecordDocument(page, before, after, "title", "name");
            trail.RecordDocument(page, after, after);
            await db.SaveChangesAsync(Ct);
            var moved = after.DeepClone().AsObject();
            moved["blocks"]!.AsArray()[1]!["body"] = "Z";
            trail.RecordDocument(page with { EntityId = "blocos.md" }, after, moved);
            moved["blocks"]!.AsArray().Insert(0, new JsonObject { ["kind"] = "novo" });
            trail.RecordDocument(page with { EntityId = "entrou.md" }, after, JsonNode.Parse("""{"blocks":[{"kind":"novo"},{"kind":"hero"},{"kind":"text","body":"Y"},{"kind":"faq"}]}""")!.AsObject());
            await db.SaveChangesAsync(Ct);
            trail.RecordDocument(page with { EntityId = "novo.md" }, null, after);
            await db.SaveChangesAsync(Ct);
        }

        var lines = (await TrailOfAsync(tenant, deal)).Where(line => line.EntityType == "page").ToList();
        var byId = lines.ToDictionary(line => line.EntityId);
        Assert.Equal(AuditOperation.Created, byId["novo.md"].Operation);
        var line = byId["servicos/usinagem.md"];
        Assert.Equal((AuditOperation.Updated, "Usinagem"), (line.Operation, line.EntityLabel));
        // Lista sem nome: o bloco que mudou no lugar, e o que entrou, pela posição.
        Assert.Equal(["blocks.2.Body"], byId["blocos.md"].Changes.Select(change => change.Field));
        Assert.Contains(byId["entrou.md"].Changes, change => change is { Field: "blocks.1", Before: null });
        Assert.Equal(["title", "seo.Noindex", "steps.Corte.Days", "blocks", "api_token"], line.Changes.Select(change => change.Field));
        Assert.True(Change(line, "api_token").Masked);
        Assert.Equal("Usinagem CNC", Change(line, "title").After!.Value.GetString());
    }

    [Fact]
    public async Task The_trail_filters_by_field_and_period_and_never_crosses_companies()
    {
        var (tenant, other) = (NewTenant(), NewTenant());
        var clock = new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero));
        var deal = new Deal("Venda") { Value = 100m };

        await using (var db = database.CreateContext(tenant, clock: clock))
        {
            db.Deals.Add(deal);
            await db.SaveChangesAsync(Ct);

            clock.Advance(TimeSpan.FromDays(1));
            deal.Value = 200m;
            await db.SaveChangesAsync(Ct);

            clock.Advance(TimeSpan.FromDays(1));
            deal.Notes = "ligar na sexta";
            await db.SaveChangesAsync(Ct);
        }

        var query = new AuditQuery("deal", deal.Id.ToString());
        Assert.Equal(3, (await TrailAsync(tenant, query)).Count);
        Assert.Equal(2, (await TrailAsync(tenant, query with { Field = "Value" })).Count);
        Assert.Equal(AuditOperation.Updated, Assert.Single(await TrailAsync(tenant, query with { Field = "Notes" })).Operation);

        var secondDay = new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero);
        var middle = Assert.Single(await TrailAsync(tenant, query with { From = secondDay, To = secondDay.AddDays(1) }));
        Assert.Equal(200m, Change(middle, "Value").After!.Value.GetDecimal());

        Assert.Empty(await TrailAsync(other, query));
        Assert.Empty(await TrailAsync(new TenantContext(), query));
    }

    [Fact]
    public async Task The_trail_comes_in_slices_from_a_cursor_without_repeating_or_skipping()
    {
        var tenant = NewTenant();
        var deal = await NewDealAsync(tenant);
        // Uma gravação com três linhas (a venda e dois arquivos) e mais duas, soltas.
        await using (var db = database.CreateContext(tenant))
        {
            var tracked = await db.Deals.SingleAsync(row => row.Id == deal.Id, Ct);
            tracked.Value = 11_000m;
            db.Documents.Add(new DealDocument(deal.Id, "proposta.pdf"));
            db.Documents.Add(new DealDocument(deal.Id, "desenho.pdf"));
            await db.SaveChangesAsync(Ct);
        }

        var all = await TrailOfAsync(tenant, deal);
        Assert.Equal(4, all.Count);

        var seen = new List<Guid>();
        string? cursor = null;
        var slices = 0;
        do
        {
            await using var db = database.CreateContext(tenant);
            var slice = await new AuditReader(db, tenant).ReadAsync(new AuditQuery("deal", deal.Id.ToString()), cursor, limit: 3, Ct);
            seen.AddRange(slice.Items.Select(entry => entry.Id));
            cursor = slice.Next;
            slices++;
        }
        while (cursor is not null);

        Assert.Equal(2, slices);
        Assert.Equal(all.Select(entry => entry.Id).Order(), seen.Order());
        Assert.Equal(seen.Count, seen.Distinct().Count());

        // Cursor que não se lê vale como o começo, sem erro.
        await using var again = database.CreateContext(tenant);
        Assert.Equal(4, (await new AuditReader(again, tenant).ReadAsync(new AuditQuery("deal", deal.Id.ToString()), "lixo", 10, Ct)).Items.Count);
    }

    [Fact]
    public async Task Each_line_carries_the_name_the_record_had_and_the_search_finds_it()
    {
        var tenant = NewTenant();
        var deal = await NewDealAsync(tenant, fill: row => row.Title = "Flanges 200");
        var document = new DealDocument(deal.Id, "proposta_50%.pdf");
        await using (var db = database.CreateContext(tenant))
        {
            db.Documents.Add(document);
            await db.SaveChangesAsync(Ct);
        }

        // O nome some com o registro; a linha da exclusão ainda diz qual era.
        await using (var db = database.CreateContext(tenant))
        {
            db.Documents.Remove(await db.Documents.SingleAsync(row => row.Id == document.Id, Ct));
            await db.SaveChangesAsync(Ct);
        }

        var trail = await TrailOfAsync(tenant, deal);
        Assert.Equal("Flanges 200", Assert.Single(trail, entry => entry.EntityType == "deal").EntityLabel);
        Assert.All(trail.Where(entry => entry.EntityType == "document"), entry => Assert.Equal("proposta_50%.pdf", entry.EntityLabel));

        Assert.Equal(2, (await TrailAsync(tenant, new AuditQuery { Search = "PROPOSTA" })).Count);
        // O que a pessoa digita é texto, não padrão: "%" e "_" valem por eles mesmos.
        Assert.Equal(2, (await TrailAsync(tenant, new AuditQuery { Search = "50%" })).Count);
        Assert.Empty(await TrailAsync(tenant, new AuditQuery { Search = "5_%" }));
    }

    [Fact]
    public async Task The_summary_counts_by_type_and_by_who_and_the_parts_filter_the_tabs()
    {
        var tenant = NewTenant();
        var ana = new TestActor { UserId = Guid.CreateVersion7() };
        var deal = await NewDealAsync(tenant, ana);
        await using (var db = database.CreateContext(tenant))
        {
            db.Documents.Add(new DealDocument(deal.Id, "proposta.pdf"));
            db.Documents.Add(new DealDocument(deal.Id, "desenho.pdf"));
            await db.SaveChangesAsync(Ct);
        }

        await NewDealAsync(tenant);

        await using var read = database.CreateContext(tenant);
        var reader = new AuditReader(read, tenant);
        var ofDeal = await reader.SummarizeAsync(new AuditQuery("deal", deal.Id.ToString()), Ct);
        Assert.Equal(3, ofDeal.Total);
        Assert.Equal([("document", 2), ("deal", 1)], ofDeal.Types.Select(type => (type.EntityType, type.Count)));
        Assert.Equal(1, Assert.Single(ofDeal.Actors, actor => actor.Actor.Id == ana.UserId).Count);
        Assert.NotNull(ofDeal.First);

        var files = await reader.ReadAsync(new AuditQuery("deal", deal.Id.ToString()) { PartTypes = ["document"] }, null, 10, Ct);
        Assert.Equal(2, files.Items.Count);

        // Da empresa inteira, o resumo olha um período, nunca a trilha toda.
        var company = await reader.SummarizeAsync(new AuditQuery(), Ct);
        Assert.Equal(4, company.Total);
        var old = await reader.SummarizeAsync(new AuditQuery(To: DateTimeOffset.UtcNow.AddDays(-1)), Ct);
        Assert.Equal(0, old.Total);

        // Outra empresa não vê nada.
        var stranger = NewTenant();
        await using var other = database.CreateContext(stranger);
        Assert.Equal(0, (await new AuditReader(other, stranger).SummarizeAsync(new AuditQuery("deal", deal.Id.ToString()), Ct)).Total);
    }

    private static AuditReader Reader(TestDbContext db, TenantContext tenant, IAuditPersonNames? names = null)
    {
        var settings = Microsoft.Extensions.Options.Options.Create(AuditDatabase.AppOptions());
        return new AuditReader(db, tenant, TimeProvider.System, new AuditReferences(db, new AuditModel(settings), tenant, names is null ? [] : [names]));
    }

    [Fact]
    public async Task A_row_that_only_joins_two_records_is_named_after_the_other_one_when_it_enters_and_when_it_leaves()
    {
        var tenant = NewTenant();
        var silva = new Customer("Metalúrgica Silva");
        await using (var db = database.CreateContext(tenant))
        {
            db.Customers.Add(silva);
            await db.SaveChangesAsync(Ct);
        }

        var deal = await NewDealAsync(tenant);
        await using (var db = database.CreateContext(tenant))
        {
            db.Followers.Add(new DealFollower(deal.Id, silva.Id));
            await db.SaveChangesAsync(Ct);
            db.Followers.Remove(await db.Followers.SingleAsync(row => row.DealId == deal.Id, Ct));
            await db.SaveChangesAsync(Ct);
        }

        await using var read = database.CreateContext(tenant);
        var trail = (await Reader(read, tenant, new TestNames([])).ReadAsync(new AuditQuery("deal", deal.Id.ToString()), null, 50, Ct)).Items;

        var rows = trail.Where(entry => entry.EntityType == "deal-follower").ToList();
        Assert.Equal([AuditOperation.Deleted, AuditOperation.Created], rows.Select(entry => entry.Operation));
        Assert.All(rows, entry => Assert.Equal("Metalúrgica Silva", entry.EntityLabel));
        // A raiz já está na linha: não se repete como campo.
        Assert.All(rows, entry => Assert.Equal(nameof(DealFollower.CustomerId), Assert.Single(entry.Changes).Field));
    }

    [Fact]
    public async Task An_id_comes_with_the_name_the_person_knows_of_the_record_or_of_the_person()
    {
        var tenant = NewTenant();
        var seller = Guid.CreateVersion7();
        var (silva, costa) = (new Customer("Metalúrgica Silva"), new Customer("Costa Usinagem"));
        await using (var db = database.CreateContext(tenant))
        {
            db.Customers.AddRange(silva, costa);
            await db.SaveChangesAsync(Ct);
        }

        var deal = await NewDealAsync(tenant, fill: row => (row.CustomerId, row.OwnerId) = (silva.Id, seller));
        await using (var db = database.CreateContext(tenant))
        {
            (await db.Deals.SingleAsync(row => row.Id == deal.Id, Ct)).CustomerId = costa.Id;
            db.Contacts.Add(new DealContact(deal.Id, silva.Id) { ReferredBy = costa.Id });
            await db.SaveChangesAsync(Ct);
        }

        // O excluído que fica guardado continua com nome.
        await using (var db = database.CreateContext(tenant))
        {
            db.Customers.Remove(await db.Customers.SingleAsync(row => row.Id == costa.Id, Ct));
            await db.SaveChangesAsync(Ct);
        }

        await using var read = database.CreateContext(tenant);
        var reader = Reader(read, tenant, new TestNames(new() { [seller] = "Bia Vendas" }));
        var trail = (await reader.ReadAsync(new AuditQuery("deal", deal.Id.ToString()), null, 50, Ct)).Items;

        var moved = Change(Assert.Single(trail, entry => entry.EntityType == "deal" && entry.Operation == AuditOperation.Updated), nameof(Deal.CustomerId));
        Assert.Equal(("Metalúrgica Silva", "Costa Usinagem"), (moved.BeforeLabel, moved.AfterLabel));
        // O id continua lá, para quem precisar dele.
        Assert.Equal(silva.Id, moved.Before!.Value.GetGuid());

        var created = Assert.Single(trail, entry => entry.EntityType == "deal" && entry.Operation == AuditOperation.Created);
        Assert.Equal("Bia Vendas", Change(created, nameof(Deal.OwnerId)).AfterLabel);
        Assert.Null(Change(created, nameof(Deal.Title)).AfterLabel);

        // Quem só aponta para outro registro leva o nome dele.
        var contact = Assert.Single(trail, entry => entry.EntityType == "deal-contact");
        Assert.Equal("Metalúrgica Silva", contact.EntityLabel);

        // Sem chave estrangeira, vale o que o app disse (RefersTo).
        Assert.Equal("Costa Usinagem", Change(contact, nameof(DealContact.ReferredBy)).AfterLabel);

        // E o que o app escolheu contar de quem dá o nome (Facts); o que está fora da trilha não aparece.
        var fact = Assert.Single(contact.EntityFacts!);
        Assert.Equal(("customer", nameof(Customer.Name), "Metalúrgica Silva"), (fact.EntityType, fact.Field, fact.Value.GetString()));
        Assert.Null(created.EntityFacts);

        // Outra empresa não descobre nome nenhum pelo id.
        var stranger = NewTenant();
        await using var other = database.CreateContext(stranger);
        var named = await Reader(other, stranger).ReadAsync(new AuditQuery("deal", deal.Id.ToString()), null, 50, Ct);
        Assert.Empty(named.Items);
    }

    [Fact]
    public async Task What_is_born_inside_a_record_shows_in_its_trail_when_it_comes_and_goes()
    {
        var tenant = NewTenant();
        var customer = new Customer("Metalúrgica Silva");
        await using (var db = database.CreateContext(tenant))
        {
            db.Customers.Add(customer);
            await db.SaveChangesAsync(Ct);
        }

        var deal = await NewDealAsync(tenant, fill: row => row.CustomerId = customer.Id);
        await NewDealAsync(tenant);
        await using (var db = database.CreateContext(tenant))
        {
            (await db.Deals.SingleAsync(row => row.Id == deal.Id, Ct)).Value = 12_000m;
            await db.SaveChangesAsync(Ct);
        }

        await using var read = database.CreateContext(tenant);
        var reader = Reader(read, tenant);
        var trail = (await reader.ReadAsync(new AuditQuery("customer", customer.Id.ToString()), null, 50, Ct)).Items;

        // A venda nasceu dentro do cliente: aparece na trilha dele. A mudança de valor fica só na da venda.
        Assert.Equal(
            [("deal", AuditOperation.Created), ("customer", AuditOperation.Created)],
            trail.Select(entry => (entry.EntityType, entry.Operation)));
        Assert.Equal(deal.Id.ToString(), trail[0].EntityId);

        var summary = await reader.SummarizeAsync(new AuditQuery("customer", customer.Id.ToString()), Ct);
        Assert.Equal(1, Assert.Single(summary.Types, type => type.EntityType == "deal").Count);
        // Só do próprio registro, nada de fora.
        Assert.Single((await reader.ReadAsync(new AuditQuery("customer", customer.Id.ToString(), WholeRecord: false), null, 50, Ct)).Items);
    }

    [Fact]
    public async Task A_long_text_is_cut_and_marked()
    {
        var tenant = NewTenant();
        var options = AuditDatabase.AppOptions();
        options.MaxTextLength = 10;
        var deal = new Deal("Venda") { Notes = new string('x', 50) };

        await using (var db = database.CreateContext(tenant, options: options))
        {
            db.Deals.Add(deal);
            await db.SaveChangesAsync(Ct);
        }

        var notes = Change(Assert.Single(await TrailOfAsync(tenant, deal)), "Notes");
        Assert.True(notes.Truncated);
        Assert.Equal(10, notes.After!.Value.GetString()!.Length);
    }

    [Theory]
    [InlineData(typeof(Deal), "deal")]
    [InlineData(typeof(DealDocument), "document")]
    [InlineData(typeof(QueueItem), "queue-item")]
    [InlineData(typeof(TestDbContext), "test-db-context")]
    public void A_type_is_named_by_the_app_or_by_its_class_in_lowercase_with_hyphens(Type type, string name)
    {
        Assert.Equal(name, new AuditModel(Options.Create(AuditDatabase.AppOptions())).NameOf(type));
    }

    [Fact]
    public void A_stable_name_takes_only_lowercase_digits_and_hyphen()
    {
        Assert.Throws<ArgumentException>(() => new AuditOptions().Entity<Deal>().Name("Deal Novo"));
    }
}
