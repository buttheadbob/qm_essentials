using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Serialization;
using PluginSdk.Commands;
using ServerPlugin.Features.Automation;
using ServerPlugin.Features.Core;
using Shared.Config;
using Shared.Logging;
using VRage.Game.ModAPI;

namespace ServerPlugin.Features.Administration;

/// <summary>
/// Imports a legacy Essentials config into the current model. The qm Essentials
/// file deserializes directly; the Sens Essentials and Torch files are mapped by
/// element name, with explicit handling for auto commands, info commands,
/// permissions and Discord log handlers. Anything not understood is reported,
/// never dropped silently.
/// </summary>
public static class ConfigImporter
{
    public sealed class ImportReport
    {
        public string Source { get; set; } = "";
        public List<string> Imported { get; } = new List<string>();
        public List<string> Skipped { get; } = new List<string>();
        public List<string> Errors { get; } = new List<string>();

        public bool HasErrors => Errors.Count > 0;

        public string ToText()
        {
            StringBuilder text = new StringBuilder();
            text.AppendLine($"Import report for {Source}");
            text.AppendLine($"Imported: {Imported.Count}");

            foreach (string line in Imported)
                text.AppendLine("  + " + line);

            if (Skipped.Count > 0)
            {
                text.AppendLine($"Skipped: {Skipped.Count}");
                foreach (string line in Skipped)
                    text.AppendLine("  - " + line);
            }

            if (Errors.Count > 0)
            {
                text.AppendLine($"Errors: {Errors.Count}");
                foreach (string line in Errors)
                    text.AppendLine("  ! " + line);
            }

            return text.ToString();
        }
    }

    /// <summary>Legacy files that exist on this server, in the order they are preferred.</summary>
    public static IReadOnlyList<string> FindLegacySources()
    {
        List<string> found = new List<string>();
        foreach (
            string path in new[]
            {
                PluginPaths.LegacySensEssentials,
                PluginPaths.LegacyQmEssentials,
                PluginPaths.LegacySensEssentialsTorchCopy,
            }
        )
        {
            if (File.Exists(path) && !found.Contains(path))
                found.Add(path);
        }

        return found;
    }

    /// <summary>
    /// First-run import. Runs only when the new config does not exist yet. With
    /// one legacy source it imports automatically; with several it refuses to
    /// guess and leaves them for <c>!ess admin importconfig</c>.
    /// </summary>
    public static bool TryAutoImport(IPluginLogger log)
    {
        if (File.Exists(PluginPaths.ConfigFile))
            return false;

        IReadOnlyList<string> sources = FindLegacySources();
        if (sources.Count == 0)
            return false;

        if (sources.Count > 1)
        {
            log.Warning(
                "Several legacy Essentials configs were found; not importing automatically. "
                    + "Use !ess admin importconfig check/apply <path>. Files: {0}",
                string.Join(", ", sources)
            );
            return false;
        }

        ImportReport report = Apply(sources[0], log, archive: true);
        if (report.HasErrors)
        {
            log.Warning(
                "Legacy config {0} was not imported because of errors. The file was kept. {1}",
                sources[0],
                report.ToText()
            );
            return false;
        }

        log.Info("Imported legacy config {0}. {1}", sources[0], report.ToText());
        return true;
    }

    /// <summary>Dry run: report what would be imported, without changing anything.</summary>
    public static ImportReport Check(string path, IPluginLogger log) =>
        Convert(path, new PluginConfig(), log, archive: false);

    /// <summary>
    /// Imports into <paramref name="target"/>, saves it to the new config path,
    /// reloads it to verify, then archives or deletes the legacy file.
    /// </summary>
    public static ImportReport Apply(string path, IPluginLogger log, bool archive)
    {
        PluginConfig target = new PluginConfig();
        ImportReport report = Convert(path, target, log, archive);

        if (report.HasErrors)
            return report;

        try
        {
            SaveConfig(target);
            PluginConfig reloaded = LoadConfig();
            if (reloaded == null)
                throw new InvalidOperationException("The saved config could not be read back.");

            File.WriteAllText(PluginPaths.ImportReportFile, report.ToText());

            // The running plugin holds its own copy and would overwrite the
            // imported file at its next save, so apply the imported values now.
            if (Plugin.Instance?.PluginConfig is PluginConfig live)
            {
                CopyProperties(reloaded, live);
                Plugin.Instance.SaveConfigNow();
            }

            if (archive)
                Archive(path, log);
        }
        catch (Exception e)
        {
            report.Errors.Add($"Saving or verifying the imported config failed: {e.Message}");
            log.Error(e, "Failed to save or verify the imported config");
        }

        return report;
    }

