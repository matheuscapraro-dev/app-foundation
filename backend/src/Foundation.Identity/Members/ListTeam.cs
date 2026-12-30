using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Foundation.Domain;

namespace Foundation.Identity;

/// <summary>
/// Quem é da equipe, só com id e nome: o que qualquer pessoa precisa para escolher um responsável.
/// A lista completa, com e-mail e papel, é de quem administra (<see cref="ListMembers"/>).
/// </summary>
public static class ListTeam
{
    public sealed record Query : IQuery<Result<IReadOnlyList<TeamMemberResponse>>>;

    public sealed class Handler(IIdentityDbContext db, IOptions<ServiceIdentityOptions> services)
        : IQueryHandler<Query, Result<IReadOnlyList<TeamMemberResponse>>>
    {
        [Obsolete("Use o construtor com as identidades de serviço (ServiceIdentityOptions).")]
        public Handler(IIdentityDbContext db)
            : this(db, Options.Create(new ServiceIdentityOptions()))
        {
        }

        public async ValueTask<Result<IReadOnlyList<TeamMemberResponse>>> Handle(Query query, CancellationToken cancellationToken)
        {
            var team = await (
                from membership in db.Memberships.AsNoTracking()
                join user in db.Users.AsNoTracking().People(services.Value) on membership.UserId equals user.Id
                orderby user.Name, user.Id
                select new TeamMemberResponse(user.Id, user.Name))
                .ToListAsync(cancellationToken);

            return team;
        }
    }
}
