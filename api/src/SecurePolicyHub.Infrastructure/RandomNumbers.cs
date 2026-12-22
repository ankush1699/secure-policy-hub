using System.Security.Cryptography;

namespace SecurePolicyHub.Infrastructure;

/// <summary>Numbers for people to read. Random and not counted up, so they do not reveal how many records exist.</summary>
internal static class RandomNumbers
{
    // Without 0, O, 1 and I, which are easy to confuse.
    private const string Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";

    public static string New(string prefix) => $"{prefix}-{RandomNumberGenerator.GetString(Alphabet, 10)}";
}