    private static ImportReport Convert(
        string path,
        PluginConfig target,
        IPluginLogger log,
        bool archive
    )
    {
        ImportReport report = new ImportReport { Source = path };

        if (!File.Exists(path))
        {
            report.Errors.Add($"File not found: {path}");
            return report;
        }

        XDocument document;
        try
        {
            document = XDocument.Load(path, LoadOptions.None);
        }
        catch (Exception e)
        {
            report.Errors.Add($"Could not read the XML: {e.Message}");
            return report;
        }

        if (document.Root == null)
        {
            report.Errors.Add("The file has no root element.");
            return report;
        }

        bool isQmConfig = document.Root.Name.LocalName == "PluginConfig";
        if (isQmConfig)
            ImportQm(path, target, report);
        else
            ImportSensEssentials(document.Root, target, report);

        return report;
    }

    private static void ImportQm(string path, PluginConfig target, ImportReport report)
    {
        try
        {
            XmlSerializer serializer = new XmlSerializer(typeof(PluginConfig));
            using (FileStream stream = File.OpenRead(path))
            {
                if (serializer.Deserialize(stream) is not PluginConfig legacy)
                {
                    report.Errors.Add("The file did not contain a PluginConfig.");
                    return;
                }

                CopyProperties(legacy, target);
                report.Imported.Add("qm Essentials config (all properties)");
            }
        }
        catch (Exception e)
        {
            report.Errors.Add($"Could not deserialize the qm Essentials config: {e.Message}");
        }
    }

    private static void ImportSensEssentials(XElement root, PluginConfig target, ImportReport report)
    {
        foreach (XElement element in root.Elements())
        {
            string name = element.Name.LocalName;
            switch (name)
            {
                case "AutoCommands":
                    ImportAutoCommands(element, target, report);
                    continue;
                case "InfoCommands":
                    ImportInfoCommands(element, target, report);
                    continue;
                case "BlockLists":
                    ImportBlockPresets(element, target, report);
                    continue;
                case "CleanupPresets":
                    ImportCleanupPresets(element, target, report);
                    continue;
                case "PlayerPermissions":
                    ImportPlayerPermissions(element, target, report);
                    continue;
                case "DiscordLogHandlers":
                    ImportDiscordHandlers(element, target, report);
                    continue;
            }

            PropertyInfo property = typeof(PluginConfig).GetProperty(
                name,
                BindingFlags.Public | BindingFlags.Instance
            );
            if (property == null || !property.CanWrite)
            {
                report.Skipped.Add($"{name}: no matching option in the new config");
                continue;
            }

            if (TrySet(property, target, element.Value, out string error))
                report.Imported.Add($"{name} = {element.Value}");
            else
                report.Skipped.Add($"{name}: {error}");
        }
    }

    private static void ImportAutoCommands(
        XElement element,
        PluginConfig target,
        ImportReport report
    )
    {
        List<AutoCommand> commands = new List<AutoCommand>();
        foreach (XElement commandElement in element.Elements())
        {
            AutoCommand command = new AutoCommand
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = ChildValue(commandElement, "Name"),
                Trigger = ParseEnum(ChildValue(commandElement, "CommandTrigger"), AutoTrigger.Disabled),
                Compare = ParseEnum(ChildValue(commandElement, "Compare"), TriggerCompare.LessThan),
                Interval = ChildValue(commandElement, "Interval"),
                DayOfWeek = ParseEnum(ChildValue(commandElement, "DayOfWeek"), AutoDayOfWeek.All),
                TriggerRatio = ParseFloat(ChildValue(commandElement, "TriggerRatio")),
                TriggerCount = ParseDouble(ChildValue(commandElement, "TriggerCount")),
                Steps = new List<CommandStep>(),
            };

            XElement stepsElement = commandElement.Element("Steps");
            if (stepsElement != null)
            {
                foreach (XElement stepElement in stepsElement.Elements())
                {
                    command.Steps.Add(
                        new CommandStep
                        {
                            Delay = ChildValue(stepElement, "Delay"),
                            Action = StepAction.Command,
                            Command = ChildValue(stepElement, "Command"),
                            Color = null,
                            NotifyFont = NotificationFont.Default,
                            NotifyDurationMs = 0,
                            ShellScript = null,
                            ShellTimeoutSeconds = 0,
                        }
                    );
                }
            }

            commands.Add(command);
        }

