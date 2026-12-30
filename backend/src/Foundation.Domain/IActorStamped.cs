namespace Foundation.Domain;

/// <summary>
/// Registro que guarda quem fez (um histórico): ao gravar um novo, quem está logado é preenchido
/// automaticamente. Fica nulo quando foi o sistema (um handler no worker, uma varredura).
/// </summary>
public interface IActorStamped
{
    Guid? ActorId { get; }
}
