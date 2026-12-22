using SecurePolicyHub.Domain;

namespace SecurePolicyHub.Application.Claims;

public sealed record CheckedDocument(string FileName, string ContentType, byte[] Content);

/// <summary>
/// Decides what an uploaded file is by its first bytes. The name and the content type come from the
/// sender, who may lie about both.
/// </summary>
public static class DocumentCheck
{
    public const int MaxBytes = 5 * 1024 * 1024;
    private const int MaxNameLength = 100;

    private static readonly (string ContentType, byte[] Signature, string[] Extensions)[] Allowed =
    [
        ("application/pdf", "%PDF-"u8.ToArray(), [".pdf"]),
        ("image/png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A], [".png"]),
        ("image/jpeg", [0xFF, 0xD8, 0xFF], [".jpg", ".jpeg"]),
    ];

    public static CheckedDocument Check(string fileName, byte[] content)
    {
        if (content.Length is 0 or > MaxBytes)
        {
            throw new RuleViolationException("A document must be between 1 byte and 5 MB.");
        }

        var name = DisplayName(fileName);
        var extension = Path.GetExtension(name).ToLowerInvariant();
        foreach (var (contentType, signature, extensions) in Allowed)
        {
            if (content.AsSpan().StartsWith(signature) && extensions.Contains(extension))
            {
                return new CheckedDocument(name, contentType, content);
            }
        }

        throw new RuleViolationException("Only PDF, PNG and JPEG files are accepted, and the content must match the file name.");
    }

    // For display only. The file is stored under a random name, so this never becomes a path.
    private static string DisplayName(string fileName)
    {
        var lastPart = fileName.Split('/', '\\')[^1];
        var clean = new string([.. lastPart.Where(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' or ' ')]).Trim();
        var extension = Path.GetExtension(clean);
        var stem = Path.GetFileNameWithoutExtension(clean);
        return stem.Length + extension.Length <= MaxNameLength
            ? clean
            : stem[..Math.Max(0, MaxNameLength - extension.Length)] + extension[..Math.Min(extension.Length, MaxNameLength)];
    }
}