        target.AutoCommands = commands;
        report.Imported.Add($"AutoCommands ({commands.Count} command(s))");
    }

    private static void ImportInfoCommands(
        XElement element,
        PluginConfig target,
        ImportReport report
    )
    {
        List<Shared.Config.InfoCommand> commands = new List<Shared.Config.InfoCommand>();
        foreach (XElement commandElement in element.Elements())
        {
            commands.Add(
                new Shared.Config.InfoCommand
                {
                    Command = ChildValue(commandElement, "Command"),
                    ChatResponse = ChildValue(commandElement, "ChatResponse"),
                    DialogResponse = ChildValue(commandElement, "DialogResponse"),
                    URL = ChildValue(commandElement, "URL"),
                }
            );
        }

        target.InfoCommands = commands;
        report.Imported.Add($"InfoCommands ({commands.Count} command(s))");
    }

    private static void ImportBlockPresets(
        XElement element,
        PluginConfig target,
        ImportReport report
    )
    {
        List<BlockPreset> presets = new List<BlockPreset>();
        foreach (XElement presetElement in element.Elements())
        {
            List<PresetCondition> conditions = new List<PresetCondition>();
            XElement conditionsElement = presetElement.Element("Conditions");
            if (conditionsElement != null)
            {
                foreach (XElement conditionElement in conditionsElement.Elements())
                {
                    conditions.Add(
                        new PresetCondition
                        {
                            Condition = ConditionToken(ChildValue(conditionElement, "Condition")),
                            Parameter = ChildValue(conditionElement, "Parameter"),
                        }
                    );
                }
            }

            List<BlockPresetItem> items = new List<BlockPresetItem>();
            XElement itemsElement = presetElement.Element("Items");
            if (itemsElement != null)
            {
                foreach (XElement itemElement in itemsElement.Elements())
                {
                    items.Add(
                        new BlockPresetItem
                        {
                            Selector = ChildValue(itemElement, "Selector").Equals(
                                "Subtype",
                                StringComparison.OrdinalIgnoreCase
                            )
                                ? BlockPresetSelector.Subtype
                                : BlockPresetSelector.Type,
                            Value = ChildValue(itemElement, "Value"),
                            Delay = ChildValue(itemElement, "Delay"),
                        }
                    );
                }
            }

            presets.Add(
                new BlockPreset
                {
                    Name = ChildValue(presetElement, "Name"),
                    Action = ChildValue(presetElement, "Action").ToLowerInvariant() switch
                    {
                        "turnoff" => BlockPresetAction.Off,
                        "remove" => BlockPresetAction.Remove,
                        _ => BlockPresetAction.On,
                    },
                    Conditions = conditions,
                    Items = items,
                }
            );
        }

        target.BlockPresets = presets;
        report.Imported.Add($"BlockLists ({presets.Count} preset(s))");
    }

    private static void ImportCleanupPresets(
        XElement element,
        PluginConfig target,
        ImportReport report
    )
    {
        List<CleanupPreset> presets = new List<CleanupPreset>();
        foreach (XElement presetElement in element.Elements())
        {
            List<PresetCondition> conditions = new List<PresetCondition>();
            XElement conditionsElement = presetElement.Element("Conditions");
            if (conditionsElement != null)
            {
                foreach (XElement conditionElement in conditionsElement.Elements())
                {
                    conditions.Add(
                        new PresetCondition
                        {
                            Condition = ConditionToken(ChildValue(conditionElement, "Condition")),
                            Parameter = ChildValue(conditionElement, "Parameter"),
                        }
                    );
                }
            }

            List<CleanupTarget> targets = new List<CleanupTarget>();
            XElement targetsElement = presetElement.Element("Targets");
            if (targetsElement != null)
            {
                foreach (XElement targetElement in targetsElement.Elements())
                {
                    targets.Add(
                        new CleanupTarget
                        {
                            Condition = ConditionToken(ChildValue(targetElement, "Condition")),
                            Parameter = ChildValue(targetElement, "Parameter"),
                            Delay = ChildValue(targetElement, "Delay"),
                        }
                    );
                }
            }

            presets.Add(
                new CleanupPreset
                {
                    Name = ChildValue(presetElement, "Name"),
                    Action = ChildValue(presetElement, "Action").Equals(
                        "DeleteFloatingObjects",
                        StringComparison.OrdinalIgnoreCase
                    )
                        ? CleanupPresetAction.DeleteFloatingObjects
                        : CleanupPresetAction.Delete,
                    ApplyToAll = ParseBool(ChildValue(presetElement, "ApplyToAll")),
                    Targets = targets,
                    Conditions = conditions,
                }
            );
        }

        target.CleanupPresets = presets;
        report.Imported.Add($"CleanupPresets ({presets.Count} preset(s))");
    }

    private static string ConditionToken(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "";

        return name.Trim() switch
        {
            "HasTypeFast" => "hastype-fast",
            "NoTypeFast" => "notype-fast",
            "HasSubtypeFast" => "hassubtype-fast",
            "NoSubtypeFast" => "nosubtype-fast",
            _ => name.Trim().ToLowerInvariant(),
        };
    }

    private static void ImportPlayerPermissions(        XElement element,
        PluginConfig target,
        ImportReport report
    )
    {
        List<CommandPermissionRule> rules = new List<CommandPermissionRule>();
        foreach (XElement playerElement in element.Elements())
        {
            string name = ChildValue(playerElement, "PlayerName");
            string steamId = ChildValue(playerElement, "SteamId");
            string subject = string.IsNullOrWhiteSpace(steamId) || steamId == "0" ? name : steamId;

            XElement rulesElement = playerElement.Element("Rules");
            if (rulesElement == null)
                continue;

            foreach (XElement ruleElement in rulesElement.Elements())
            {
                rules.Add(
                    new CommandPermissionRule
                    {
                        Subject = subject,
                        Command = ChildValue(ruleElement, "Command"),
                        Allowed = ChildValue(ruleElement, "Access")
                            .Equals("Allow", StringComparison.OrdinalIgnoreCase),
                        Scope = PermissionScope.Both,
                    }
                );
            }
        }

        target.PlayerPermissions = rules;
        target.EnableCommandPermissions = rules.Count > 0;
        report.Imported.Add($"PlayerPermissions ({rules.Count} rule(s))");
    }

    private static void ImportDiscordHandlers(
        XElement element,
        PluginConfig target,
        ImportReport report
    )
    {
        List<DiscordLogHandlerConfig> handlers = new List<DiscordLogHandlerConfig>();
        foreach (XElement handlerElement in element.Elements())
        {
            handlers.Add(
                new DiscordLogHandlerConfig
                {
                    Name = ChildValue(handlerElement, "Name"),
                    Enabled = ParseBool(ChildValue(handlerElement, "Enabled")),
                    MinLevel = ParseEnum(
                        ChildValue(handlerElement, "MinLevel"),
                        DiscordLogLevel.Warning
                    ),
                    MaxLevel = ParseEnum(
                        ChildValue(handlerElement, "MaxLevel"),
                        DiscordLogLevel.Fatal
                    ),
                    LoggerNames = ChildValue(handlerElement, "LoggerNames"),
                    IgnoredLoggerNames = ChildValue(handlerElement, "IgnoredLoggerNames"),
                    RolePings = ChildValue(handlerElement, "RolePings"),
                    UserPings = ChildValue(handlerElement, "UserPings"),
                    OnlyWhenServerOnline = ParseBool(
                        ChildValue(handlerElement, "OnlyWhenServerOnline")
                    ),
                }
            );
        }

        target.DiscordLogHandlers = handlers;
        if (handlers.Count > 0)
        {
            report.Imported.Add(
                $"DiscordLogHandlers ({handlers.Count} handler(s); set each ChannelId in the UI)"
            );
        }
    }

    private static void CopyProperties(PluginConfig source, PluginConfig target)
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

    private static bool TrySet(
        PropertyInfo property,
        PluginConfig target,
        string text,
        out string error
    )
    {
        error = null;
        try
        {
            Type type = property.PropertyType;
            object value;
            if (type == typeof(string))
                value = text;
            else if (type == typeof(bool))
                value = ParseBool(text);
            else if (type == typeof(int))
                value = ParseInt(text);
            else if (type == typeof(long))
                value = long.Parse(text, CultureInfo.InvariantCulture);
            else if (type == typeof(float))
                value = ParseFloat(text);
            else if (type == typeof(double))
                value = ParseDouble(text);
            else if (type.IsEnum)
                value = Enum.Parse(type, text, true);
            else
            {
                error = $"unsupported type {type.Name}";
                return false;
            }

            property.SetValue(target, value);
            return true;
        }
        catch (Exception e)
        {
            error = e.Message;
            return false;
        }
    }

    private static string ChildValue(XElement parent, string name) =>
        parent.Element(name)?.Value ?? "";

    private static bool ParseBool(string text) =>
        bool.TryParse(text, out bool value) && value;

    private static int ParseInt(string text) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
            ? value
            : 0;

    private static float ParseFloat(string text) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out float value)
            ? value
            : 0f;

    private static double ParseDouble(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value)
            ? value
            : 0d;

    private static T ParseEnum<T>(string text, T fallback)
        where T : struct
    {
        return Enum.TryParse(text, true, out T value) ? value : fallback;
    }

    private static void SaveConfig(PluginConfig config)
    {
        string directory = Path.GetDirectoryName(PluginPaths.ConfigFile);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        string temporary = PluginPaths.ConfigFile + ".tmp";
        using (FileStream stream = File.Create(temporary))
            new XmlSerializer(typeof(PluginConfig)).Serialize(stream, config);

        if (File.Exists(PluginPaths.ConfigFile))
            File.Replace(temporary, PluginPaths.ConfigFile, null);
        else
            File.Move(temporary, PluginPaths.ConfigFile);
    }

    private static PluginConfig LoadConfig()
    {
        using (FileStream stream = File.OpenRead(PluginPaths.ConfigFile))
            return new XmlSerializer(typeof(PluginConfig)).Deserialize(stream) as PluginConfig;
    }

    private static void Archive(string path, IPluginLogger log)
    {
        if (Plugin.Instance?.PluginConfig?.ImportMode == Shared.Config.ConfigImportMode.Delete)
        {
            File.Delete(path);
            return;
        }

        string folder = Path.Combine(
            PluginPaths.ImportedDir,
            DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)
        );
        Directory.CreateDirectory(folder);
        File.Move(path, Path.Combine(folder, Path.GetFileName(path)));
        log.Info("Archived the imported config in {0}", folder);
    }
}

