using TemplateApp.Application.Abstractions;
using Foundation.Identity.AspNetCore;

namespace TemplateApp.Api.Authentication;

/// <summary>Usuário da requisição atual, lido das claims pela plataforma; aqui só ganha o nome do app.</summary>
internal sealed class HttpCurrentUser(IHttpContextAccessor accessor) : HttpSessionUser(accessor), ICurrentUser;
