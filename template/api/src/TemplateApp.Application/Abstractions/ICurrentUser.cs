using Foundation.Application;
using Foundation.Identity;

namespace TemplateApp.Application.Abstractions;

/// <summary>
/// Quem está logado. <see cref="ICurrentActor.UserId"/> é o que a persistência usa nos carimbos; empresa e
/// login (<see cref="IUserContext"/>), o que a camada web usa no escopo da requisição.
/// </summary>
public interface ICurrentUser : ISessionUser;
