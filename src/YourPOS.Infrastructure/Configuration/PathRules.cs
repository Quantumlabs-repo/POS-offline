namespace YourPOS.Infrastructure.Configuration;

internal static class PathRules
{
    /// <summary>
    /// True for a fully qualified path on the current OS, and also for Windows drive (<c>E:\x</c>) and UNC
    /// (<c>\\server\share</c>) forms so machine files validate identically in Linux tests.
    /// </summary>
    public static bool IsAbsolute(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        if (Path.IsPathFullyQualified(path))
        {
            return true;
        }

        var isDrivePath = path.Length >= 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] is '\\' or '/';
        var isUncPath = path.StartsWith(@"\\", StringComparison.Ordinal) && path.Length > 2;
        return isDrivePath || isUncPath;
    }
}
