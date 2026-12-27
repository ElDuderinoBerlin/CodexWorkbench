using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using Newtonsoft.Json;

namespace CodexVsix.UI;

internal static class ChatSpelling
{
    [ComImport, Guid("8E018A9D-2415-4677-BF08-794EA61F94BB"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFactory
    {
        IEnumString GetSupportedLanguages();
        [return: MarshalAs(UnmanagedType.Bool)]
        bool IsSupported([MarshalAs(UnmanagedType.LPWStr)] string language);
        IChecker CreateSpellChecker([MarshalAs(UnmanagedType.LPWStr)] string language);
    }

    [ComImport, Guid("B6FD0B71-E2BC-4653-8D05-F197E412770B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IChecker
    {
        [return: MarshalAs(UnmanagedType.LPWStr)]
        string GetLanguageTag();
        IErrors Check([MarshalAs(UnmanagedType.LPWStr)] string text);
        IEnumString Suggest([MarshalAs(UnmanagedType.LPWStr)] string word);
    }

    [ComImport, Guid("803E3BD4-2828-4410-8290-418D1D73C762"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IErrors
    {
        [return: MarshalAs(UnmanagedType.Interface)]
        object Next();
    }

    internal static async Task AddSuggestionsAsync(CoreWebView2 core, CoreWebView2ContextMenuRequestedEventArgs args, string language)
    {
        if (!args.ContextMenuTarget.IsEditable) return;
        using var deferral = args.GetDeferral();
        try
        {
            var json = await core.ExecuteScriptAsync("window.workbenchSpelling?.word()");
            var word = JsonConvert.DeserializeObject<string>(json);
            if (string.IsNullOrWhiteSpace(word) || word!.Length > 80) return;
            var suggestions = await Task.Run(() => Suggestions(language, word!));
            if (suggestions.Length == 0) return;

            var items = args.MenuItems;
            for (var index = items.Count - 1; index >= 0; index--)
                if (items[index].Name == "spellCheck") items.RemoveAt(index);
            for (var index = 0; index < suggestions.Length; index++)
            {
                var suggestion = suggestions[index];
                var item = core.Environment.CreateContextMenuItem(suggestion, null, CoreWebView2ContextMenuItemKind.Command);
                item.CustomItemSelected += (_, _) => { _ = ReplaceAsync(core, word!, suggestion); };
                items.Insert(index, item);
            }
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or JsonException)
        {
            // The browser menu remains available if a dictionary or the editor is unavailable.
        }
    }

    private static async Task ReplaceAsync(CoreWebView2 core, string word, string suggestion)
    {
        var script = "window.workbenchSpelling?.replace(" + JsonConvert.ToString(word)
            + "," + JsonConvert.ToString(suggestion) + ")";
        try { await core.ExecuteScriptAsync(script); }
        catch (InvalidOperationException) { }
        catch (COMException) { }
    }

    internal static string[] Suggestions(string language, string word)
    {
        var type = Type.GetTypeFromCLSID(new Guid("7AB36653-1796-484B-BDFA-E74F1DB7C1DC"));
        var factory = (IFactory)Activator.CreateInstance(type);
        if (!factory.IsSupported(language)) return Array.Empty<string>();
        var checker = factory.CreateSpellChecker(language);
        if (checker.Check(word).Next() == null) return Array.Empty<string>();
        var values = checker.Suggest(word);
        var result = new List<string>();
        var next = new string[1];
        while (result.Count < 5 && values.Next(1, next, IntPtr.Zero) == 0) result.Add(next[0]);
        return result.ToArray();
    }
}
