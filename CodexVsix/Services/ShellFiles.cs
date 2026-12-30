using System;
using System.IO;

namespace CodexVsix.Services;

// Every chat window writes its own shell page. Pages of closed or crashed instances have no owner.
internal static class ShellFiles
{
    internal static readonly TimeSpan Abandoned = TimeSpan.FromDays(7);

    internal static void Delete(string directory, string pattern, TimeSpan minimumAge)
    {
        try
        {
            if (!Directory.Exists(directory)) return;
            var limit = DateTime.UtcNow - minimumAge;
            foreach (var file in Directory.EnumerateFiles(directory, pattern))
            {
                try { if (File.GetLastWriteTimeUtc(file) <= limit) File.Delete(file); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
