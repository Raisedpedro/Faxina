namespace SweepKit.Core.Scanning;

/// <summary>Recursive size measurement that never follows reparse points.</summary>
public static class SizeCalculator
{
    public static (long SizeBytes, DateTime? LastWriteUtc) Measure(string path, CancellationToken cancellationToken = default)
    {
        if (File.Exists(path))
        {
            var file = new FileInfo(path);
            return (file.Length, file.LastWriteTimeUtc);
        }

        var size = DirectorySize(path, cancellationToken);
        DateTime? lastWrite = null;
        try
        {
            lastWrite = Directory.GetLastWriteTimeUtc(path);
        }
        catch
        {
            // Best effort only.
        }

        return (size, lastWrite);
    }

    public static long DirectorySize(string path, CancellationToken cancellationToken = default)
    {
        long total = 0;
        var stack = new Stack<string>();
        stack.Push(path);

        while (stack.Count > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var current = stack.Pop();

            try
            {
                foreach (var file in Directory.EnumerateFiles(current))
                {
                    try
                    {
                        var info = new FileInfo(file);
                        if ((info.Attributes & FileAttributes.ReparsePoint) == 0)
                        {
                            total += info.Length;
                        }
                    }
                    catch
                    {
                        // Skip files we cannot stat.
                    }
                }
            }
            catch (UnauthorizedAccessException)
            {
                continue;
            }
            catch (IOException)
            {
                continue;
            }

            try
            {
                foreach (var directory in Directory.EnumerateDirectories(current))
                {
                    try
                    {
                        if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) == 0)
                        {
                            stack.Push(directory);
                        }
                    }
                    catch
                    {
                        // Skip directories we cannot stat.
                    }
                }
            }
            catch (UnauthorizedAccessException)
            {
                // Ignore.
            }
            catch (IOException)
            {
                // Ignore.
            }
        }

        return total;
    }
}
