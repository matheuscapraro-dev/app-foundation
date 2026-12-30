namespace Foundation.Domain;

/// <summary>
/// Marca um evento de domínio. Todo evento precisa de <see cref="DomainEventAttribute"/> com um nome
/// estável, porque esse nome é persistido na outbox e pode virar gatilho visível (automações, auditoria).
/// </summary>
public interface IDomainEvent;

[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class DomainEventAttribute(string name) : Attribute
{
    /// <summary>Nome público e estável, ex.: <c>contact.created</c>. Não renomear depois de em produção.</summary>
    public string Name { get; } = name;
}
