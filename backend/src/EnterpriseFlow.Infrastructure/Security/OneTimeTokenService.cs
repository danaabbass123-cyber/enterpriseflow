using System.Security.Cryptography;
using System.Text;
using EnterpriseFlow.Application.Abstractions;

namespace EnterpriseFlow.Infrastructure.Security;

public sealed class OneTimeTokenService : IOneTimeTokenService
{
    public OneTimeToken Create()
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        return new OneTimeToken(token, Hash(token));
    }

    public string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}