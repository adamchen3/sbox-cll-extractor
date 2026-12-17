using System.Reflection;
using System.Text;
using System.Text.Json;

namespace SboxCllExtractor;

class Program
{
    private enum ReturnCodes
    {
        Success = 0,
        FileNotFound = 1,
        FileAccessDenied = 2,
        InvalidFileFormat = 3
    }

    static int Main(string[] args)
    {
        string? filePath = null;
        if (args.Length > 0)
            filePath = args[0];

        var readResult = ReadCllFile(out CllFile? cllFile, ref filePath);


        if (readResult != ReturnCodes.Success || cllFile is null)
            return (int)readResult;

        string outputDir = Path.Combine(filePath is null ? "" : Path.GetDirectoryName(filePath) ?? "", GetSafeDirectoryName(cllFile.CompilerName), "Code");

        if (args.Length > 1)
            outputDir = args[1];

        var outputResult = OutputCllFile(cllFile, outputDir);
        return (int)outputResult;
    }

    private static ReturnCodes ReadCllFile(out CllFile? cllFile, ref string? filePath)
    {
        cllFile = null;

        if (filePath is null)
        {
            Console.Write("Enter a CLL file path:");
            filePath = Console.ReadLine();
        }

        if (filePath is null)
        {
            Log($"No file path was specified.");
            return ReturnCodes.FileNotFound;
        }

        if (!File.Exists(filePath))
        {
            Log($"Specified file does not exist: {filePath}");
            return ReturnCodes.FileNotFound;
        }

        Console.WriteLine($"Reading file: {filePath}");

        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(filePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log($"Unable to read file: {filePath}: {ex.Message}");
            return ReturnCodes.FileAccessDenied;
        }

        try
        {
            cllFile = CllFile.Parse(in bytes, Log);
        }
        catch (Exception ex) when (ex is FormatException or JsonException or InvalidDataException or IOException or DecoderFallbackException)
        {
            Log($"Aborting due to invalid file format: {ex.Message}");
            return ReturnCodes.InvalidFileFormat;
        }
        return ReturnCodes.Success;
    }

    private const string OUTPUT_FOLDER_NAME = "output";

    private static ReturnCodes OutputCllFile(CllFile cllFile, string? outputDir)
    {
        if (outputDir is null)
        {
            // Get executing assembly path
            var assemblyPath = Assembly.GetExecutingAssembly().Location;
            var assemblyDir = Path.GetDirectoryName(assemblyPath);
            if (assemblyDir is null)
            {
                Log("Unable to get assembly directory.");
                return ReturnCodes.FileNotFound;
            }
            outputDir = Path.Combine(assemblyDir, OUTPUT_FOLDER_NAME, GetSafeDirectoryName(cllFile.CompilerName));
        }

        Directory.CreateDirectory(outputDir);
        var writtenPaths = new HashSet<string>(
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        OutputTextFiles(cllFile.SyntaxTrees, cllFile, outputDir, writtenPaths);
        OutputTextFiles(cllFile.AdditionalFiles, cllFile, outputDir, writtenPaths);
        return (int)ReturnCodes.Success;

        static void OutputTextFiles(
            IEnumerable<TextFile> textFiles,
            CllFile archive,
            string directory,
            HashSet<string> writtenPaths)
        {
            var collisionIndex = 0;
            foreach (var textFile in textFiles)
            {
                var archivePath = textFile.LocalPath
                    ?? throw new InvalidDataException("A CLL text file has no local path.");
                var text = textFile.Text
                    ?? throw new InvalidDataException($"CLL text file has no content: {archivePath}");
                var localPath = archive.FileMap.TryGetValue(archivePath, out var mappedPath)
                    ? mappedPath
                    : archivePath;

                var filePath = GetSafeOutputFilePath(directory, localPath);
                if (!writtenPaths.Add(filePath))
                {
                    Log($"Output path collision for '{archivePath}' at '{localPath}'; preserving it under its archive path.");
                    filePath = GetSafeOutputFilePath(directory, archivePath);

                    if (!writtenPaths.Add(filePath))
                    {
                        do
                        {
                            collisionIndex++;
                            var collisionPath = Path.Combine(
                                ".cll-extractor-collisions",
                                collisionIndex.ToString(System.Globalization.CultureInfo.InvariantCulture),
                                archivePath.Replace('\\', '/').TrimStart('/'));
                            filePath = GetSafeOutputFilePath(directory, collisionPath);
                        }
                        while (!writtenPaths.Add(filePath));
                    }
                }

                var fileDir = Path.GetDirectoryName(filePath);
                if (fileDir is not null)
                    Directory.CreateDirectory(fileDir);
                File.WriteAllText(filePath, text);
            }
        }
    }

    private static string GetSafeDirectoryName(string name)
    {
        if (string.IsNullOrWhiteSpace(name)
            || name is "." or ".."
            || Path.IsPathRooted(name)
            || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new InvalidDataException($"Invalid compiler name in CLL archive: {name}");
        }

        return name;
    }

    private static string GetSafeOutputFilePath(string directory, string archivePath)
    {
        if (string.IsNullOrWhiteSpace(archivePath))
            throw new InvalidDataException("A CLL text file has an empty path.");

        var path = archivePath
            .Replace(Path.AltDirectorySeparatorChar, Path.DirectorySeparatorChar)
            .Replace('/', Path.DirectorySeparatorChar)
            .Replace('\\', Path.DirectorySeparatorChar);

        if (path.Split(Path.DirectorySeparatorChar)
            .Any(segment => segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
        {
            throw new InvalidDataException($"CLL text file path contains invalid characters: {archivePath}");
        }

        if (Path.IsPathRooted(path))
        {
            if (path[0] == Path.DirectorySeparatorChar)
                path = path.TrimStart(Path.DirectorySeparatorChar);
            else
                path = Path.GetFileName(path);
        }

        var fullDirectory = Path.GetFullPath(directory);
        var fullFilePath = Path.GetFullPath(Path.Combine(fullDirectory, path));
        var directoryPrefix = Path.EndsInDirectorySeparator(fullDirectory)
            ? fullDirectory
            : fullDirectory + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        if (!fullFilePath.StartsWith(directoryPrefix, comparison))
            throw new InvalidDataException($"CLL text file path escapes the output directory: {archivePath}");

        return fullFilePath;
    }

    private static void Log(string message)
    {
        Console.WriteLine(message);
    }
}
