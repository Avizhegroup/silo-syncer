using System.Globalization;
using ImageMagick;

internal static class LossyCopy
{
    public static int Run(string[] args)
    {
        if (args.Length is < 3 or > 4 ||
            (args.Length == 4 && (!uint.TryParse(args[3], NumberStyles.None, CultureInfo.InvariantCulture, out var parsedQuality) || parsedQuality is < 1 or > 100)))
        {
            Console.Error.WriteLine("Usage: --lossy-copy <source-directory> <output-directory> [quality 1-100; default 85]");
            return 1;
        }

        var quality = args.Length == 4 ? uint.Parse(args[3], CultureInfo.InvariantCulture) : 85u;

        try
        {
            var source = Path.TrimEndingDirectorySeparator(Path.GetFullPath(args[1]));
            var output = Path.TrimEndingDirectorySeparator(Path.GetFullPath(args[2]));
            if (!Directory.Exists(source))
            {
                Console.Error.WriteLine($"Source directory does not exist: {source}");
                return 1;
            }

            if (IsSameOrChild(source, output) || IsSameOrChild(output, source))
            {
                Console.Error.WriteLine("Source and output must be separate directories; neither may contain the other.");
                return 1;
            }

            EnsureNoReparsePoints(source);
            EnsureNoReparsePoints(output);

            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                AttributesToSkip = FileAttributes.ReparsePoint,
                IgnoreInaccessible = false
            };
            var files = Directory.EnumerateFiles(source, "*", options)
                .Where(file => Path.GetExtension(file).Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                               Path.GetExtension(file).Equals(".jpeg", StringComparison.OrdinalIgnoreCase))
                .ToList();

            Console.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Copying {files.Count} JPEG(s) from {source} to {output} at quality {quality}. Originals are not modified.");
            Console.WriteLine("JPEG re-encoding is lossy. Existing output files will not be overwritten.");

            long totalBefore = 0, totalAfter = 0;
            var failed = 0;
            for (var index = 0; index < files.Count; index++)
            {
                var file = files[index];
                var destination = Path.Combine(output, Path.GetRelativePath(source, file));
                try
                {
                    var (before, after, keptOriginal) = CopyImage(file, destination, quality);
                    totalBefore += before;
                    totalAfter += after;
                    Console.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [OK] [{index + 1}/{files.Count}] {file} | {before:N0} -> {after:N0} bytes{(keptOriginal ? " (original copied; re-encoding was not smaller)" : "")}");
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or MagickException or ArgumentException)
                {
                    failed++;
                    Console.Error.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [ERROR] [{index + 1}/{files.Count}] {file} | {ex.Message}");
                }
            }

            var savedPercent = totalBefore == 0 ? 0 : (totalBefore - totalAfter) * 100.0 / totalBefore;
            Console.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Done. Copied: {files.Count - failed}, failed: {failed}. Successful JPEGs: {totalBefore:N0} -> {totalAfter:N0} bytes, saved {savedPercent:F2}%.");
            if (failed > 0)
                Console.Error.WriteLine("Totals exclude failed files; this is not the size of a complete copy.");
            return failed == 0 ? 0 : 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Console.Error.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [ERROR] {ex.Message}");
            return 1;
        }
    }

    private static bool IsSameOrChild(string parent, string path)
    {
        var relative = Path.GetRelativePath(parent, path);
        return relative == "." || (!Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal));
    }

    private static void EnsureNoReparsePoints(string path)
    {
        for (var directory = new DirectoryInfo(path); directory is not null; directory = directory.Parent)
        {
            if (directory.Exists && (directory.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException($"Directory links are not supported: {directory.FullName}");
        }
    }

    private static (long Before, long After, bool KeptOriginal) CopyImage(string source, string destination, uint quality)
    {
        var destinationDirectory = Path.GetDirectoryName(destination)!;
        EnsureNoReparsePoints(destinationDirectory);
        Directory.CreateDirectory(destinationDirectory);
        var temporary = Path.Combine(destinationDirectory, $".silosync-{Guid.NewGuid():N}.tmp");
        var createdTemporary = false;
        try
        {
            var before = new FileInfo(source).Length;
            using (var image = new MagickImage(source))
            {
                using var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                createdTemporary = true;
                JpegCompression.Write(image, stream, quality);
            }

            var after = new FileInfo(temporary).Length;
            var keptOriginal = after >= before;
            if (keptOriginal)
            {
                File.Copy(source, temporary, true);
                after = before;
            }

            File.SetLastWriteTimeUtc(temporary, File.GetLastWriteTimeUtc(source));
            File.Move(temporary, destination);
            createdTemporary = false;
            return (before, after, keptOriginal);
        }
        finally
        {
            if (createdTemporary)
            {
                try
                {
                    File.Delete(temporary);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Console.Error.WriteLine($"[ERROR] Could not remove temporary file {temporary}: {ex.Message}");
                }
            }
        }
    }
}
