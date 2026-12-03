using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Application.Common;
using EnterpriseFlow.Domain.Users;

namespace EnterpriseFlow.Application.Auth;

public sealed record RegisterRequest(string Email, string Password, string DisplayName);
public sealed record RegisterResponse(Guid UserId, string Email, string DisplayName);

public sealed class RegisterUserHandler(
    IUserRepository users,
    IPasswordHasher passwordHasher,
    IUnitOfWork unitOfWork)
{
    public async Task<Result<RegisterResponse>> HandleAsync(RegisterRequest request, CancellationToken cancellationToken)
    {
        var fieldErrors = Validate(request);
        if (fieldErrors.Count > 0)
            return Result<RegisterResponse>.Failure(new Error(
                "validation_failed", "One or more fields are invalid.", ErrorType.Validation, fieldErrors));

        var email = User.NormalizeEmail(request.Email);
        if (await users.EmailExistsAsync(email, cancellationToken))
            return Result<RegisterResponse>.Failure(new Error(
                "email_taken", "An account with this email already exists.", ErrorType.Conflict));

        var user = User.Create(email, request.DisplayName, passwordHasher.Hash(request.Password), DateTime.UtcNow);
        users.Add(user);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return Result<RegisterResponse>.Success(new RegisterResponse(user.Id, user.Email, user.DisplayName));
    }

    private static Dictionary<string, string[]> Validate(RegisterRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (string.IsNullOrWhiteSpace(request.Email) || !request.Email.Contains('@'))
            errors["email"] = ["Enter a valid email address."];
        if (string.IsNullOrWhiteSpace(request.DisplayName))
            errors["displayName"] = ["Display name is required."];
        if (!IsStrongPassword(request.Password))
            errors["password"] = ["Use at least 10 characters, with upper case, lower case and a digit."];

        return errors;
    }

    private static bool IsStrongPassword(string? password) =>
        password is { Length: >= 10 }
        && password.Any(char.IsUpper)
        && password.Any(char.IsLower)
        && password.Any(char.IsDigit);
}