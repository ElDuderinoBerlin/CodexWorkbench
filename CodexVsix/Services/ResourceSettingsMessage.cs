using Newtonsoft.Json.Linq;
using Workbench.Resources;

namespace CodexVsix.Services;

internal static class ResourceSettingsMessage
{
    internal static JObject Handle(JObject message)
    {
        bool saved = (string?)message["type"] == "resource-settings-request" ||
            (message["key"]?.Type == JTokenType.String && message["value"]?.Type == JTokenType.Integer &&
             int.TryParse(message["value"]!.ToString(), out int value) &&
             ResourceSettings.Save((string)message["key"]!, value));
        var settings = ResourceSettings.Read();
        return new JObject
        {
            ["type"] = "resource-settings-state",
            ["saved"] = saved,
            ["enabled"] = settings.Enabled,
            ["shared"] = settings.Shared,
            ["lowPriority"] = settings.LowPriority,
            ["cpu"] = settings.Cpu,
            ["build"] = settings.Build,
            ["monitor"] = settings.Monitor,
            ["queue"] = settings.Queue,
            ["jobs"] = settings.Jobs,
            ["sharedTests"] = settings.SharedTests,
            ["tests"] = settings.Tests
        };
    }
}
