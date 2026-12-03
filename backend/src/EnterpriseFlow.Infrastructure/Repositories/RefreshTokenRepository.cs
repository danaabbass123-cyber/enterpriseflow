using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Domain.Users;
using EnterpriseFlow.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace EnterpriseFlow.Infrastructure.Repositories;

public sealed class RefreshTokenRepository(AppDbContext db) : IRefreshTokenRepository
{
    public Task<RefreshToken?> GetByHashAsync(string tokenHash, CancellationToken cancellationToken) =>
        db.RefreshTokens.SingleOrDefaultAsync(t => t.TokenHash == tokenHash, cancellationToken);

    public Task<List<RefreshToken>> GetUnrevokedByUserAsync(Guid userId, CancellationToken cancellationToken) =>
        db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null).ToListAsync(cancellationToken);

    public void Add(RefreshToken token) => db.RefreshTokens.Add(token);
}