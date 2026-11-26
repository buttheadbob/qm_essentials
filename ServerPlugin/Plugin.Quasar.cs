using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Linq;
using PluginSdk.Commands;
using Sandbox;
using Sandbox.Game;
using Sandbox.Game.World;
using ServerPlugin.Features.Administration;
using ServerPlugin.Features.Core;
using Shared.Config;
using VRage.Game.ModAPI;
using VRageMath;

namespace ServerPlugin;

// The Quasar companion surface. Quasar.Agent finds these members by name, so the
// plugin does not need a Magnetar.Protocol reference. Every operation returns JSON;
// game state is always read or written on the game thread.
public partial class Plugin
{
    public static string CompanionPluginIdValue => ServerIdentity.CompanionPluginId;

    // The Quasar editor selects enums by name; the game config itself still
    // binds names and numbers through Newtonsoft.
    private static readonly JsonSerializerSettings ConfigJsonSettings = new JsonSerializerSettings
    {
        Converters = { new StringEnumConverter() },
    };

    /// <summary>Identifies this plugin to Quasar's companion channel.</summary>
    public string QuasarCompanionPluginId => CompanionPluginIdValue;

    public Task<string> HandleQuasarCompanionRequestAsync(
        string operation,
        string payloadJson,
        CancellationToken cancellationToken
    )
    {
        switch ((operation ?? "").Trim().ToLowerInvariant())
        {
            case "status":
                return OnGameThread(Status, "status");
            case "commands.list":
                return Task.FromResult(CommandsJson());
            case "players.list":
                return OnGameThread(PlayersJson, "players.list");
            case "config.get":
                return OnGameThread(ConfigJson, "config.get");
            case "autocommands.snapshot":
                return OnGameThread(AutoCommandsJson, "autocommands.snapshot");
            case "config.schema":
                return Task.FromResult(ConfigSchemaJson());
            case "config.apply":
                return OnGameThread(() => ApplyConfig(payloadJson), "config.apply");
            case "command.run":
                return OnGameThread(() => CommandRun(payloadJson), "command.run");
            case "config.check":
                return OnGameThread(() => ConfigCheckJson(), "config.check");
            case "permissions.check":
                return OnGameThread(() => PermissionsCheck(payloadJson), "permissions.check");
            case "permissions.check-discord":
                return OnGameThread(
                    () => PermissionsCheckDiscord(payloadJson),
                    "permissions.check-discord"
                );
            case "homes.list":
                return OnGameThread(() => HomesList(payloadJson), "homes.list");
            case "homes.delete":
                return OnGameThread(() => HomesDelete(payloadJson), "homes.delete");
            case "homes.clear":
                return OnGameThread(() => HomesClear(payloadJson), "homes.clear");
            case "homes.export":
                return OnGameThread(() => HomesExport(payloadJson), "homes.export");
            case "homes.import":
                return OnGameThread(() => HomesImport(payloadJson), "homes.import");
            case "homes.export-all":
                return OnGameThread(HomesExportAll, "homes.export-all");
            case "homes.import-all":
                return OnGameThread(() => HomesImportAll(payloadJson), "homes.import-all");
            case "log.drain":
                return Task.FromResult(DiscordLogRelay.DrainJson(ReadInt(payloadJson, "max", 100)));
            case "log.clear":
                DiscordLogRelay.Clear();
                return Task.FromResult(JsonOk("Log buffer cleared."));
            case "import.sources":
                return Task.Run(ImportSourcesJson);
            case "import.check":
                return Task.Run(() => ImportCheckJson(payloadJson));
            case "import.apply":
                return OnGameThread(() => ImportApplyJson(payloadJson), "import.apply");
            default:
                return Task.FromResult(
                    JsonConvert.SerializeObject(
                        new { success = false, error = $"Unknown operation '{operation}'." }
                    )
                );
        }
    }

