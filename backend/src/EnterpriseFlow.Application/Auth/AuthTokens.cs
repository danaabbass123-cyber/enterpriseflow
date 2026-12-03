using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Domain.Users;

namespace EnterpriseFlow.Application.Auth;

public sealed record AuthTokens(
    string AccessToken,
    DateTime AccessTokenExpiresAt,
    string RefreshToken,
    DateTime RefreshTokenExpiresAt);

public sealed class AuthTokenIssuer(ITokenService tokens, IRefreshTokenRepository refreshTokens)
{
    public static readonly TimeSpan RefreshTokenLifetime = TimeSpan.FromDays(7);

    public AuthTokens Issue(User user, Guid familyId, DateTime now)
    {
        var access = tokens.CreateAccessToken(user);
        var refresh = tokens.CreateRefreshToken();

        refreshTokens.Add(RefreshToken.Issue(user.Id, refresh.Hash, familyId, now, RefreshTokenLifetime));

        return new AuthTokens(access.Token, access.ExpiresAt, refresh.Token, now.Add(RefreshTokenLifetime));
    }
}