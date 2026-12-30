using System.Linq;
using System.Reflection;
using CodexVsix.Services;
using Xunit;

namespace CodexVsix.Tests;

public sealed class LocalizationCoverageTests
{
    [Theory]
    [InlineData("de-DE")]
    [InlineData("es-ES")]
    [InlineData("fr-FR")]
    [InlineData("pt-BR")]
    public void ComparisonAndInlineEditTextsAreTranslated(string language)
    {
        var english = new LocalizationService("en-US");
        var translated = new LocalizationService(language);
        var texts = typeof(LocalizationService).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(property => property.Name.StartsWith("Diff") || property.Name.StartsWith("InlineEdit")
                || property.Name is "StopUnconfirmedMessage" or "ComposerUnavailableMessage" or "AttachTextError").ToArray();

        Assert.True(texts.Length > 30);
        foreach (var text in texts)
        {
            Assert.False(string.IsNullOrWhiteSpace((string)text.GetValue(translated)!));
            Assert.NotEqual(text.GetValue(english), text.GetValue(translated));
        }
        Assert.Contains("12", string.Format(translated.DiffBlockAtLineFormat, 12));
    }
}