    private static Task<string> OnGameThread(Func<string> action, string name)
    {
        TaskCompletionSource<string> completion = new TaskCompletionSource<string>();
        MySandboxGame.Static.Invoke(
            () =>
            {
                try
                {
                    completion.TrySetResult(action());
                }
                catch (Exception e)
                {
                    Instance?.Log.Warning(e, "Quasar companion operation {0} failed", name);
                    completion.TrySetResult(
                        JsonConvert.SerializeObject(new { success = false, error = e.Message })
                    );
                }
            },
            "Essentials:" + name
        );
        return completion.Task;
    }

    private static string Status()
    {
        return JsonConvert.SerializeObject(
            new
            {
                success = true,
                plugin = CompanionPluginIdValue,
                version = typeof(Plugin).Assembly.GetName().Version?.ToString() ?? "",
                enabled = Instance?.PluginConfig?.Enabled == true,
                worldLoaded = MySession.Static?.Ready == true,
                sessionName = MySession.Static?.Name ?? "",
                configPath = PluginPaths.ConfigFile,
                pendingLogs = DiscordLogRelay.PendingCount,
            }
        );
    }

    private static string ConfigJson()
    {
        return JsonConvert.SerializeObject(
            new { success = true, config = Instance?.PluginConfig },
            ConfigJsonSettings
        );
    }

    private static string AutoCommandsJson()
    {
        return JsonConvert.SerializeObject(
            new
            {
                success = true,
                snapshot = Instance?.AutoCommands?.Snapshot(),
            }
        );
    }

    private static string ConfigSchemaJson()
    {
        PluginConfig defaults = new PluginConfig();
        List<object> options = new List<object>();

        foreach (
            PropertyInfo property in typeof(PluginConfig).GetProperties(
                BindingFlags.Public | BindingFlags.Instance
            )
        )
        {
            if (!property.CanRead || !property.CanWrite)
                continue;

            PluginSdk.Config.ConfigOptionAttribute option =
                property.GetCustomAttribute<PluginSdk.Config.ConfigOptionAttribute>(true);
            if (option == null)
                continue;

            Type type = property.PropertyType;
            Type element = type.IsGenericType ? type.GetGenericArguments()[0] : type;
            string kind =
                type == typeof(bool) ? "bool"
                : type == typeof(string) ? "string"
                : type == typeof(int) ? "int"
                : type == typeof(long) ? "long"
                : type == typeof(float) ? "float"
                : type == typeof(double) ? "double"
                : type.IsEnum ? "enum"
                : type.IsGenericType ? "list"
                : "struct";

            List<string> enumValues = new List<string>();
            List<string> enumCaptions = new List<string>();
            if (element.IsEnum)
                EnumOptions(element, enumValues, enumCaptions);

            List<object> itemFields = new List<object>();
            string itemCaption = "";
            if (type.IsGenericType && element != typeof(string) && !element.IsPrimitive)
                (itemFields, itemCaption) = StructFields(element);

            options.Add(
                new
                {
                    name = property.Name,
                    label = SplitLabel(property.Name),
                    description = option.Description,
                    section = option.Parent,
                    kind,
                    elementKind = element.IsEnum ? "enum" : element.Name,
                    enumValues,
                    enumCaptions,
                    multiline =
                        property.GetCustomAttribute<PluginSdk.Config.StringOptionAttribute>(true)
                            is { Multiline: true },
                    min = ReadRange(option, "Min"),
                    max = ReadRange(option, "Max"),
                    value = property.GetValue(defaults),
                    itemFields,
                    itemCaption,
                }
            );
        }

        List<object> sections = new List<object>();
        foreach (
            PluginSdk.Config.SectionAttribute section in typeof(PluginConfig).GetCustomAttributes<
                PluginSdk.Config.SectionAttribute
            >(false)
        )
        {
            sections.Add(new { id = section.Id, tab = section.Parent, label = section.Caption });
        }

        List<object> tabs = new List<object>();
        foreach (
            PluginSdk.Config.TabAttribute tab in typeof(PluginConfig).GetCustomAttributes<
                PluginSdk.Config.TabAttribute
            >(false)
        )
        {
            tabs.Add(new { id = tab.Id, label = tab.Caption });
        }

        return JsonConvert.SerializeObject(
            new
            {
                success = true,
                tabs,
                sections,
                options,
            },
            ConfigJsonSettings
        );
    }

