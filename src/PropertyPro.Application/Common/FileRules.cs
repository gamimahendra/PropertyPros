namespace PropertyPro.Application.Common;

public enum UploadKind { Image, Video, FloorPlan, Document }

/// <summary>Whitelist-based upload validation: extension, MIME type, size and magic-byte signature.</summary>
public static class FileRules
{
    private static readonly Dictionary<UploadKind, (string[] Ext, long MaxBytes)> Rules = new()
    {
        [UploadKind.Image] = ([".jpg", ".jpeg", ".png", ".webp"], 8 * 1024 * 1024),
        [UploadKind.FloorPlan] = ([".jpg", ".jpeg", ".png", ".webp", ".pdf"], 10 * 1024 * 1024),
        [UploadKind.Video] = ([".mp4", ".webm"], 100 * 1024 * 1024),
        [UploadKind.Document] = ([".pdf", ".jpg", ".jpeg", ".png", ".docx", ".xlsx"], 15 * 1024 * 1024),
    };

    public static readonly Dictionary<string, string> ContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".png"] = "image/png", [".webp"] = "image/webp",
        [".pdf"] = "application/pdf", [".mp4"] = "video/mp4", [".webm"] = "video/webm",
        [".docx"] = "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        [".xlsx"] = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
    };

    public static string AllowedExtensions(UploadKind kind) => string.Join(", ", Rules[kind].Ext);

    /// <summary>Validates and returns the canonical content type. Throws <see cref="ValidationException"/>.</summary>
    public static string Validate(UploadKind kind, string fileName, long length, ReadOnlySpan<byte> header)
    {
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        var (allowed, max) = Rules[kind];
        if (length <= 0) throw new ValidationException("file", "The file is empty.");
        if (!allowed.Contains(ext)) throw new ValidationException("file", $"File type '{ext}' is not allowed. Allowed: {AllowedExtensions(kind)}.");
        if (length > max) throw new ValidationException("file", $"File is too large. Maximum size is {max / (1024 * 1024)} MB.");
        if (!SignatureMatches(ext, header)) throw new ValidationException("file", "File content does not match its extension.");
        return ContentTypes[ext];
    }

    private static bool SignatureMatches(string ext, ReadOnlySpan<byte> h) => ext switch
    {
        ".jpg" or ".jpeg" => h.Length >= 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF,
        ".png" => h.Length >= 4 && h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47,
        ".webp" => h.Length >= 12 && h[0] == 0x52 && h[1] == 0x49 && h[2] == 0x46 && h[3] == 0x46 && h[8] == 0x57 && h[9] == 0x45,
        ".pdf" => h.Length >= 4 && h[0] == 0x25 && h[1] == 0x50 && h[2] == 0x44 && h[3] == 0x46,
        ".docx" or ".xlsx" => h.Length >= 2 && h[0] == 0x50 && h[1] == 0x4B,
        ".mp4" => h.Length >= 8 && h[4] == 0x66 && h[5] == 0x74 && h[6] == 0x79 && h[7] == 0x70,
        ".webm" => h.Length >= 4 && h[0] == 0x1A && h[1] == 0x45 && h[2] == 0xDF && h[3] == 0xA3,
        _ => false
    };
}
