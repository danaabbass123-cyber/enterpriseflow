using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Common;
using EnterpriseFlow.Domain.Users;

namespace EnterpriseFlow.Application.Auth;

public sealed record LoginRequest(string Email, string Password);

public sealed class LoginUserHandler(
    IUserRepository users,
    IPasswordHasher passwordHasher,
    AuthTokenIssuer tokenIssuer,
    IUnitOfWork unitOfWork)
{
    private static readonly Error InvalidCredentials =
        new("invalid_credentials", "Invalid email or password.", ErrorType.Unauthorized);

    public async Task<Result<AuthTokens>> HandleAsync(LoginRequest request, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var user = await users.GetByEmailAsync(User.NormalizeEmail(request.Email ?? string.Empty), cancellationToken);

        if (user is null || user.Status != UserStatus.Active)
            return Result<AuthTokens>.Failure(InvalidCredentials);

        if (user.IsLockedOut(now))
            return Result<AuthTokens>.Failure(new Error(
                "account_locked", "Too many failed attempts. Try again in 15 minutes.", ErrorType.TooManyRequests));

        if (!passwordHasher.Verify(user.PasswordHash, request.Password ?? string.Empty))
        {
            user.RecordFailedLogin(now);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            return Result<AuthTokens>.Failure(InvalidCredentials);
        }

        user.RecordSuccessfulLogin();
        var tokens = tokenIssuer.Issue(user, familyId: Guid.NewGuid(), now);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<AuthTokens>.Success(tokens);
    }
}