    private static (List<object> Fields, string Caption) StructFields(Type element)
    {
        List<object> fields = new List<object>();
        string caption = "";
        foreach (
            PropertyInfo member in element.GetProperties(
                BindingFlags.Public | BindingFlags.Instance
            )
        )
        {
            PluginSdk.Config.StructMemberAttribute attribute =
                member.GetCustomAttribute<PluginSdk.Config.StructMemberAttribute>(true);
            if (attribute == null)
                continue;

            Type memberType = member.PropertyType;
            Type memberElement = memberType.IsGenericType
                ? memberType.GetGenericArguments()[0]
                : memberType;
            string kind =
                memberType == typeof(bool) ? "bool"
                : memberType == typeof(string) ? "string"
                : memberType == typeof(int) ? "int"
                : memberType == typeof(long) ? "long"
                : memberType == typeof(float) ? "float"
                : memberType == typeof(double) ? "double"
                : memberType.IsEnum ? "enum"
                : memberType.IsGenericType ? "list"
                : "struct";

            List<string> enumValues = new List<string>();
            List<string> enumCaptions = new List<string>();
            if (memberType.IsEnum)
                EnumOptions(memberType, enumValues, enumCaptions);
            bool isFlags =
                memberType.IsEnum
                && memberType.IsDefined(typeof(FlagsAttribute), inherit: false);

            List<object> itemFields = new List<object>();
            string itemCaption = "";
            if (
                memberType.IsGenericType
                && memberElement != typeof(string)
                && !memberElement.IsPrimitive
            )
                (itemFields, itemCaption) = StructFields(memberElement);

            List<string> suggestions = new List<string>();
            List<string> suggestionCaptions = new List<string>();
            bool allowCustom = false;
            if (
                memberType == typeof(string)
                && string.Equals(member.Name, "Condition", StringComparison.Ordinal)
                && (
                    string.Equals(element.Name, "CleanupTarget", StringComparison.Ordinal)
                    || string.Equals(element.Name, "PresetCondition", StringComparison.Ordinal)
                )
            )
            {
                foreach ((string suggestionName, string suggestionCaption) in EssentialsModule.ConditionOptions())
                {
                    suggestions.Add(suggestionName);
                    suggestionCaptions.Add(suggestionCaption);
                }
            }
            else if (
                memberType == typeof(string)
                && string.Equals(element.Name, "CommandPermissionRule", StringComparison.Ordinal)
                && string.Equals(member.Name, "Command", StringComparison.Ordinal)
            )
            {
                allowCustom = true;
                suggestions.Add("*");
                suggestionCaptions.Add("Every command");
                suggestions.Add("admin *");
                suggestionCaptions.Add("Every admin command");
                foreach ((string path, string description) in PermissionCommandPaths())
                {
                    if (
                        suggestions.Any(existing =>
                            string.Equals(existing, path, StringComparison.OrdinalIgnoreCase)
                        )
                    )
                        continue;
                    suggestions.Add(path);
                    suggestionCaptions.Add(description);
                }
            }

            bool isCaption =
                memberType == typeof(string)
                && member.GetCustomAttribute<PluginSdk.Config.StructCaptionAttribute>(true) != null;
            if (
                isCaption
                && (
                    caption.Length == 0
                    || (string.Equals(caption, "Id", StringComparison.Ordinal)
                        && string.Equals(member.Name, "Name", StringComparison.Ordinal))
                )
            )
                caption = member.Name;

            fields.Add(
                new
                {
                    name = member.Name,
                    label = SplitLabel(member.Name),
                    description = attribute.Description,
                    kind,
                    elementKind = memberType.IsEnum
                        ? "enum"
                        : memberType.IsGenericType
                            ? memberElement.Name
                            : memberType.Name,
                    enumValues,
                    enumCaptions,
                    isFlags,
                    suggestions,
                    suggestionCaptions,
                    allowCustom,
                    itemFields,
                    itemCaption,
                }
            );
        }

        return (fields, caption);
    }

