using EnterpriseFlow.Application.Abstractions;

namespace EnterpriseFlow.Application.Auth;

public sealed class LogoutHandler(
    IRefreshTokenRepository refreshTokens,
    ITokenService tokens,
    IUnitOfWork unitOfWork)
{
    public async Task HandleAsync(string? refreshToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
            return;

        var stored = await refreshTokens.GetByHashAsync(tokens.HashRefreshToken(refreshToken), cancellationToken);
        if (stored is null)
            return;

        stored.Revoke(DateTime.UtcNow);
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }
}