[CommandRoot("ess", "Essentials", "Essentials server commands")]
public sealed class ConfigImportCommands : CommandModule
{
    [Command("admin importconfig check", "Show what a legacy Essentials config would import. Defaults to the single detected file.")]
    [Permission(MyPromoteLevel.Admin)]
    public string Check(string path = null)
    {
        if (!TryResolvePath(path, out string source, out string error))
            return error;

        ConfigImporter.ImportReport report = ConfigImporter.Check(source, Plugin.Instance.Log);
        return report.ToText();
    }

    [Command("admin importconfig apply", "Import a legacy Essentials config, then archive or delete it.")]
    [Permission(MyPromoteLevel.Admin)]
    public string Apply(string path = null)
    {
        if (!TryResolvePath(path, out string source, out string error))
            return error;

        ConfigImporter.ImportReport report = ConfigImporter.Apply(source, Plugin.Instance.Log, archive: true);
        return report.HasErrors
            ? "Import failed; the legacy file was kept.\n" + report.ToText()
            : "Import complete. The imported values are live.\n" + report.ToText();
    }

    [Command("admin importconfig", "List the legacy configs found on this server.")]
    [Permission(MyPromoteLevel.Admin)]
    public string Sources()
    {
        IReadOnlyList<string> sources = ConfigImporter.FindLegacySources();
        if (sources.Count == 0)
            return "No legacy Essentials configs were found.";

        return "Legacy configs:\n" + string.Join("\n", sources);
    }

