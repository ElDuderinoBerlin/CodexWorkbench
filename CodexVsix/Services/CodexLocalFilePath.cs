using System;
using System.IO;

namespace CodexVsix.Services;

internal static class CodexLocalFilePath
{
    internal static string Resolve(string reference, string? workingDirectory = null)
    {
        var path = reference;
        // Raw Windows paths can contain literal percent sequences. Only URL
        // inputs need decoding, and their escaped path is decoded exactly once.
        if (path.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
            && Uri.TryCreate(path, UriKind.Absolute, out var uri) && uri.IsFile)
        {
            path = Uri.UnescapeDataString(uri.GetComponents(UriComponents.Path, UriFormat.UriEscaped));
            if (!string.IsNullOrEmpty(uri.Host))
                path = "//" + uri.Host + "/" + path.TrimStart('/');
        }

        // The bundled WebView uses URL-style drive paths, such as /C:/images/a.png.
        // System.IO expects the drive letter at the beginning of a Windows path.
        if (path.Length >= 4
            && (path[0] == '/' || path[0] == '\\')
            && char.IsLetter(path[1]) && path[2] == ':'
            && (path[3] == '/' || path[3] == '\\'))
            path = path.Substring(1);

        path = path.Replace('/', Path.DirectorySeparatorChar);
        if (!Path.IsPathRooted(path) && !string.IsNullOrEmpty(workingDirectory))
            path = Path.Combine(workingDirectory, path);
        return Path.GetFullPath(path);
    }
}
