using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Common;
using EnterpriseFlow.Domain.Users;

namespace EnterpriseFlow.Application.Auth;

public sealed record LoginRequest(string Email, string Password);
public sealed record LoginResponse(string AccessToken, DateTime ExpiresAt);

public sealed class LoginUserHandler(
    IUserRepository users,
    IPasswordHasher passwordHasher,
    ITokenService tokens,
    IUnitOfWork unitOfWork)
{
    private static readonly Error InvalidCredentials =
        new("invalid_credentials", "Invalid email or password.", ErrorType.Unauthorized);

    public async Task<Result<LoginResponse>> HandleAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var user = await users.GetByEmailAsync(User.NormalizeEmail(request.Email ?? string.Empty), cancellationToken);

        if (user is null || user.Status != UserStatus.Active)
            return Result<LoginResponse>.Failure(InvalidCredentials);

        if (user.IsLockedOut(now))
            return Result<LoginResponse>.Failure(new Error(
                "account_locked", "Too many failed attempts. Try again in 15 minutes.", ErrorType.TooManyRequests));

        if (!passwordHasher.Verify(user.PasswordHash, request.Password ?? string.Empty))
        {
            user.RecordFailedLogin(now);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<LoginResponse>.Failure(InvalidCredentials);
        }

        user.RecordSuccessfulLogin();
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var token = tokens.CreateAccessToken(user);
        return Result<LoginResponse>.Success(new LoginResponse(token.Token, token.ExpiresAt));
    }
}