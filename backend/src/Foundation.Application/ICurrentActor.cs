namespace Foundation.Application;

/// <summary>
/// Quem está agindo no escopo atual, no mínimo que a persistência precisa para carimbar autoria.
/// O "usuário atual" do app (papel, sessão, empresa) estende este contrato.
/// </summary>
public interface ICurrentActor
{
    /// <summary>A pessoa que está agindo; nulo em trabalho do sistema ou sem login.</summary>
    Guid? UserId { get; }
}