    private static void EnumOptions(
        Type enumType,
        List<string> values,
        List<string> captions
    )
    {
        foreach (string name in Enum.GetNames(enumType))
        {
            values.Add(name);
            FieldInfo field = enumType.GetField(name);
            PluginSdk.Config.EnumCaptionAttribute caption =
                field?.GetCustomAttribute<PluginSdk.Config.EnumCaptionAttribute>();
            captions.Add(caption?.Caption ?? name);
        }
    }

    private static object ReadRange(PluginSdk.Config.ConfigOptionAttribute option, string name)
    {
        PropertyInfo property = option.GetType().GetProperty(name);
        if (property == null)
            return null;

        object value = property.GetValue(option);
        if (value == null)
            return null;

        try
        {
            double number = Convert.ToDouble(value, System.Globalization.CultureInfo.InvariantCulture);
            if (double.IsInfinity(number) || Math.Abs(number) >= 1e15)
                return null;
            return number;
        }
        catch
        {
            return null;
        }
    }

    private static string SplitLabel(string name)
    {
        System.Text.StringBuilder label = new System.Text.StringBuilder();
        for (int i = 0; i < name.Length; i++)
        {
            if (i > 0 && char.IsUpper(name[i]) && !char.IsUpper(name[i - 1]))
                label.Append(' ');
            label.Append(name[i]);
        }

        return label.ToString();
    }

    private static string CommandRun(string payloadJson)
    {
        JObject payload = Parse(payloadJson);
        string line = payload.Value<string>("command");
        if (string.IsNullOrWhiteSpace(line))
            return JsonError("'command' is required.");

        line = line.Trim();
        if (!line.StartsWith("!", StringComparison.Ordinal))
            line = "!" + line;

        CaptureResponder responder = new CaptureResponder();
        CommandCaller caller = new CommandCaller(0UL, 0L, "Quasar", MyPromoteLevel.Owner, true);
        bool handled = ServerCommands.Execute(line, caller, responder);
        return JsonConvert.SerializeObject(
            new
            {
                success = handled,
                replies = responder.Lines,
                error = handled ? null : $"'{line}' is not a registered command.",
            }
        );
    }

    private sealed class CaptureResponder : ICommandResponder
    {
        public List<string> Lines { get; } = new List<string>();

        public void Send(in CommandReply reply, in CommandCaller caller)
        {
            if (reply.HasContent)
                Lines.Add(reply.Text);
        }
    }

