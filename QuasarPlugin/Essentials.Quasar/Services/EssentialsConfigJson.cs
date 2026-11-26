#nullable enable
using System.Text.Json;

namespace EssentialsQuasar.Services;

/// <summary>
/// Reads option values out of a config.get response. The server serializes
/// config with Newtonsoft, so option names are PascalCase while most companion
/// payloads use explicit camelCase; matching is case-insensitive.
/// </summary>
internal static class EssentialsConfigJson
{
    public static string FirstLogChannel(JsonElement response)
    {
        if (
            !TryGetProperty(response, "config", out JsonElement config)
            || !TryGetProperty(config, "DiscordLogHandlers", out JsonElement handlers)
            || handlers.ValueKind != JsonValueKind.Array
        )
            return "";

        foreach (JsonElement handler in handlers.EnumerateArray())
        {
            if (
                TryGetProperty(handler, "Enabled", out JsonElement enabled)
                && enabled.ValueKind == JsonValueKind.False
            )
                continue;

            string channelId = ReadString(handler, "ChannelId");
            if (channelId.Length > 0)
                return channelId;
        }

        return "";
    }

    private static bool TryGetProperty(
        JsonElement element,
        string name,
        out JsonElement value
    )
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty(name, out value))
                return true;

            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (
                    string.Equals(
                        property.Name,
                        name,
                        StringComparison.OrdinalIgnoreCase
                    )
                )
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    private static string ReadString(JsonElement element, string name) =>
        TryGetProperty(element, name, out JsonElement value)
            ? value.GetString() ?? ""
            : "";
}
