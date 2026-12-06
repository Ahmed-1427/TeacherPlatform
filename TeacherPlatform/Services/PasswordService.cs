using System.Security.Cryptography;

namespace TeacherPlatform.Services;

/// <summary>
/// Hashes passwords and recovery codes with PBKDF2-HMAC-SHA256 (random salt per value).
/// Stored format: v1.{iterations}.{saltBase64}.{hashBase64}
/// </summary>
public static class PasswordService
{
    private const int Iterations = 600_000;   // OWASP recommendation for PBKDF2-SHA256
    private const int SaltSize = 16;
    private const int HashSize = 32;

    // No 0/O/1/I so the code is easy to copy by hand. 32 symbols x 16 chars = 80 bits.
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    // Used to spend the same time when the username does not exist (no timing leak).
    public static readonly string DummyHash = Hash("dummy-value-for-timing");

    public static string Hash(string secret)
    {
        var salt = RandomNumberGenerator.GetBytes(SaltSize);
        var hash = Rfc2898DeriveBytes.Pbkdf2(secret, salt, Iterations, HashAlgorithmName.SHA256, HashSize);
        return $"v1.{Iterations}.{Convert.ToBase64String(salt)}.{Convert.ToBase64String(hash)}";
    }

    public static bool Verify(string secret, string stored)
    {
        try
        {
            var parts = stored.Split('.');
            if (parts.Length != 4 || parts[0] != "v1" || !int.TryParse(parts[1], out var iterations))
                return false;

            var salt = Convert.FromBase64String(parts[2]);
            var expected = Convert.FromBase64String(parts[3]);
            var actual = Rfc2898DeriveBytes.Pbkdf2(secret, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>Generates a code like ABCD-EFGH-JKLM-NPQR using a cryptographic RNG.</summary>
    public static string NewRecoveryCode()
    {
        var chars = new char[16];
        for (var i = 0; i < chars.Length; i++)
            chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        var s = new string(chars);
        return $"{s[..4]}-{s[4..8]}-{s[8..12]}-{s[12..]}";
    }

    /// <summary>Removes dashes/spaces and upper-cases, so the teacher can type the code loosely.</summary>
    public static string NormalizeRecoveryCode(string code) =>
        new string(code.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
}