    [Command("admin configcheck", "Validate the current Essentials configuration and report problems.")]
    [Permission(MyPromoteLevel.Admin)]
    public IEnumerable<string> ConfigCheck()
    {
        PluginConfig config = Plugin.Instance?.PluginConfig;
        if (config == null)
        {
            yield return "Configuration is not loaded.";
            yield break;
        }

        List<string> problems = ConfigValidator.Validate(config);
        if (problems.Count == 0)
        {
            yield return "No configuration problems found.";
            yield break;
        }

        foreach (string problem in problems)
            yield return problem;
    }

    private static bool TryResolvePath(string path, out string source, out string error)
    {
        source = null;
        error = null;

        if (!string.IsNullOrWhiteSpace(path))
        {
            source = path.Trim().Trim('"');
            if (!System.IO.File.Exists(source))
            {
                error = $"File not found: {source}";
                return false;
            }

            return true;
        }

        IReadOnlyList<string> sources = ConfigImporter.FindLegacySources();
        if (sources.Count == 0)
        {
            error = "No legacy config was found. Pass a full path to the file.";
            return false;
        }

        if (sources.Count > 1)
        {
            error = "Several legacy configs exist; pass the one to import:\n"
                + string.Join("\n", sources);
            return false;
        }

        source = sources[0];
        return true;
    }
}

