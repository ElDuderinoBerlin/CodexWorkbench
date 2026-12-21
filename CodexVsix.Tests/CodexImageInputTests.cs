using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CodexVsix.Models;
using CodexVsix.Services;
using Newtonsoft.Json.Linq;
using Xunit;

namespace CodexVsix.Tests;

public sealed class CodexImageInputTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "CodexImageTest-" + Guid.NewGuid());
    public CodexImageInputTests() => Directory.CreateDirectory(_directory);
    public void Dispose() => Directory.Delete(_directory, true);

    private string Image(string name = "imagem ação 中文.png", BitmapEncoder? encoder = null)
    {
        var frame = BitmapSource.Create(2, 2, 96, 96, PixelFormats.Bgra32, null,
            new byte[] { 0, 0, 255, 255, 0, 255, 0, 255, 255, 0, 0, 255, 255, 255, 255, 255 }, 8);
        encoder ??= new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(frame));
        var path = Path.Combine(_directory, name);
        using var stream = File.Create(path);
        encoder.Save(stream);
        return path;
    }

    [Fact]
    public void PickerBinaryContractPreservesRealBytesAndUnicode()
    {
        var path = Image();
        var picked = CodexOfficialWebViewBridge.ToPickedFile(path);
        var reply = CodexOfficialWebViewBridge.ReadBinaryFile(new JObject { ["path"] = picked["fsPath"] });
        Assert.Equal(File.ReadAllBytes(path), Convert.FromBase64String(reply["contentsBase64"]!.Value<string>()!));
        Assert.Equal(reply["data"], reply["contentsBase64"]);
    }

    [Fact]
    public void AssistantImageBinaryContractReadsRendererDrivePathsAndFileUris()
    {
        var path = Image("Antwort #1 – ação 中文 %20.png");
        var expected = File.ReadAllBytes(path);
        var uri = "file:///" + path.Substring(0, 3).Replace('\\', '/')
            + string.Join("/", path.Substring(3).Split('\\').Select(Uri.EscapeDataString));
        foreach (var reference in new[]
        {
            path,
            "/" + path.Replace('\\', '/'),
            "\\" + path,
            uri
        })
        {
            Assert.Equal(path, CodexLocalFilePath.Resolve(reference));
            var response = CodexOfficialWebViewBridge.ReadBinaryFile(new JObject { ["path"] = reference });
            Assert.Equal(expected, Convert.FromBase64String(response["contentsBase64"]!.Value<string>()!));
            Assert.Equal(response["data"], response["contentsBase64"]);
        }
    }

    [Theory]
    [InlineData("turn/start")]
    [InlineData("turn/steer")]
    public void NormalizesAndDeduplicatesStructuredImagesWithoutChangingTextOrInput(string method)
    {
        var path = Image();
        var inline = CodexImageInputInliner.CreateInlineImage(path);
        var text = "# Files mentioned by the user:\n\n## photo.png: " + path + "\n\n## My request for Codex:\nlook";
        var request = new JObject { ["threadId"] = "t1", ["input"] = new JArray(
            new JObject { ["type"] = "text", ["text"] = text },
            new JObject { ["type"] = "localImage", ["path"] = "/" + path.Replace('\\', '/') }, inline) };
        var before = request.ToString();
        var result = (JObject)CodexImageInputInliner.InlineImages(method, request, _directory)!;
        Assert.Equal(before, request.ToString());
        var inputs = (JArray)result["input"]!;
        Assert.Equal(2, inputs.Count);
        Assert.Equal(text, inputs[0]!["text"]!.Value<string>());
        Assert.Equal(inline["url"], inputs[1]!["url"]);
    }

    [Fact]
    public void PlainTextMentionDoesNotUploadAFile()
    {
        var text = "# Files mentioned by the user:\n\n## photo.png: " + Image();
        var request = new JObject { ["input"] = new JArray(new JObject { ["type"] = "text", ["text"] = text }) };
        var result = CodexImageInputInliner.InlineImages("turn/start", request, _directory);
        Assert.True(JToken.DeepEquals(request, result));
    }

    [Fact]
    public void LegacyImageOnlySubmissionContainsTheImageBytes()
    {
        var path = Image();
        using var service = new CodexProcessService();
        var inputs = JArray.FromObject(service.BuildUserInput("", new CodexExtensionSettings(), _directory, new[] { path }, ""));
        var image = Assert.Single(inputs.OfType<JObject>(), item => item["type"]?.Value<string>() == "image");
        Assert.Equal(CodexImageInputInliner.CreateInlineImage(path)["url"], image["url"]);
    }

    [Fact]
    public void PreparedImageIsReusedWhileTheFileIsUnchanged()
    {
        var path = Image();
        var cache = new CodexImageInputInliner.PreparedLocalImages();
        var first = cache.GetOrPrepare(path);
        Assert.Same(first, cache.GetOrPrepare(path));

        // Force a new timestamp even when running on a filesystem with coarse timestamps.
        Image(Path.GetFileName(path), new JpegBitmapEncoder());
        File.SetLastWriteTimeUtc(path, first.LastWriteTime.AddMinutes(1));
        var updated = cache.GetOrPrepare(path);
        Assert.NotSame(first, updated);
        Assert.StartsWith("data:image/jpeg;", updated.ToImage()["url"]!.Value<string>());
        File.Delete(path);
        Assert.Throws<FileNotFoundException>(() => cache.GetOrPrepare(path));
    }

    [Fact]
    public async Task ClassicSubmissionRevalidatesAFileChangedAfterPickingIt()
    {
        var path = Image();
        using var service = new CodexProcessService();
        var thumbnail = await service.PrepareAttachmentImageAsync(path);
        Assert.NotNull(thumbnail);
        Assert.True(thumbnail.IsFrozen);
        File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
        Assert.Throws<InvalidDataException>(() => service.BuildUserInput("", new CodexExtensionSettings(), _directory, new[] { path }, ""));
    }

    [Fact]
    public void PreparedImageCacheRetainsMultipleLargeAttachmentsWithinTheTurnLimit()
    {
        var firstPath = WriteLargePng("first.png", seed: 1);
        var secondPath = WriteLargePng("second.png", seed: 2);
        var cache = new CodexImageInputInliner.PreparedLocalImages();
        var first = cache.GetOrPrepare(firstPath);
        var second = cache.GetOrPrepare(secondPath);

        Assert.True(first.Length > 10 * 1024 * 1024);
        Assert.True(second.Length > 10 * 1024 * 1024);
        Assert.Same(first, cache.GetOrPrepare(firstPath));
        Assert.Same(second, cache.GetOrPrepare(secondPath));
        Assert.Equal(224, first.CreateThumbnail()!.PixelWidth);
        Assert.Equal(224, second.CreateThumbnail()!.PixelWidth);
    }

    private string WriteLargePng(string name, int seed)
    {
        const int width = 2048;
        const int height = 1536;
        const int stride = width * 4;
        var pixels = new byte[height * stride];
        new Random(seed).NextBytes(pixels);
        var frame = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(frame));
        var path = Path.Combine(_directory, name);
        using var stream = File.Create(path);
        encoder.Save(stream);
        return path;
    }

    [Fact]
    public void DetectsActualFormatAndConvertsBmpForTransport()
    {
        Assert.StartsWith("data:image/jpeg;", CodexImageInputInliner.CreateInlineImage(Image("wrong.png", new JpegBitmapEncoder()))["url"]!.Value<string>());
        Assert.StartsWith("data:image/png;", CodexImageInputInliner.CreateInlineImage(Image("photo.bmp", new BmpBitmapEncoder()))["url"]!.Value<string>());
        Assert.StartsWith("data:image/gif;", CodexImageInputInliner.CreateInlineImage(Image("photo.gif", new GifBitmapEncoder()))["url"]!.Value<string>());
    }

    [Fact]
    public void RejectsCorruptEmptyMissingAndOversizedFiles()
    {
        var path = Path.Combine(_directory, "invalid.png");
        File.WriteAllBytes(path, new byte[] { 1, 2, 3 });
        Assert.Throws<InvalidDataException>(() => CodexImageInputInliner.CreateInlineImage(path));
        File.WriteAllBytes(path, Array.Empty<byte>());
        Assert.Throws<InvalidDataException>(() => CodexImageInputInliner.CreateInlineImage(path));
        using (var stream = File.Create(path)) stream.SetLength(CodexImageInputInliner.MaxImageBytes + 1L);
        Assert.Throws<InvalidDataException>(() => CodexImageInputInliner.CreateInlineImage(path));
        File.Delete(path);
        Assert.Throws<FileNotFoundException>(() => CodexImageInputInliner.CreateInlineImage(path));
    }

    [Theory]
    [InlineData("data:image/png;base64,%%invalid%%")]
    [InlineData("data:image/png,raw")]
    [InlineData("data:image/png;base64,AQID")]
    public void RejectsInvalidInlineData(string url)
    {
        var request = new JObject { ["input"] = new JArray(new JObject { ["type"] = "image", ["url"] = url }) };
        Assert.Throws<InvalidDataException>(() => CodexImageInputInliner.InlineImages("turn/start", request, _directory));
    }
}
