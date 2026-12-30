using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Foundation.Domain;

namespace Foundation.Identity;

/// <summary>A equipe da empresa, por nome (só as pessoas: o cérebro fica de fora).</summary>
public static class ListMembers
{
    public sealed record Query : IQuery<Result<IReadOnlyList<MemberResponse>>>;

    public sealed class Handler(IIdentityDbContext db, ISessionUser currentUser, IOptions<ServiceIdentityOptions> services)
        : IQueryHandler<Query, Result<IReadOnlyList<MemberResponse>>>
    {
        [Obsolete("Use o construtor com as identidades de serviço (ServiceIdentityOptions).")]
        public Handler(IIdentityDbContext db, ISessionUser currentUser)
            : this(db, currentUser, Options.Create(new ServiceIdentityOptions()))
        {
        }

        public async ValueTask<Result<IReadOnlyList<MemberResponse>>> Handle(Query query, CancellationToken cancellationToken)
        {
            var currentUserId = currentUser.UserId;
            var members = await (
                from membership in db.Memberships.AsNoTracking()
                join user in db.Users.AsNoTracking().People(services.Value) on membership.UserId equals user.Id
                orderby user.Name, user.Id
                select new MemberResponse(
                    user.Id,
                    user.Name,
                    user.Email,
                    membership.Role,
                    membership.CreatedAt,
                    user.Id == currentUserId))
                .ToListAsync(cancellationToken);

            return members;
        }
    }
}
