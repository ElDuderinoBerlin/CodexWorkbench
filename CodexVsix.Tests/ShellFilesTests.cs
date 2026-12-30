using System;
using System.IO;
using CodexVsix.Services;
using Xunit;

namespace CodexVsix.Tests;

public sealed class ShellFilesTests
{
    [Fact]
    public void RemovesOwnAndAbandonedPagesOnly()
    {
        var directory = Path.Combine(Path.GetTempPath(), "shell-files-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            foreach (var name in new[] { "shell-old.html", "shell-open.html", "shell-own.html", "other.txt" })
                File.WriteAllText(Path.Combine(directory, name), name);
            File.SetLastWriteTimeUtc(Path.Combine(directory, "shell-old.html"), DateTime.UtcNow.AddDays(-8));
            File.SetLastWriteTimeUtc(Path.Combine(directory, "other.txt"), DateTime.UtcNow.AddDays(-8));

            ShellFiles.Delete(directory, "shell-*.html", ShellFiles.Abandoned);
            ShellFiles.Delete(directory, "shell-own.html", TimeSpan.Zero);
            ShellFiles.Delete(Path.Combine(directory, "missing"), "*", TimeSpan.Zero);

            Assert.False(File.Exists(Path.Combine(directory, "shell-old.html")));
            Assert.False(File.Exists(Path.Combine(directory, "shell-own.html")));
            Assert.True(File.Exists(Path.Combine(directory, "shell-open.html")));
            Assert.True(File.Exists(Path.Combine(directory, "other.txt")));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }
}
