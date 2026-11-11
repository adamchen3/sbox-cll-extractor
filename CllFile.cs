using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace SboxCllExtractor;

public class CllFile
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public long Version { get; private set; }
    public string CompilerName { get; private set; } = string.Empty;
    public string CompilerSettings { get; private set; } = string.Empty;
    public List<string> References { get; private set; } = new();
    public List<TextFile> SyntaxTrees { get; private set; } = new();
    public List<TextFile> AdditionalFiles { get; private set; } = new();
    public Dictionary<string, string> FileMap { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    public static CllFile Parse(in byte[] bytes, Action<string>? log = null)
    {
        using var payload = DecompressIfGzip(bytes);
        using var reader = new BinaryReader(payload, StrictUtf8, leaveOpen: true);

        if (ReadRequiredString(reader, "archive magic") != "GMCA")
            throw new FormatException("Invalid CLL archive magic.");

        var version = reader.ReadInt64();
        if (version is < 1005 or > 1007)
            throw new FormatException($"Unsupported CLL archive version: {version}.");

        var compilerName = ReadRequiredString(reader, "compiler name");
        if (string.IsNullOrWhiteSpace(compilerName)
            || compilerName is "." or ".."
            || compilerName.Contains('/') || compilerName.Contains('\\')
            || compilerName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new FormatException("Invalid compiler name in CLL archive.");
        }

        var compilerSettings = ReadRequiredString(reader, "compiler settings");
        ValidateJson(compilerSettings, "compiler settings");
        var references = ReadJson<List<string>>(reader, "references");
        var syntaxTrees = ReadTextFiles(reader, "C# syntax trees");
        var additionalFiles = ReadTextFiles(reader, "additional files");
        var fileMap = ReadJson<Dictionary<string, string>>(reader, "file map");

        log?.Invoke($"Archive version: {version}");
        log?.Invoke($"Compiler name: {compilerName}");
        log?.Invoke($"Read {syntaxTrees.Count} C# syntax tree(s).");
        log?.Invoke($"Read {additionalFiles.Count} additional file(s).");

        return new CllFile
        {
            Version = version,
            CompilerName = compilerName,
            CompilerSettings = compilerSettings,
            References = references,
            SyntaxTrees = syntaxTrees,
            AdditionalFiles = additionalFiles,
            FileMap = new Dictionary<string, string>(fileMap, StringComparer.OrdinalIgnoreCase)
        };
    }

    private static MemoryStream DecompressIfGzip(byte[] bytes)
    {
        var input = new MemoryStream(bytes, writable: false);
        if (bytes.Length < 2 || bytes[0] != 0x1f || bytes[1] != 0x8b)
            return input;

        using (input)
        using (var gzip = new GZipStream(input, CompressionMode.Decompress))
        {
            var output = new MemoryStream();
            gzip.CopyTo(output);
            output.Position = 0;
            return output;
        }
    }

    private static string ReadRequiredString(BinaryReader reader, string fieldName)
    {
        var value = ReadString(reader);
        return value ?? throw new FormatException($"The CLL {fieldName} is null.");
    }

    private static string? ReadString(BinaryReader reader)
    {
        var length = reader.ReadInt32();
        if (length == -1)
            return null;
        if (length < -1 || length > reader.BaseStream.Length - reader.BaseStream.Position)
            throw new FormatException("Invalid length-prefixed string in CLL archive.");
        if (length == 0)
            return string.Empty;

        var data = reader.ReadBytes(length);
        if (data.Length != length)
            throw new EndOfStreamException("Unexpected end of CLL string.");

        return StrictUtf8.GetString(data);
    }

    private static T ReadJson<T>(BinaryReader reader, string fieldName)
    {
        var json = ReadRequiredString(reader, fieldName);
        return JsonSerializer.Deserialize<T>(json)
            ?? throw new FormatException($"The CLL {fieldName} JSON is null.");
    }

    private static List<TextFile> ReadTextFiles(BinaryReader reader, string fieldName)
    {
        var files = ReadJson<List<TextFile>>(reader, fieldName);
        if (files.Any(file => file.Text is null || file.LocalPath is null))
            throw new FormatException($"A CLL {fieldName} entry has a null text or path.");
        return files;
    }

    private static void ValidateJson(string json, string fieldName)
    {
        using var document = JsonDocument.Parse(json);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new FormatException($"The CLL {fieldName} must be a JSON object.");
    }
}
