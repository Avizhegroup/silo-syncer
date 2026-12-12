using System.Globalization;
using ImageMagick;

internal static class LossyInPlace
{
    public static int Run(string[] args)
    {
        if (args.Length is < 1 or > 2 || string.IsNullOrWhiteSpace(args[0]) ||
            (args.Length == 2 && (!uint.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out var value) || value is < 1 or > 100)))
        {
            Console.Error.WriteLine("Usage: <source-directory> [quality 1-100; default 85]");
            return 1;
        }

        var quality = args.Length == 2 ? uint.Parse(args[1], CultureInfo.InvariantCulture) : 85u;
        try
        {
            var source = Path.GetFullPath(args[0]);
            if (!Directory.Exists(source))
            {
                Console.Error.WriteLine($"Source directory does not exist: {source}");
                return 1;
            }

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

            Console.WriteLine($"Found {files.Count} JPEG(s) in {source}; quality {quality}.");
            Console.WriteLine("WARNING: Originals will be replaced without backups. Loss of image quality is permanent.");
            Console.Write("Type YES to continue: ");
            if (!string.Equals(Console.ReadLine()?.Trim(), "YES", StringComparison.Ordinal))
            {
                Console.Error.WriteLine("Cancelled. No images were modified.");
                return 1;
            }

            long totalBefore = 0, totalAfter = 0;
            var failed = 0;
            for (var index = 0; index < files.Count; index++)
            {
                var file = files[index];
                try
                {
                    var (before, after, keptOriginal) = Compress(file, quality);
                    totalBefore += before;
                    totalAfter += after;
                    Console.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [OK] [{index + 1}/{files.Count}] {file} | {before:N0} -> {after:N0} bytes{(keptOriginal ? " (original retained; output was not smaller)" : "")}");
                }
                catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or MagickException or ArgumentException)
                {
                    failed++;
                    Console.Error.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [ERROR] [{index + 1}/{files.Count}] {file} | {ex.Message}");
                }
            }

            var savedPercent = totalBefore == 0 ? 0 : (totalBefore - totalAfter) * 100.0 / totalBefore;
            Console.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] Done. Processed: {files.Count - failed}, failed: {failed}. Successful JPEGs: {totalBefore:N0} -> {totalAfter:N0} bytes, saved {savedPercent:F2}%.");
            if (failed > 0)
                Console.Error.WriteLine("Totals exclude failed files.");
            return failed == 0 ? 0 : 1;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            Console.Error.WriteLine($"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] [ERROR] {ex.Message}");
            return 1;
        }
    }

    private static (long Before, long After, bool KeptOriginal) Compress(string path, uint quality)
    {
        var info = new FileInfo(path);
        var before = info.Length;
        var lastWrite = info.LastWriteTimeUtc;
        var attributes = info.Attributes;
        if ((attributes & (FileAttributes.ReadOnly | FileAttributes.ReparsePoint)) != 0)
            throw new IOException("Read-only files and links cannot be replaced.");

        var temporary = Path.Combine(info.DirectoryName!, $".silosync-{Guid.NewGuid():N}.tmp");
        var createdTemporary = false;
        try
        {
            using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var image = new MagickImage(input))
            {
                using var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                createdTemporary = true;
                JpegCompression.Write(image, output, quality);
                output.Flush(true);
            }

            var after = new FileInfo(temporary).Length;
            if (after >= before)
                return (before, before, true);

            using (var encoded = new MagickImage(temporary))
            {
                if (encoded.Format != MagickFormat.Jpeg)
                    throw new InvalidDataException("Compressed output is not a JPEG image.");
            }

            info.Refresh();
            if (!info.Exists || info.Length != before || info.LastWriteTimeUtc != lastWrite || info.Attributes != attributes)
                throw new IOException("The original file changed during compression; it was not replaced.");

            File.SetLastWriteTimeUtc(temporary, lastWrite);
            File.Replace(temporary, path, null);
            createdTemporary = false;
            return (before, after, false);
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
