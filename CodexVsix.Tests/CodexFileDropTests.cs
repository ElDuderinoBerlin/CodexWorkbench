using System;
using System.IO;
using System.Text;
using System.Windows;
using CodexVsix.UI;
using Xunit;

namespace CodexVsix.Tests;

public sealed class CodexFileDropTests
{
    [Fact]
    public void DirectoryDropsReturnNamesWithoutEnumeratingTheirContents()
    {
        using var temp = new TemporaryDirectory();
        var folder = Directory.CreateDirectory(Path.Combine(temp.Path, "Views")).FullName;
        var other = Directory.CreateDirectory(Path.Combine(temp.Path, "Bilder.png")).FullName;
        var nestedFile = Path.Combine(folder, "AddressView.cs");
        File.WriteAllText(nestedFile, "test");
        var file = Path.Combine(temp.Path, "App.cs");
        File.WriteAllText(file, "test");
        var drop = new DataObject(DataFormats.FileDrop, new[] { folder, other });
        Assert.True(CodexFileDrop.CanHandleNativeDrop(drop));
        Assert.True(CodexFileDrop.IsReferenceDrop(drop));
        var content = CodexFileDrop.ClassifyPaths(new[] { folder, folder + Path.DirectorySeparatorChar, other, file });
        Assert.Equal(new[] { "Views", "Bilder.png" }, content.Names);
        Assert.Equal(new[] { file }, content.Files);
        Assert.DoesNotContain(nestedFile, content.Files);
    }

    [Fact]
    public void NativeDropRecognizesExplorerFilesAndVisualStudioReferences()
    {
        var files = new DataObject(DataFormats.FileDrop, new[] { @"C:\src\one.cs", @"C:\src\two.txt" });
        var mixed = new DataObject(DataFormats.FileDrop, new[] { @"C:\src\one.cs", @"C:\src\image.png" });
        var project = new DataObject("CF_VSREFPROJECTITEMS", new MemoryStream());

        Assert.True(CodexFileDrop.CanHandleNativeDrop(files));
        Assert.True(CodexFileDrop.CanHandleNativeDrop(mixed));
        Assert.True(CodexFileDrop.IsSupportedImage(@"C:\src\image.PNG"));
        Assert.False(CodexFileDrop.IsSupportedImage(@"C:\src\one.cs"));
        Assert.True(CodexFileDrop.CanHandleNativeDrop(project));
        foreach (var format in new[] { "CF_VSREFPROJECTS", "CF_VSSTGPROJECTS" })
        {
            var root = new DataObject(format, new MemoryStream());
            Assert.True(CodexFileDrop.IsSolutionExplorerDrop(root));
            Assert.True(CodexFileDrop.CanHandleNativeDrop(root));
        }
    }

    [Fact]
    public void ReadsAllUnicodeSolutionExplorerProjectReferences()
    {
        var entries = new[] { "project|C:\\src\\über.cs", "project|C:\\src\\second.cs" };
        var data = Encoding.Unicode.GetBytes(string.Join("\0", entries) + "\0\0");
        var bytes = new byte[20 + data.Length];
        Buffer.BlockCopy(BitConverter.GetBytes(20), 0, bytes, 0, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(1), 0, bytes, 16, 4);
        Buffer.BlockCopy(data, 0, bytes, 20, data.Length);

        Assert.Equal(entries, CodexFileDrop.ReadProjectReferences(bytes));
        Assert.Empty(CodexFileDrop.ReadProjectReferences(new byte[20]));
    }

    [Fact]
    public void AttachmentPathsMustBeExistingAbsoluteFilesAndAreDeduplicated()
    {
        var first = Path.GetTempFileName();
        var second = Path.GetTempFileName();
        try
        {
            var files = CodexFileDrop.ExistingFiles(new[]
            {
                first, second, first.ToUpperInvariant(), first + ".missing", "relative.txt", Path.GetDirectoryName(first)!
            });
            Assert.Equal(new[] { first, second }, files);
        }
        finally
        {
            File.Delete(first);
            File.Delete(second);
        }
    }
}
