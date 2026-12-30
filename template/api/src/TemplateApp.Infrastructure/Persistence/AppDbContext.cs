using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using TemplateApp.Application.Abstractions;
using TemplateApp.Domain.Tenancy;
using Foundation.Application;
using Foundation.Audit;
using Foundation.Files;
using Foundation.Help;
using Foundation.Identity;
using Foundation.Labels;
using Foundation.Messaging;
using Foundation.Notes;
using Foundation.Notifications;
using Foundation.Persistence;
using Foundation.Realtime;
using Foundation.Search;
using Foundation.Views;

namespace TemplateApp.Infrastructure.Persistence;

/// <summary>
/// O banco do app. As convenções da plataforma (ids do domínio, filtro e chave da empresa em todo
/// <c>ITenantOwned</c>) vêm de <see cref="PlatformDbContext"/>; a configuração de cada tabela do app
/// fica em <c>Configurations/</c>.
/// </summary>
internal sealed class AppDbContext(DbContextOptions<AppDbContext> options, ITenantContext tenantContext)
    : PlatformDbContext(options, tenantContext), IAppDbContext, IDataProtectionKeyContext, ISearchDbContext, IAuditDbContext
{
    public DbSet<Tenant> Tenants => Set<Tenant>();

    IQueryable<TenantBase> IIdentityDbContext.Tenants => Tenants;

    public DbSet<User> Users => Set<User>();

    public DbSet<Session> Sessions => Set<Session>();

    public DbSet<Membership> Memberships => Set<Membership>();

    public DbSet<Invitation> Invitations => Set<Invitation>();

    public DbSet<SecurityEvent> SecurityEvents => Set<SecurityEvent>();

    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<NotificationPreference> NotificationPreferences => Set<NotificationPreference>();

    public DbSet<StoredFile> StoredFiles => Set<StoredFile>();

    public DbSet<Note> Notes => Set<Note>();

    public DbSet<NoteAttachment> NoteAttachments => Set<NoteAttachment>();

    public DbSet<LabelGroup> LabelGroups => Set<LabelGroup>();

    public DbSet<Label> Labels => Set<Label>();

    public DbSet<LabelAssignment> LabelAssignments => Set<LabelAssignment>();

    public DbSet<SavedView> SavedViews => Set<SavedView>();

    public DbSet<HelpState> HelpStates => Set<HelpState>();

    /// <summary>O índice da busca no que a equipe escreveu (derivado; as fontes ficam em Infrastructure/Search).</summary>
    public DbSet<SearchChunk> SearchChunks => Set<SearchChunk>();

    /// <summary>O cérebro: a fila das execuções, o que a empresa decidiu, as sugestões, a credencial cifrada e a chave do token.</summary>
    /// <summary>A trilha de auditoria (quem mudou, quando e o quê); o que é do app está em <see cref="AuditSetup"/>.</summary>
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    /// <summary>
    /// Chaves do Data Protection (protegem o estado do login pelo provedor de identidade e o cadastro em
    /// andamento). No banco, todas as instâncias da API leem as mesmas chaves.
    /// </summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override Type? TenantEntityType => typeof(Tenant);

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // Conta, sessões, vínculos, convites e trilha de segurança: as tabelas da identidade da plataforma.
        modelBuilder.AddFoundationIdentity<Tenant>();

        // O diretório da equipe da organização, contada por todos os apps (ADR 0008 da plataforma).

        // A outbox dos eventos de domínio, da plataforma, e a outbox e a inbox do barramento do
        // ecossistema, da mensageria.
        modelBuilder.AddDomainEventOutbox();
        modelBuilder.AddMessagingTables();

        // O stream das telas abertas e os avisos (sino, preferências, canais de fora), da plataforma.
        modelBuilder.AddFoundationRealtime<Tenant>();
        modelBuilder.AddFoundationNotifications<Tenant>();

        // Os arquivos enviados pela tela e as notas da equipe (com menções e anexos), da plataforma.
        modelBuilder.AddFoundationFiles<Tenant>();
        modelBuilder.AddFoundationNotes<Tenant>();
        modelBuilder.AddFoundationLabels<Tenant>();
        modelBuilder.AddFoundationViews<Tenant>();
        modelBuilder.AddFoundationHelp<Tenant>();

        // O índice da busca (por palavras e, com pgvector, por significado), da plataforma.
        modelBuilder.AddFoundationSearch<Tenant>();

        // A trilha de auditoria de tudo o que muda, da plataforma.
        modelBuilder.AddFoundationAudit();

        base.OnModelCreating(modelBuilder);
    }
}
