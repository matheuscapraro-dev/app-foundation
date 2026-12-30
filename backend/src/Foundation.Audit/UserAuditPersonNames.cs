using Microsoft.EntityFrameworkCore;
using Foundation.Identity;

namespace Foundation.Audit;

/// <summary>
/// O padrão de <see cref="IAuditPersonNames"/>: o nome sai da tabela de usuários da identidade da plataforma,
/// quando o contexto do app a tem. App que guarda as pessoas em outro lugar registra o seu.
/// </summary>
internal sealed class UserAuditPersonNames(DbContext context) : IAuditPersonNames
{
    public string? NameOf(Guid personId) =>
        context.Model.FindEntityType(typeof(User)) is null
            ? null
            : context.Set<User>().AsNoTracking().Where(user => user.Id == personId).Select(user => user.Name).FirstOrDefault();
}
