namespace Foundation.Domain;

/// <summary>Carimbos de criação/alteração, preenchidos automaticamente ao salvar.</summary>
public interface IAuditable
{
    DateTimeOffset CreatedAt { get; }

    Guid? CreatedBy { get; }

    DateTimeOffset UpdatedAt { get; }

    Guid? UpdatedBy { get; }
}
