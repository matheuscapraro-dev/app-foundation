using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Foundation.Identity;

public static class IdentityModelBuilderExtensions
{
    /// <summary>
    /// As tabelas da identidade no modelo do app (<c>users</c>, <c>external_identities</c>,
    /// <c>memberships</c>, <c>invitations</c>, <c>sessions</c>, <c>security_events</c>) e o nome da
    /// empresa em <c>tenants</c>. <typeparamref name="TTenant"/> é a empresa do app, herdeira de
    /// <see cref="TenantBase"/>: conta e sessão apontam para ela. A migration é gerada no app.
    /// </summary>
    public static ModelBuilder AddFoundationIdentity<TTenant>(this ModelBuilder modelBuilder)
        where TTenant : TenantBase
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        modelBuilder.Entity<TTenant>(tenant =>
        {
            tenant.ToTable("tenants");
            tenant.Property(candidate => candidate.Name).HasMaxLength(TenantBase.MaxNameLength);
            tenant.Property(candidate => candidate.OrganizationId).HasMaxLength(TenantBase.MaxOrganizationIdLength);
            tenant.HasIndex(candidate => candidate.OrganizationId).IsUnique();
        });

        return modelBuilder
            .ApplyConfiguration(new UserConfiguration<TTenant>())
            .ApplyConfiguration(new ExternalIdentityConfiguration())
            .ApplyConfiguration(new MembershipConfiguration())
            .ApplyConfiguration(new InvitationConfiguration())
            .ApplyConfiguration(new SecurityEventConfiguration())
            .ApplyConfiguration(new SessionConfiguration<TTenant>());
    }
}

internal sealed class UserConfiguration<TTenant> : IEntityTypeConfiguration<User>
    where TTenant : TenantBase
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users");
        builder.Property(user => user.Email).HasMaxLength(User.MaxEmailLength);
        builder.Property(user => user.Name).HasMaxLength(User.MaxNameLength);

        // A conta é da pessoa, não da empresa: o e-mail é único na base inteira.
        builder.HasIndex(user => user.Email).IsUnique();

        builder.HasMany(user => user.ExternalIdentities)
            .WithOne()
            .HasForeignKey(identity => identity.UserId)
            .OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(user => user.ExternalIdentities).UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasOne<TTenant>()
            .WithMany()
            .HasForeignKey(user => user.LastTenantId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}

internal sealed class ExternalIdentityConfiguration : IEntityTypeConfiguration<ExternalIdentity>
{
    public void Configure(EntityTypeBuilder<ExternalIdentity> builder)
    {
        builder.ToTable("external_identities");
        builder.Property(identity => identity.Provider).HasMaxLength(ExternalIdentity.MaxProviderLength);
        builder.Property(identity => identity.Subject).HasMaxLength(ExternalIdentity.MaxSubjectLength);
        builder.Property(identity => identity.Email).HasMaxLength(User.MaxEmailLength);

        // Uma conta externa entra em uma conta nossa só.
        builder.HasIndex(identity => new { identity.Provider, identity.Subject }).IsUnique();
        builder.HasIndex(identity => identity.UserId);
    }
}

internal sealed class MembershipConfiguration : IEntityTypeConfiguration<Membership>
{
    public void Configure(EntityTypeBuilder<Membership> builder)
    {
        builder.ToTable("memberships");
        builder.Property(membership => membership.Role).HasConversion<string>().HasMaxLength(20);

        builder.HasIndex(membership => new { membership.TenantId, membership.UserId }).IsUnique();
        builder.HasIndex(membership => membership.UserId);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(membership => membership.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class InvitationConfiguration : IEntityTypeConfiguration<Invitation>
{
    public void Configure(EntityTypeBuilder<Invitation> builder)
    {
        builder.ToTable("invitations");
        builder.Property(invitation => invitation.Email).HasMaxLength(User.MaxEmailLength);
        builder.Property(invitation => invitation.Role).HasConversion<string>().HasMaxLength(20);
        builder.Property(invitation => invitation.Status).HasConversion<string>().HasMaxLength(20);
        builder.Property(invitation => invitation.TokenHash).HasMaxLength(Invitation.MaxHashLength);

        builder.HasIndex(invitation => invitation.TokenHash).IsUnique();
        builder.HasIndex(invitation => new { invitation.TenantId, invitation.Email });

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(invitation => invitation.InvitedByUserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class SecurityEventConfiguration : IEntityTypeConfiguration<SecurityEvent>
{
    public void Configure(EntityTypeBuilder<SecurityEvent> builder)
    {
        builder.ToTable("security_events");
        builder.Property(securityEvent => securityEvent.Type).HasMaxLength(SecurityEvent.MaxTypeLength);
        builder.Property(securityEvent => securityEvent.Detail).HasMaxLength(SecurityEvent.MaxDetailLength);
        builder.Property(securityEvent => securityEvent.IpAddress).HasMaxLength(Session.MaxIpAddressLength);
        builder.Property(securityEvent => securityEvent.UserAgent).HasMaxLength(Session.MaxUserAgentLength);
        builder.Property(securityEvent => securityEvent.TraceId).HasMaxLength(32);

        // Sem chave estrangeira de propósito: a trilha sobrevive à conta e à empresa apagadas.
        builder.HasIndex(securityEvent => new { securityEvent.UserId, securityEvent.OccurredAt });
        builder.HasIndex(securityEvent => securityEvent.OccurredAt);
    }
}

internal sealed class SessionConfiguration<TTenant> : IEntityTypeConfiguration<Session>
    where TTenant : TenantBase
{
    public void Configure(EntityTypeBuilder<Session> builder)
    {
        builder.ToTable("sessions");
        builder.Property(session => session.TokenHash).HasMaxLength(64);
        builder.Property(session => session.AuthMethod).HasMaxLength(Session.MaxAuthMethodLength);
        builder.Property(session => session.ExternalSessionId).HasMaxLength(Session.MaxExternalSessionIdLength);
        builder.Property(session => session.ExternalIdTokenHint).HasMaxLength(Session.MaxIdTokenHintLength);
        builder.Property(session => session.IpAddress).HasMaxLength(Session.MaxIpAddressLength);
        builder.Property(session => session.UserAgent).HasMaxLength(Session.MaxUserAgentLength);

        builder.HasIndex(session => session.TokenHash).IsUnique();
        builder.HasIndex(session => session.UserId);
        builder.HasIndex(session => session.ExpiresAt);
        builder.HasIndex(session => session.ExternalSessionId);

        builder.HasOne<User>()
            .WithMany()
            .HasForeignKey(session => session.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne<TTenant>()
            .WithMany()
            .HasForeignKey(session => session.TenantId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
