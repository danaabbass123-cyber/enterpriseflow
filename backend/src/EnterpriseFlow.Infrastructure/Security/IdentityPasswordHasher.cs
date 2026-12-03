using EnterpriseFlow.Application.Abstractions;
using EnterpriseFlow.Domain.Users;
using Microsoft.AspNetCore.Identity;

namespace EnterpriseFlow.Infrastructure.Security;

public sealed class IdentityPasswordHasher : IPasswordHasher
{
    private readonly PasswordHasher<User> _hasher = new();

    public string Hash(string password) => _hasher.HashPassword(null!, password);

    public bool Verify(string passwordHash, string providedPassword) =>
        _hasher.VerifyHashedPassword(null!, passwordHash, providedPassword) != PasswordVerificationResult.Failed;
}