using System.Security.Cryptography;
using ClaimsPlatform.Modules.Identity.Domain;
using ClaimsPlatform.SharedKernel.Security;
using Microsoft.AspNetCore.Identity;

namespace ClaimsPlatform.Modules.Identity.Application;

/// <summary>
/// A real PBKDF2 hash of a random, discarded secret, created once per process with the same hasher and settings as
/// genuine accounts. Verifying against it for unknown emails makes those logins cost the same as a wrong password.
/// The verification always fails.
/// </summary>
public sealed class DummyPasswordHash
{
    private readonly User _dummyUser = new("dummy@invalid", "Dummy", UserRole.Claimant, "XX", DateTime.UnixEpoch);
    private readonly string _hash;

    public DummyPasswordHash(IPasswordHasher<User> hasher) =>
        _hash = hasher.HashPassword(_dummyUser, Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)));

    public PasswordVerificationResult Verify(IPasswordHasher<User> hasher, string password)
    {
        hasher.VerifyHashedPassword(_dummyUser, _hash, password);
        return PasswordVerificationResult.Failed;
    }
}
