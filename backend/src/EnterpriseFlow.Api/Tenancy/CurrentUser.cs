using System.Security.Claims;
using EnterpriseFlow.Application.Abstractions;

namespace EnterpriseFlow.Api.Tenancy;

public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    public Guid UserId =>
        Guid.TryParse(accessor.HttpContext?.User.FindFirstValue("sub"), out var id)
            ? id
            : throw new InvalidOperationException("There is no signed-in user.");
}