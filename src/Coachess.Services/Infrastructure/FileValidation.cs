using Coachess.Model.Exceptions;
using Coachess.Model.Localization;

namespace Coachess.Services.Infrastructure;

public static class FileValidation
{
    public const long MaxFileSizeBytes = 5 * 1024 * 1024;

    private static readonly Dictionary<string, byte[][]> Signatures = new()
    {
        ["image/png"] = [[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]],
        ["image/jpeg"] = [[0xFF, 0xD8, 0xFF]],
        ["application/pdf"] = [[0x25, 0x50, 0x44, 0x46]]
    };

    public static readonly string[] ImageTypes = ["image/png", "image/jpeg"];
    public static readonly string[] DocumentTypes = ["image/png", "image/jpeg", "application/pdf"];

    public static void Validate(byte[] data, string declaredContentType, IReadOnlyCollection<string> allowedTypes)
    {
        if (data.Length == 0)
        {
            throw new ValidationAppException("file", L.T($"The file is empty."));
        }

        if (data.Length > MaxFileSizeBytes)
        {
            throw new ValidationAppException("file", L.T($"The file can be at most 5 MB."));
        }

        var contentType = declaredContentType.ToLowerInvariant();
        if (!allowedTypes.Contains(contentType))
        {
            throw new ValidationAppException("file", L.T($"Allowed formats are: {string.Join(", ", allowedTypes.Select(Describe))}."));
        }

        var detected = Detect(data);
        if (detected != contentType)
        {
            throw new ValidationAppException("file", L.T($"The file content does not match its declared format."));
        }
    }

    public static string? Detect(byte[] data) =>
        Signatures.FirstOrDefault(s => s.Value.Any(sig => data.Length >= sig.Length && data.AsSpan(0, sig.Length).SequenceEqual(sig))).Key;

    private static string Describe(string type) => type switch
    {
        "image/png" => "PNG",
        "image/jpeg" => "JPEG",
        "application/pdf" => "PDF",
        _ => type
    };
}