/// <summary>Checks the parts of the configuration that can be validated without a running world.</summary>
public static class ConfigValidator
{
    public static List<string> Validate(PluginConfig config)
    {
        List<string> problems = new List<string>();
        ValidateAutoCommands(config, problems);
        ValidatePresets(config, problems);
        ValidateInfoCommands(config, problems);
        ValidatePermissions(config, problems);
        ValidateDiscord(config, problems);
        ValidateHomes(config, problems);
        ValidateShipFixer(config, problems);
        return problems;
    }

    private static void ValidateAutoCommands(PluginConfig config, List<string> problems)
    {
        List<AutoCommand> commands = config.AutoCommands ?? new List<AutoCommand>();
        HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);

        foreach (AutoCommand command in commands)
        {
            string name = command.Name?.Trim() ?? "";
            if (name.Length == 0)
            {
                problems.Add("Auto command: every command needs a name.");
                continue;
            }

            if (!names.Add(name))
                problems.Add($"Auto command '{name}': the name is used more than once.");

            if (
                !string.IsNullOrWhiteSpace(command.Id)
                && !ids.Add(command.Id)
            )
                problems.Add($"Auto command '{name}': the id is used more than once.");

            if (command.Steps == null || command.Steps.Count == 0)
                problems.Add($"Auto command '{name}': it has no steps.");

            if (
                !string.IsNullOrWhiteSpace(command.Interval)
                && !TimeSpan.TryParse(
                    command.Interval,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out _
                )
            )
                problems.Add($"Auto command '{name}': the interval '{command.Interval}' is not a time.");
        }