    private static string PlayersJson()
    {
        List<MyPlayer> players = Utilities
            .GetOnlinePlayers()
            .OrderBy(player => player.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return JsonConvert.SerializeObject(
            new
            {
                success = true,
                players = players
                    .Select(player => new
                    {
                        name = player.DisplayName ?? "",
                        steamId = player.Id.SteamId.ToString(),
                    })
                    .ToList(),
            }
        );
    }

    private static List<(string Path, string Description)> PermissionCommandPaths()
    {
        List<(string Path, string Description)> paths = new List<(string, string)>();
        foreach (Type type in typeof(Plugin).Assembly.GetTypes())
        {
            if (type.IsAbstract || !typeof(CommandModule).IsAssignableFrom(type))
                continue;

            CommandRootAttribute root = type.GetCustomAttribute<CommandRootAttribute>(false);
            if (root == null)
                continue;

            foreach (
                MethodInfo method in type.GetMethods(
                    BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly
                )
            )
            {
                CommandAttribute command = method.GetCustomAttribute<CommandAttribute>(false);
                if (command == null)
                    continue;

                string path = command.Command?.Trim() ?? "";
                if (path.Length == 0)
                    continue;

                paths.Add((path, command.Description ?? ""));
            }
        }

        return paths;
    }

    private static string CommandsJson()
    {
        List<(string Path, object Entry)> commands = new List<(string, object)>();
        foreach (Type type in typeof(Plugin).Assembly.GetTypes())
        {
            if (type.IsAbstract || !typeof(CommandModule).IsAssignableFrom(type))
                continue;

            CommandRootAttribute root = type.GetCustomAttribute<CommandRootAttribute>(false);
            if (root == null)
                continue;

            foreach (
                MethodInfo method in type.GetMethods(
                    BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly
                )
            )
            {
                CommandAttribute command = method.GetCustomAttribute<CommandAttribute>(false);
                if (command == null)
                    continue;

                PermissionAttribute permission = method.GetCustomAttribute<PermissionAttribute>(
                    false
                );
                string path = string.Join(
                    " ",
                    new[] { root.Prefix, command.Command }
                        .Where(part => !string.IsNullOrWhiteSpace(part))
                );

                commands.Add(
                    (
                        path,
                        new
                        {
                            path = "!" + path,
                            description = command.Description,
                            permission = (permission?.Level ?? MyPromoteLevel.Admin).ToString(),
                        }
                    )
                );
            }
        }

        return JsonConvert.SerializeObject(
            new
            {
                success = true,
                commands = commands
                    .OrderBy(entry => entry.Path, StringComparer.OrdinalIgnoreCase)
                    .Select(entry => entry.Entry)
                    .ToList(),
            }
        );
    }

    private static string ApplyConfig(string payloadJson)
    {
        PluginConfig live = Instance?.PluginConfig;
        if (live == null)
            return JsonError("Configuration is not loaded.");

        JObject payload = Parse(payloadJson);
        JToken configToken = payload["config"] ?? payload;

        PluginConfig incoming;
        try
        {
            // Deserialize into a fresh object so list options replace the live
            // lists. Populating a copy of the live config appends list items and
            // duplicates every rule/preset on each apply.
            incoming =
                JsonConvert.DeserializeObject<PluginConfig>(
                    configToken.ToString(),
                    ConfigJsonSettings
                ) ?? new PluginConfig();
        }
        catch (Exception e)
        {
            return JsonError("The config payload is not valid: " + e.Message);
        }

        if (incoming == null)
            return JsonError("The config payload is empty.");

        List<string> problems = ConfigValidator.Validate(incoming);
        if (problems.Count > 0)
        {
            return JsonConvert.SerializeObject(
                new { success = false, error = "The config has problems.", problems }
            );
        }

        CopyConfigValues(incoming, live);

        Instance?.SaveConfigNow();
        return JsonConvert.SerializeObject(new { success = true, problems = Array.Empty<string>() });
    }

    private static void CopyConfigValues(PluginConfig source, PluginConfig target)
    {
        foreach (
            PropertyInfo property in typeof(PluginConfig).GetProperties(
                BindingFlags.Public | BindingFlags.Instance
            )
        )
        {
            if (!property.CanRead || !property.CanWrite)
                continue;
            property.SetValue(target, property.GetValue(source));
        }
    }

    private static string ConfigCheckJson()
    {
        PluginConfig config = Instance?.PluginConfig;
        if (config == null)
            return JsonError("Configuration is not loaded.");

        return JsonConvert.SerializeObject(
            new { success = true, problems = ConfigValidator.Validate(config) }
        );
    }

    private static string PermissionsCheck(string payloadJson)
    {
        JObject payload = Parse(payloadJson);
        string player = payload.Value<string>("player");
        string command = payload.Value<string>("command");
        if (string.IsNullOrWhiteSpace(player) || string.IsNullOrWhiteSpace(command))
            return JsonError("Both 'player' and 'command' are required.");

        if (!TryResolveSteamId(player, out ulong steamId, out long identityId, out string name))
            return JsonError($"Player '{player}' was not found.");

        CommandCaller caller = new CommandCaller(
            steamId,
            identityId,
            name,
            MySession.Static?.GetUserPromoteLevel(steamId) ?? MyPromoteLevel.None
        );

        string line = command.TrimStart();
        if (!line.StartsWith("!", StringComparison.Ordinal))
            line = "!" + line;

        bool allowed = CommandPermissions.IsAllowed(caller, line);
        return JsonConvert.SerializeObject(
            new
            {
                success = true,
                allowed,
                explanation = CommandPermissions.Explain(caller, line),
            }
        );
    }

    private static string PermissionsCheckDiscord(string payloadJson)
    {
        PluginConfig config = Instance?.PluginConfig;
        if (config == null)
            return JsonError("Configuration is not loaded.");

        JObject payload = Parse(payloadJson);
        string[] roles =
            payload["roles"] is JArray array
                ? array.Select(token => token.Value<string>() ?? "").ToArray()
                : Array.Empty<string>();
        string command = payload.Value<string>("command") ?? "";

        if (!config.EnableCommandPermissions || roles.Length == 0)
        {
            return JsonConvert.SerializeObject(
                new
                {
                    success = true,
                    allowed = false,
                    matched = false,
                    reason = "Command permissions are off; only Discord administrators may use this action.",
                }
            );
        }

        if (!CommandPermissions.TryGetPath(command, out string[] path))
            return JsonConvert.SerializeObject(new { success = true, allowed = true, matched = true });

        int bestSpecificity = -1;
        bool denied = false;
        foreach (CommandPermissionRule rule in config.DiscordRolePermissions ?? new List<CommandPermissionRule>())
        {
            if (rule.Scope != PermissionScope.Discord && rule.Scope != PermissionScope.Both)
                continue;
            if (!roles.Any(role => string.Equals(role, rule.Subject?.Trim(), StringComparison.OrdinalIgnoreCase)))
                continue;
            if (!CommandPermissions.MatchesCommand(rule.Command, path))
                continue;

            int specificity = CommandPermissions.Specificity(rule.Command);
            if (specificity > bestSpecificity)
            {
                bestSpecificity = specificity;
                denied = !rule.Allowed;
            }
            else if (specificity == bestSpecificity && !rule.Allowed)
            {
                denied = true;
            }
        }

        return JsonConvert.SerializeObject(
            new
            {
                success = true,
                allowed = !denied,
                matched = bestSpecificity >= 0,
            }
        );
    }

    private static string HomesList(string payloadJson)
    {        if (!TryResolveHomesPlayer(payloadJson, out ulong steamId, out string name, out string error))
            return JsonError(error);

        List<object> homes = new List<object>();
        foreach (string home in HomeStore.List(steamId))
        {
            if (HomeStore.TryGet(steamId, home, out Vector3D position))
                homes.Add(new { name = home, x = position.X, y = position.Y, z = position.Z });
            else
                homes.Add(new { name = home, x = 0d, y = 0d, z = 0d });
        }

        return JsonConvert.SerializeObject(
            new
            {
                success = true,
                player = name,
                steamId = steamId.ToString(),
                homes,
            }
        );
    }

    private static string HomesDelete(string payloadJson)
    {
        JObject payload = Parse(payloadJson);
        string home = payload.Value<string>("home");
        if (string.IsNullOrWhiteSpace(home))
            return JsonError("'home' is required.");

        if (!TryResolveHomesPlayer(payloadJson, out ulong steamId, out string name, out string error))
            return JsonError(error);

        bool removed = HomeStore.TryRemove(steamId, home);
        return JsonConvert.SerializeObject(
            new
            {
                success = removed,
                player = name,
                error = removed ? null : $"'{name}' has no home named '{home}'.",
            }
        );
    }

    private static string HomesClear(string payloadJson)
    {
        if (!TryResolveHomesPlayer(payloadJson, out ulong steamId, out string name, out string error))
            return JsonError(error);

        int removed = 0;
        foreach (string home in HomeStore.List(steamId))
        {
            if (HomeStore.TryRemove(steamId, home))
                removed++;
        }

        return JsonConvert.SerializeObject(new { success = true, player = name, removed });
    }

    private static string HomesExport(string payloadJson)
    {
        if (!TryResolveHomesPlayer(payloadJson, out ulong steamId, out string name, out string error))
            return JsonError(error);

        List<object> homes = new List<object>();
        foreach (string home in HomeStore.List(steamId))
        {
            if (!HomeStore.TryGet(steamId, home, out Vector3D position))
                continue;
            homes.Add(
                new
                {
                    name = home,
                    position = new[] { position.X, position.Y, position.Z },
                }
            );
        }

        return JsonConvert.SerializeObject(
            new
            {
                success = true,
                player = name,
                steamId = steamId.ToString(),
                homes,
            }
        );
    }

    private static string HomesImport(string payloadJson)
    {
        JObject payload = Parse(payloadJson);
        if (!TryResolveHomesPlayer(payloadJson, out ulong steamId, out string name, out string error))
            return JsonError(error);

        if (!(payload["homes"] is JArray homes))
            return JsonError("'homes' must be an array.");

        int limit = Instance?.PluginConfig?.MaxHomesPerPlayer ?? 3;
        List<HomeExportItem> items = new List<HomeExportItem>();
        foreach (JToken token in homes)
        {
            string home = token.Value<string>("name");
            JArray position = token["position"] as JArray;
            if (string.IsNullOrWhiteSpace(home) || position == null || position.Count != 3)
                continue;

            items.Add(
                new HomeExportItem
                {
                    SteamId = steamId,
                    Name = home,
                    X = position[0].Value<double>(),
                    Y = position[1].Value<double>(),
                    Z = position[2].Value<double>(),
                    UpdatedUtc = DateTime.MinValue,
                }
            );
        }

        int imported = HomeStore.ImportAll(items, Array.Empty<HomeTombstone>(), limit);
        return JsonConvert.SerializeObject(new { success = true, player = name, imported });
    }

    private static string HomesExportAll()
    {
        HomeExport export = HomeStore.ExportAll();
        return JsonConvert.SerializeObject(
            new
            {
                success = true,
                homes = export.Homes.Select(home => new
                {
                    steamId = home.SteamId.ToString(),
                    name = home.Name,
                    position = new[] { home.X, home.Y, home.Z },
                    updatedUtc = home.UpdatedUtc.ToString("o"),
                }),
                deleted = export.Deleted.Select(deleted => new
                {
                    steamId = deleted.SteamId.ToString(),
                    name = deleted.Name,
                    removedUtc = deleted.RemovedUtc.ToString("o"),
                }),
            }
        );
    }

    private static string HomesImportAll(string payloadJson)
    {
        JObject payload = Parse(payloadJson);
        if (!(payload["homes"] is JArray homes))
            return JsonError("'homes' must be an array.");

        int limit = Instance?.PluginConfig?.MaxHomesPerPlayer ?? 3;
        List<HomeExportItem> items = new List<HomeExportItem>();
        foreach (JToken token in homes)
        {
            string steamIdText = token.Value<string>("steamId");
            string name = token.Value<string>("name");
            JArray position = token["position"] as JArray;
            if (!ulong.TryParse(steamIdText, out ulong steamId) || steamId == 0)
                continue;
            if (string.IsNullOrWhiteSpace(name) || position == null || position.Count != 3)
                continue;

            items.Add(
                new HomeExportItem
                {
                    SteamId = steamId,
                    Name = name,
                    X = position[0].Value<double>(),
                    Y = position[1].Value<double>(),
                    Z = position[2].Value<double>(),
                    UpdatedUtc = ParseTimestamp(token.Value<string>("updatedUtc")),
                }
            );
        }

        List<HomeTombstone> deleted = new List<HomeTombstone>();
        if (payload["deleted"] is JArray tombstones)
        {
            foreach (JToken token in tombstones)
            {
                if (!ulong.TryParse(token.Value<string>("steamId"), out ulong steamId) || steamId == 0)
                    continue;
                string name = token.Value<string>("name");
                DateTime removedUtc = ParseTimestamp(token.Value<string>("removedUtc"));
                if (string.IsNullOrWhiteSpace(name) || removedUtc == DateTime.MinValue)
                    continue;

                deleted.Add(
                    new HomeTombstone
                    {
                        SteamId = steamId,
                        Name = name,
                        RemovedUtc = removedUtc,
                    }
                );
            }
        }

        int changed = HomeStore.ImportAll(items, deleted, limit);
        return JsonConvert.SerializeObject(
            new
            {
                success = true,
                changed,
                homes = items.Count,
                deleted = deleted.Count,
            }
        );
    }

    private static DateTime ParseTimestamp(string text) =>
        DateTime.TryParse(
            text,
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.RoundtripKind,
            out DateTime value
        )
            ? value.ToUniversalTime()
            : DateTime.MinValue;

    private static string ImportSourcesJson()
    {        return JsonConvert.SerializeObject(
            new { success = true, sources = ConfigImporter.FindLegacySources() }
        );
    }

    private static string ImportCheckJson(string payloadJson)
    {
        JObject payload = Parse(payloadJson);
        string path = payload.Value<string>("path");
        if (string.IsNullOrWhiteSpace(path))
        {
            IReadOnlyList<string> sources = ConfigImporter.FindLegacySources();
            if (sources.Count != 1)
                return JsonError("Pass 'path'; several or no legacy configs were found.");
            path = sources[0];
        }

        ConfigImporter.ImportReport report = ConfigImporter.Check(path, Instance.Log);
        return JsonConvert.SerializeObject(
            new
            {
                success = !report.HasErrors,
                imported = report.Imported,
                skipped = report.Skipped,
                errors = report.Errors,
            }
        );
    }

    private static string ImportApplyJson(string payloadJson)
    {
        JObject payload = Parse(payloadJson);
        string path = payload.Value<string>("path");
        if (string.IsNullOrWhiteSpace(path))
        {
            IReadOnlyList<string> sources = ConfigImporter.FindLegacySources();
            if (sources.Count != 1)
                return JsonError("Pass 'path'; several or no legacy configs were found.");
            path = sources[0];
        }

        ConfigImporter.ImportReport report = ConfigImporter.Apply(path, Instance.Log, archive: true);
        return JsonConvert.SerializeObject(
            new
            {
                success = !report.HasErrors,
                imported = report.Imported,
                skipped = report.Skipped,
                errors = report.Errors,
            }
        );
    }

    private static bool TryResolveHomesPlayer(
        string payloadJson,
        out ulong steamId,
        out string name,
        out string error
    )
    {
        JObject payload = Parse(payloadJson);
        string player = payload.Value<string>("player");
        if (string.IsNullOrWhiteSpace(player))
        {
            steamId = 0;
            name = null;
            error = "'player' is required.";
            return false;
        }

        if (!TryResolveSteamId(player, out steamId, out _, out name, out error))
            return false;

        return true;
    }

    private static bool TryResolveSteamId(
        string player,
        out ulong steamId,
        out long identityId,
        out string name
    ) => TryResolveSteamId(player, out steamId, out identityId, out name, out _);

    private static bool TryResolveSteamId(
        string player,
        out ulong steamId,
        out long identityId,
        out string name,
        out string error
    )
    {
        steamId = 0;
        identityId = 0;
        name = player;
        error = null;

        if (ulong.TryParse(player, out ulong parsed) && parsed != 0)
        {
            steamId = parsed;
            IMyIdentity byId = Utilities.GetIdentityByNameOrIds(player);
            if (byId != null)
            {
                identityId = byId.IdentityId;
                name = byId.DisplayName;
            }
            return true;
        }

        IMyIdentity identity = Utilities.GetIdentityByNameOrIds(player);
        if (identity == null)
        {
            error = $"Player '{player}' was not found.";
            return false;
        }

        identityId = identity.IdentityId;
        name = identity.DisplayName;
        steamId = Utilities.GetSteamId(identityId);
        if (steamId == 0)
        {
            error = $"Player '{player}' has no Steam ID.";
            return false;
        }

        return true;
    }

    private static JObject Parse(string payloadJson)
    {
        if (string.IsNullOrWhiteSpace(payloadJson))
            return new JObject();

        try
        {
            return JObject.Parse(payloadJson);
        }
        catch (JsonException)
        {
            return new JObject();
        }
    }

    private static int ReadInt(string payloadJson, string name, int fallback)
    {
        JToken token = Parse(payloadJson)[name];
        return token != null && int.TryParse(token.ToString(), out int value) ? value : fallback;
    }

    private static string JsonOk(string message) =>
        JsonConvert.SerializeObject(new { success = true, message });

    private static string JsonError(string message) =>
        JsonConvert.SerializeObject(new { success = false, error = message });
}
