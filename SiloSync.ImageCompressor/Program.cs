using ImageMagick;

if (args.Length > 0 && args[0].Equals("--lossy-copy", StringComparison.OrdinalIgnoreCase))
{
    Environment.ExitCode = LossyCopy.Run(args);
    WaitForExit();
    return;
}

if (args.Length == 0 || !args[0].Equals("--lossless", StringComparison.OrdinalIgnoreCase))
{
    string[] inPlaceArgs = args;
    if (args.Length == 0)
    {
        Console.WriteLine("Lossy JPEG compression replaces originals and permanently reduces image quality.");
        Console.Write("Source directory: ");
        var source = Console.ReadLine()?.Trim().Trim('"');
        Console.Write("JPEG quality (1-100; press Enter for 85): ");
        var quality = Console.ReadLine()?.Trim();

        if (string.IsNullOrWhiteSpace(source) || quality is null)
        {
            Console.Error.WriteLine("Source and quality input are required. No images were modified.");
            Environment.ExitCode = 1;
            WaitForExit();
            return;
        }

        inPlaceArgs = string.IsNullOrEmpty(quality) ? [source] : [source, quality];
    }

    Environment.ExitCode = LossyInPlace.Run(inPlaceArgs);
    WaitForExit();
    return;
}

if (args.Length != 2)
{
    Console.Error.WriteLine("Usage: --lossless <directory> (modifies files in place)");
    Environment.ExitCode = 1;
    WaitForExit();
    return;
}

var root = args[1];
string[] extensions = [".jpg", ".jpeg"];

Log("INFO", $"Starting lossless JPEG compression in: {root}");

if (!Directory.Exists(root))
{
    Log("ERROR", "Directory does not exist.");
    Console.WriteLine("Press any key to exit...");
    Console.ReadKey();
    return;
}

var files = Directory.EnumerateFiles(root, "*.*", SearchOption.AllDirectories)
    .Where(f => extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase))
    .ToList();

Log("INFO", $"Found {files.Count} image(s).");

var optimizer = new ImageOptimizer { OptimalCompression = true };
long totalBefore = 0, totalSaved = 0;
int processed = 0, failed = 0, index = 0;

foreach (var file in files)
{
    index++;
    try
    {
        var info = new FileInfo(file);
        var before = info.Length;
        var lastWrite = info.LastWriteTimeUtc;
        var wasReadOnly = info.IsReadOnly;
        if (wasReadOnly) info.IsReadOnly = false;

        optimizer.LosslessCompress(file);

        var after = new FileInfo(file).Length;
        File.SetLastWriteTimeUtc(file, lastWrite);
        if (wasReadOnly) new FileInfo(file).IsReadOnly = true;

        totalBefore += before;
        totalSaved += before - after;
        processed++;

        Log("OK", $"[{index}/{files.Count}] {file} | {FormatSize(before)} -> {FormatSize(after)} (saved {FormatSize(before - after)})");
    }
    catch (Exception ex)
    {
        failed++;
        Log("ERROR", $"[{index}/{files.Count}] {file} | {ex.Message}");
    }
}

var percent = totalBefore > 0 ? totalSaved * 100.0 / totalBefore : 0;
Log("INFO", $"Done. Processed: {processed}, Failed: {failed}, Total saved: {FormatSize(totalSaved)} ({percent:F2}%).");
WaitForExit();

static void WaitForExit()
{
    if (!Console.IsInputRedirected)
    {
        Console.WriteLine("Press any key to exit...");
        Console.ReadKey();
    }
}

static void Log(string level, string message)
{
    var previous = Console.ForegroundColor;
    Console.ForegroundColor = level switch
    {
        "ERROR" => ConsoleColor.Red,
        "OK" => ConsoleColor.Green,
        _ => previous
    };
    Console.WriteLine($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{level}] {message}");
    Console.ForegroundColor = previous;
}

static string FormatSize(long bytes)
{
    string[] units = ["B", "KB", "MB", "GB"];
    double size = bytes;
    int unit = 0;
    while (Math.Abs(size) >= 1024 && unit < units.Length - 1)
    {
        size /= 1024;
        unit++;
    }
    return $"{size:F2} {units[unit]}";
}
