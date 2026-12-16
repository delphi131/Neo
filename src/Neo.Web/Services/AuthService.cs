using Microsoft.AspNetCore.Identity;
using Neo.Web.Data;

namespace Neo.Web.Services;

public class AuthService
{
    private readonly PasswordHasher<AppSettings> _hasher = new();
    public string Hash(AppSettings s, string password) => _hasher.HashPassword(s, password);
    public bool Verify(AppSettings s, string password) =>
        s.PasswordHash != null && _hasher.VerifyHashedPassword(s, s.PasswordHash, password) != PasswordVerificationResult.Failed;
}