        foreach (AutoCommand command in commands)
        {
            foreach (CommandStep step in command.Steps ?? new List<CommandStep>())
            {
                if (
                    step.Action == StepAction.RunAuto
                    && !names.Contains((step.Command ?? "").Trim())
                )
                    problems.Add(
                        $"Auto command '{command.Name}': RunAuto step names '{step.Command}', which is not configured."
                    );
            }
        }
    }

    private static void ValidatePresets(PluginConfig config, List<string> problems)
    {
        HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (BlockPreset preset in config.BlockPresets ?? new List<BlockPreset>())
        {
            string name = preset.Name?.Trim() ?? "";
            if (name.Length > 0 && !names.Add(name))
                problems.Add($"Preset '{name}': the name is used more than once.");

            string problem = PresetBuilder.Problem(preset);
            if (problem != null)
                problems.Add($"Block preset '{(name.Length == 0 ? "(unnamed)" : name)}': {problem}.");
        }

        foreach (CleanupPreset preset in config.CleanupPresets ?? new List<CleanupPreset>())
        {
            string name = preset.Name?.Trim() ?? "";
            if (name.Length > 0 && !names.Add(name))
                problems.Add($"Preset '{name}': the name is used more than once.");

            string problem = PresetBuilder.Problem(preset);
            if (problem != null)
                problems.Add($"Cleanup preset '{(name.Length == 0 ? "(unnamed)" : name)}': {problem}.");
        }
    }

    private static void ValidateInfoCommands(PluginConfig config, List<string> problems)    {
        HashSet<string> commands = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (InfoCommand info in config.InfoCommands ?? new List<InfoCommand>())
        {
            string command = info.Command?.Trim() ?? "";
            if (command.Length == 0)
            {
                problems.Add("Info command: every entry needs a command name.");
                continue;
            }

            if (!commands.Add(command))
                problems.Add($"Info command '{command}': the name is used more than once.");

            if (
                command.Equals("help", StringComparison.OrdinalIgnoreCase)
                || command.Equals("admin", StringComparison.OrdinalIgnoreCase)
            )
                problems.Add($"Info command '{command}': the name is reserved.");
        }
    }

    private static void ValidatePermissions(PluginConfig config, List<string> problems)
    {
        ValidateRules(config.PlayerPermissions, "player", problems);
        ValidateRules(config.GameRolePermissions, "game role", problems);
        ValidateRules(config.DiscordRolePermissions, "Discord role", problems);
    }

    private static readonly HashSet<string> PromoteLevels =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "None",
            "Scripter",
            "Moderator",
            "SpaceMaster",
            "Admin",
            "Owner",
        };

    private static void ValidateRules(
        List<CommandPermissionRule> rules,
        string kind,
        List<string> problems
    )
    {
        foreach (CommandPermissionRule rule in rules ?? new List<CommandPermissionRule>())
        {
            if (string.IsNullOrWhiteSpace(rule.Subject))
                problems.Add($"Permission rule ({kind}): the subject is empty.");
            if (string.IsNullOrWhiteSpace(rule.Command))
                problems.Add($"Permission rule ({kind}): the command is empty.");

            if (kind == "game role" && !PromoteLevels.Contains(rule.Subject?.Trim() ?? ""))
                problems.Add(
                    $"Permission rule (game role): '{rule.Subject}' is not a promote level."
                );
        }
    }

    private static void ValidateDiscord(PluginConfig config, List<string> problems)
    {
        foreach (DiscordLogHandlerConfig handler in config.DiscordLogHandlers ?? new List<DiscordLogHandlerConfig>())
        {
            string name = string.IsNullOrWhiteSpace(handler.Name) ? "(unnamed)" : handler.Name;
            if (handler.Enabled && string.IsNullOrWhiteSpace(handler.ChannelId))
                problems.Add($"Discord handler '{name}': a channel ID is required.");

            if (handler.MinLevel > handler.MaxLevel)
                problems.Add($"Discord handler '{name}': MinLevel is above MaxLevel.");

            if (!string.IsNullOrWhiteSpace(handler.ChannelId) && !IsSnowflake(handler.ChannelId))
                problems.Add($"Discord handler '{name}': the channel ID must be numeric.");
            if (!IdsAreValid(handler.RolePings))
                problems.Add($"Discord handler '{name}': role pings must be numeric IDs separated by commas.");
            if (!IdsAreValid(handler.UserPings))
                problems.Add($"Discord handler '{name}': user pings must be numeric IDs separated by commas.");
        }
    }

    private static void ValidateHomes(PluginConfig config, List<string> problems)
    {
        if (config.HomeCooldownSeconds < 0)
            problems.Add("Homes: the cooldown cannot be negative.");
        if (config.MaxHomesPerPlayer < 0)
            problems.Add("Homes: the home limit cannot be negative.");
        foreach (HomeRankLimit limit in config.HomeRankLimits ?? new List<HomeRankLimit>())
        {
            if (limit.MaxHomes < 0)
                problems.Add($"Homes: rank {limit.Rank} has a negative limit.");
        }
    }

    private static void ValidateShipFixer(PluginConfig config, List<string> problems)
    {
        if (config.ShipFixerSpeedThresholdMps < 0)
            problems.Add("Ship fixer: the speed threshold cannot be negative.");
        if (config.ShipFixerSafeSearchRadius < 0)
            problems.Add("Ship fixer: the safe search radius cannot be negative.");
        if (config.ShipFixerConfirmationInSeconds < 0)
            problems.Add("Ship fixer: the confirmation window cannot be negative.");
        if (config.ShipFixerCooldownInSeconds < 0)
            problems.Add("Ship fixer: the cooldown cannot be negative.");
    }

    private static bool IsSnowflake(string value) =>
        !string.IsNullOrWhiteSpace(value) && value.All(char.IsDigit);

    private static bool IdsAreValid(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return true;

        return value
            .Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)
            .All(part => part.All(char.IsDigit));
    }
}
