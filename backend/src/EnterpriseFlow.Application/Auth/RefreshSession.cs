using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Common;
using EnterpriseFlow.Domain.Users;

namespace EnterpriseFlow.Application.Auth;

public sealed class RefreshSessionHandler(
    IRefreshTokenRepository refreshTokens,
    IUserRepository users,
    ITokenService tokens,
    AuthTokenIssuer tokenIssuer,
    IUnitOfWork unitOfWork)
{
    private static readonly Error InvalidRefresh =
        new("invalid_refresh_token", "Your session has expired. Please sign in again.", ErrorType.Unauthorized);

    public async Task<Result<AuthTokens>> HandleAsync(string? refreshToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
            return Result<AuthTokens>.Failure(InvalidRefresh);

        var now = DateTime.UtcNow;
        var stored = await refreshTokens.GetByHashAsync(tokens.HashRefreshToken(refreshToken), cancellationToken);
        if (stored is null)
            return Result<AuthTokens>.Failure(InvalidRefresh);

        if (stored.WasUsed)
        {
            // A used token came back: it was stolen. Revoke every session of this user.
            foreach (var token in await refreshTokens.GetUnrevokedByUserAsync(stored.UserId, cancellationToken))
                token.Revoke(now);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<AuthTokens>.Failure(InvalidRefresh);
        }

        if (!stored.IsActive(now))
            return Result<AuthTokens>.Failure(InvalidRefresh);

        var user = await users.GetByIdAsync(stored.UserId, cancellationToken);
        if (user is null || user.Status != UserStatus.Active)
            return Result<AuthTokens>.Failure(InvalidRefresh);

        stored.MarkUsed(now);
        var newTokens = tokenIssuer.Issue(user, stored.FamilyId, now);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<AuthTokens>.Success(newTokens);
    }
}
