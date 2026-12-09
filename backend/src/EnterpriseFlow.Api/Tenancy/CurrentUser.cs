using System.Security.Claims;
using EnterpriseFlow.Application.Abstractions;

namespace EnterpriseFlow.Api.Tenancy;

public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public Guid? UserIdOrNull =>
        Guid.TryParse(accessor.HttpContext?.User.FindFirstValue("sub"), out var id) ? id : null;

    public Guid UserId => UserIdOrNull ?? throw new InvalidOperationException("There is no signed-in user.");
}