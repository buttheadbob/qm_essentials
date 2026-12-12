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
using ServerPlugin.Features.Support;
using ServerPlugin.Ports;
using Shared.Config;
using Shared.Logging;
using Shared.Tools;
using VRage.Game.ModAPI;
using static ServerPlugin.InvariantText;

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

        /// <summary>Imported, but worth a look: the result may not be what the old config did.</summary>
        public List<string> Warnings { get; } = new List<string>();

        public List<string> Errors { get; } = new List<string>();

        public bool HasErrors => Errors.Count > 0;

        public string ToText()
        {
            StringBuilder text = new StringBuilder();
            text.Append("Import report for ").AppendLine(Source);
            text.Append("Imported: ").AppendLine(Count(Imported));

            foreach (string line in Imported)
                text.Append("  + ").AppendLine(line);

            if (Skipped.Count > 0)
            {
                text.Append("Skipped: ").AppendLine(Count(Skipped));
                foreach (string line in Skipped)
                    text.Append("  - ").AppendLine(line);
            }

            if (Warnings.Count > 0)
            {
                text.Append("Warnings: ").AppendLine(Count(Warnings));
                foreach (string line in Warnings)
                    text.Append("  * ").AppendLine(line);
            }

            if (Errors.Count > 0)
            {
                text.Append("Errors: ").AppendLine(Count(Errors));
                foreach (string line in Errors)
                    text.Append("  ! ").AppendLine(line);
            }

            return text.ToString();
        }

        private static string Count(List<string> lines) =>
            lines.Count.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Legacy files that exist on this server, in the order they are preferred.</summary>
    public static List<string> FindLegacySources()
    {
        List<string> found = new List<string>();
        foreach (
            string path in new[]
            {
                PluginPaths.LegacySensEssentials,
                PluginPaths.LegacyQmEssentials,
                PluginPaths.LegacySensEssentialsTorchCopy,
                PluginPaths.LegacySenxsUtilities,
            }
        )
        {
            if (File.Exists(path) && !found.Contains(path))
                found.Add(path);
        }

        return found;
    }

    /// <summary>
    /// The configs that make up a whole Essentials setup. Senxs Utilities is not one of them:
    /// it only adds Discord log handlers and suit refill, so it is merged after the base.
    /// </summary>
    private static List<string> BaseSources()
    {
        List<string> bases = new List<string>();
        foreach (string path in FindLegacySources())
        {
            if (DetectKind(path) != SourceKind.Senxs)
                bases.Add(path);
        }

        return bases;
    }

    /// <summary>
    /// First-run import. Runs only when the new config does not exist yet. With
    /// one legacy source it imports automatically; with several it refuses to
    /// guess and leaves them for "!ess admin importconfig".
    /// </summary>
    public static bool TryAutoImport(IPluginLogger log)
    {
        if (File.Exists(PluginPaths.ConfigFile))
            return false;

        List<string> bases = BaseSources();
        if (bases.Count > 1)
        {
            log.Warning(
                "Several legacy Essentials configs were found; not importing automatically. "
                    + "Use !ess admin importconfig check/apply <path>. Files: {0}",
                string.Join(", ", bases)
            );
            return false;
        }

        // The base config first, then Senxs Utilities merged into it.
        List<string> order = new List<string>(bases);
        foreach (string path in FindLegacySources())
        {
            if (DetectKind(path) == SourceKind.Senxs)
                order.Add(path);
        }

        bool imported = false;
        foreach (string source in order)
        {
            ImportReport report = Apply(source, log, archive: true);
            if (report.HasErrors)
            {
                log.Warning(
                    "Legacy config {0} was not imported because of errors. The file was kept. {1}",
                    source,
                    report.ToText()
                );
                continue;
            }

            log.Info("Imported legacy config {0}. {1}", source, report.ToText());
            imported = true;
        }

        return imported;
    }

    /// <summary>Dry run: report what would be imported, without changing anything.</summary>
    public static ImportReport Check(string path, IPluginLogger log) =>
        Convert(path, StartingConfig(path), log, archive: false);

    /// <summary>Converts a legacy file into the given config without saving; tests drive merges with it.</summary>
    internal static ImportReport ImportInto(string path, PluginConfig target, IPluginLogger log) =>
        Convert(path, target, log, archive: false);

    /// <summary>
    /// Imports into <paramref name="target"/>, saves it to the new config path,
    /// reloads it to verify, then archives or deletes the legacy file.
    /// </summary>
    public static ImportReport Apply(string path, IPluginLogger log, bool archive)
    {
        PluginConfig target = StartingConfig(path);
        ImportReport report = Convert(path, target, log, archive);

        if (report.HasErrors)
            return report;

        try
        {
            SaveConfig(target);
            PluginConfig reloaded = LoadConfig();
            if (reloaded == null)
                throw new InvalidOperationException("The saved config could not be read back.");

            WriteTextAtomically(PluginPaths.ImportReportFile, report.ToText());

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
            document = SafeXml.Load(path);
        }
        catch (Exception e)
        {
            log.Warning(e, "Could not read the legacy config XML {0}", path);
            report.Errors.Add($"Could not read the XML: {e.Message}");
            return report;
        }

        if (document.Root == null)
        {
            report.Errors.Add("The file has no root element.");
            return report;
        }

        switch (KindOf(document.Root))
        {
            case SourceKind.Qm:
                ImportQm(path, target, report, log);
                break;
            case SourceKind.Senxs:
                ImportSenxs(document.Root, target, report);
                break;
            default:
                ImportSensEssentials(document.Root, target, report);
                break;
        }

        return report;
    }

    private enum SourceKind
    {
        Unknown,
        Qm,
        Sens,
        Senxs,
    }

    private static SourceKind KindOf(XElement root)
    {
        string name = root.Name.LocalName;
        if (name == "PluginConfig")
            return SourceKind.Qm;

        // Senxs Utilities saves its S_Config; the log handler list and master switch identify it.
        if (
            name == "S_Config"
            || (root.Element("LogHandlers") != null && root.Element("MasterSwitch") != null)
        )
            return SourceKind.Senxs;

        return SourceKind.Sens;
    }

    private static SourceKind DetectKind(string path)
    {
        try
        {
            XElement root = SafeXml.Load(path).Root;
            return root == null ? SourceKind.Unknown : KindOf(root);
        }
        catch (Exception ex)
        {
            Plugin.Instance?.Log.Debug(ex, "Could not read {0} to detect its kind", path);
            return SourceKind.Unknown;
        }
    }

    /// <summary>
    /// A whole config starts from the defaults. Senxs Utilities adds to the config that is
    /// there, so it starts from the live config, or the saved one, and keeps everything else.
    /// </summary>
    private static PluginConfig StartingConfig(string path)
    {
        if (DetectKind(path) != SourceKind.Senxs)
            return new PluginConfig();

        try
        {
            XmlSerializer serializer = new XmlSerializer(typeof(PluginConfig));
            if (Plugin.Instance?.PluginConfig is PluginConfig live)
            {
                using (StringWriter writer = new StringWriter(CultureInfo.InvariantCulture))
                {
                    serializer.Serialize(writer, live);
                    XmlReaderSettings settings = new XmlReaderSettings
                    {
                        DtdProcessing = DtdProcessing.Prohibit,
                        XmlResolver = null,
                    };
                    using (StringReader text = new StringReader(writer.ToString()))
                    using (XmlReader reader = XmlReader.Create(text, settings))
                        return (PluginConfig)serializer.Deserialize(reader);
                }
            }

            if (File.Exists(PluginPaths.ConfigFile))
                return LoadConfig() ?? new PluginConfig();
        }
        catch (Exception ex)
        {
            // An unreadable current config falls back to the defaults, as for any other source.
            Plugin.Instance?.Log.Warning(ex, "The current config could not be read for the import");
        }

        return new PluginConfig();
    }

    private static void ImportSenxs(XElement root, PluginConfig target, ImportReport report)
    {
        // The old plugin had a master switch that turned every feature off.
        bool master = SenxsBool(root, "MasterSwitch", true);

        target.DiscordLoggingEnabled = master && SenxsBool(root, "Log2Discord", true);
        report.Imported.Add($"Log2Discord -> DiscordLoggingEnabled = {target.DiscordLoggingEnabled}");

        // Sens Essentials reads a file without AdminToolsEnable as off, so this does too.
        target.SuitRefillEnabled = master && SenxsBool(root, "AdminToolsEnable", false);
        target.SuitRefillAdmins = target.SuitRefillEnabled;
        target.SuitRefillEveryone = SenxsBool(root, "IsLobby", false);
        target.SuitRefillOxygen = SenxsBool(root, "AdminRefillOxygen", true);
        target.SuitRefillHydrogen = SenxsBool(root, "AdminRefillHydrogen", true);
        target.SuitRefillEnergy = SenxsBool(root, "AdminRefillEnergy", true);
        target.SuitRefillHealth = SenxsBool(root, "AdminRefillHealth", true);
        target.SuitRefillFood = SenxsBool(root, "AdminRefillFood", true);
        target.SuitRefillRadiationImmunity = SenxsBool(root, "AdminResetRadiationImmunity", true);
        target.SuitResetRadiation = SenxsBool(root, "AdminResetRadiation", true);
        report.Imported.Add($"Suit refill settings (enabled = {target.SuitRefillEnabled})");

        // The old limit was messages per second; the new one is seconds between messages.
        report.Skipped.Add(
            Inv(
                $"Log2DiscordRateLimitPerSecond: the new limit is seconds between messages, kept at {target.DiscordLogRateLimitSeconds}"
            )
        );
        target.DiscordStackTraceInlineLimit = Math.Min(Math.Max(SenxsInt(root, "Log2DiscordStackTraceEmbedLimit", 2000), 0), 2500);
        report.Imported.Add(Inv($"Log2DiscordStackTraceEmbedLimit -> DiscordStackTraceInlineLimit = {target.DiscordStackTraceInlineLimit}"));

        List<DiscordLogHandlerConfig> handlers = new List<DiscordLogHandlerConfig>(
            target.DiscordLogHandlers ?? new List<DiscordLogHandlerConfig>()
        );
        int added = 0;
        XElement list = SenxsChild(root, "LogHandlers");
        foreach (XElement handler in list?.Elements() ?? Enumerable.Empty<XElement>())
        {
            string name = SenxsText(handler, "Name");
            if (
                name.Length > 0
                && handlers.Exists(h => string.Equals(h.Name, name, StringComparison.OrdinalIgnoreCase))
            )
            {
                report.Skipped.Add($"Log handler '{name}': a handler with this name already exists");
                continue;
            }

            if (SenxsText(handler, "DiscordWebHook").Length > 0)
                report.Skipped.Add(
                    $"Log handler '{name}': the webhook URL is not imported; webhooks are not supported"
                );

            handlers.Add(
                new DiscordLogHandlerConfig
                {
                    Name = name,
                    // A handler needs a channel before it can be switched on.
                    ChannelId = "",
                    Enabled = false,
                    MinLevel = Level(SenxsInt(handler, "MinLogLevel", 0)),
                    MaxLevel = Level(SenxsInt(handler, "MaxLogLevel", 5)),
                    LoggerNames = SenxsList(handler, "LogNames"),
                    IgnoredLoggerNames = SenxsList(handler, "LogNames_Ignore"),
                    RolePings = SenxsList(handler, "RolesToPing"),
                    UserPings = SenxsList(handler, "MembersToPing"),
                    OnlyWhenServerOnline = SenxsBool(handler, "OnlyWhenServerOnline", false),
                    IncludeStackTrace = true,
                }
            );
            added++;
        }

        target.DiscordLogHandlers = handlers;
        if (added > 0)
        {
            report.Imported.Add(
                Inv($"LogHandlers ({added} handler(s), switched off: set each ChannelId in the UI, then enable it)")
            );
        }

        report.Imported.Add("Remove the Senxs Utilities plugin, otherwise log entries are posted twice.");
    }

    private static DiscordLogLevel Level(int ordinal) =>
        (DiscordLogLevel)Math.Min(Math.Max(ordinal, 0), (int)DiscordLogLevel.Fatal);

    private static XElement SenxsChild(XElement parent, string name) =>
        parent.Elements().FirstOrDefault(e => e.Name.LocalName == name);

    private static string SenxsText(XElement parent, string name) =>
        SenxsChild(parent, name)?.Value.Trim() ?? "";

    private static bool SenxsBool(XElement parent, string name, bool fallback) =>
        bool.TryParse(SenxsText(parent, name), out bool value) ? value : fallback;

    private static int SenxsInt(XElement parent, string name, int fallback) =>
        int.TryParse(SenxsText(parent, name), NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)
            ? value
            : fallback;

    // Lists were saved as one element per value, for example <LogNames><string>Torch</string></LogNames>.
    private static string SenxsList(XElement parent, string name) =>
        JoinWith(
            ',',
            SenxsChild(parent, name)
                    ?.Elements()
                    .Select(e => e.Value.Trim())
                    .Where(value => value.Length > 0)
                ?? Enumerable.Empty<string>()
        );

    private static void ImportQm(
        string path,
        PluginConfig target,
        ImportReport report,
        IPluginLogger log
    )
    {
        try
        {
            XmlSerializer serializer = new XmlSerializer(typeof(PluginConfig));
            using (FileStream stream = File.OpenRead(path))
            {
                if (SafeXml.Deserialize(serializer, stream) is not PluginConfig legacy)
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
            log.Warning(e, "Could not deserialize the qm Essentials config {0}", path);
            report.Errors.Add($"Could not deserialize the qm Essentials config: {e.Message}");
        }
    }

    /// <summary>Which build of Sens Essentials saved the file; the two name some options differently.</summary>
    private enum SensFormat
    {
        Torch,
        Magnetar,
    }

    /// <summary>
    /// The Torch build saves its shared EssentialsConfig with XmlSerializer: every option, with the
    /// names CommandTrigger, BlockLists and URL. The Magnetar build saves its MagnetarConfig through the
    /// Magnetar config storage: only options that differ from their default, with the names Trigger,
    /// BlockPresets and Url. The readers below accept both names for each option, so this only
    /// decides how the report describes the file.
    /// </summary>
    private static SensFormat FormatOf(XElement root) =>
        root.Name.LocalName == "MagnetarConfig"
        || root.Element("BlockPresets") != null
        || root.Element("SharedConfig") != null
            ? SensFormat.Magnetar
            : SensFormat.Torch;

    /// <summary>Sens Essentials keeps one backpack per player unless the option says otherwise.</summary>
    private const int SensDefaultBackpackLimit = 1;

    private static void ImportSensEssentials(XElement root, PluginConfig target, ImportReport report)
    {
        SensFormat format = FormatOf(root);
        if (format == SensFormat.Magnetar)
        {
            report.Imported.Add(
                "Source: Sens Essentials for Magnetar (MagnetarConfig; options at their default are not in the file)"
            );
        }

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
                case "BlockPresets":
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
                case "DiscordRateLimitPerSecond":
                    report.Skipped.Add(
                        Inv(
                            $"DiscordRateLimitPerSecond: the new limit is seconds between messages, kept at {target.DiscordLogRateLimitSeconds}"
                        )
                    );
                    continue;
                case "DiscordStackTraceEmbedLimit":
                    if (
                        int.TryParse(
                            element.Value.Trim(),
                            System.Globalization.NumberStyles.Integer,
                            System.Globalization.CultureInfo.InvariantCulture,
                            out int stackLimit
                        )
                    )
                    {
                        target.DiscordStackTraceInlineLimit = Math.Min(Math.Max(stackLimit, 0), 2500);
                        report.Imported.Add(
                            Inv($"DiscordStackTraceEmbedLimit -> DiscordStackTraceInlineLimit = {target.DiscordStackTraceInlineLimit}")
                        );
                    }
                    else
                        report.Skipped.Add($"DiscordStackTraceEmbedLimit: '{element.Value}' is not a number");
                    continue;
                case "SenxsUtilitiesImported":
                    report.Skipped.Add("SenxsUtilitiesImported: only Sens Essentials itself used this marker");
                    continue;
                case "SharedConfig":
                    report.Skipped.Add(
                        "SharedConfig: shared configs are replaced by named config profiles in the Quasar page"
                    );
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

        // The Magnetar build leaves every option at its default out of the file, and the Sens Essentials
        // default is not always this plugin's default.
        if (format == SensFormat.Magnetar && root.Element("BackpackLimit") == null)
        {
            target.BackpackLimit = SensDefaultBackpackLimit;
            report.Imported.Add(
                Inv($"BackpackLimit = {SensDefaultBackpackLimit} (not in the file; the Sens Essentials default)")
            );
        }

        // The switch is imported as the file has it, wherever it sits in the file, and never inferred
        // from the rules: a config that has rules and the switch off stays off.
        int ruleCount = target.PlayerPermissions?.Count ?? 0;
        if (root.Element("EnableCommandPermissions") != null || root.Element("PlayerPermissions") != null)
        {
            report.Imported.Add(
                Inv(
                    $"Command permission enforcement is {(target.EnableCommandPermissions ? "on" : "off")} as in the source file ({ruleCount} rule(s) imported)"
                )
            );
        }

        if (ruleCount > 0 && !target.EnableCommandPermissions)
        {
            report.Warnings.Add(
                "Command permission rules were imported but enforcement is off, as it was in the source file. Turn it on with !ess admin permissions on when you want the rules to apply."
            );
        }
    }

    private static void ImportAutoCommands(
        XElement element,
        PluginConfig target,
        ImportReport report
    )
    {
        List<AutoCommand> commands = new List<AutoCommand>();
        HashSet<string> commandPaths = KnownCommandPaths();
        int simSpeedSettings = 0;
        foreach (XElement commandElement in element.Elements())
        {
            string name = ChildValue(commandElement, "Name");
            string shown = name.Trim().Length == 0 ? "(unnamed)" : name.Trim();

            // The Torch build names the trigger CommandTrigger, the Magnetar build Trigger. Sens
            // keeps the ratio between 0 and 1 and the count at 0 or more; so does the import.
            AutoCommand command = new AutoCommand
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = name,
                Trigger = ImportTrigger(ChildAny(commandElement, "CommandTrigger", "Trigger"), shown, report),
                Compare = ParseEnum(ChildValue(commandElement, "Compare"), TriggerCompare.LessThan),
                DayOfWeek = ParseEnum(ChildValue(commandElement, "DayOfWeek"), AutoDayOfWeek.All),
                TriggerRatio = Math.Min(Math.Max(ParseFloat(ChildValue(commandElement, "TriggerRatio")), 0f), 1f),
                TriggerCount = Math.Max(0d, ParseDouble(ChildValue(commandElement, "TriggerCount"))),
                Steps = new List<CommandStep>(),
            };

            if (command.Trigger == AutoTrigger.SimSpeed)
            {
                ImportSimSpeed(commandElement, ref command, report);
                simSpeedSettings++;
            }
            else
            {
                ImportInterval(ChildValue(commandElement, "Interval").Trim(), ref command, shown, report);
            }

            XElement stepsElement = commandElement.Element("Steps");
            if (stepsElement != null)
            {
                foreach (XElement stepElement in stepsElement.Elements())
                {
                    int number = command.Steps.Count + 1;
                    command.Steps.Add(
                        new CommandStep
                        {
                            Delay = ImportDelay(ChildValue(stepElement, "Delay").Trim(), shown, number, report),
                            Action = StepAction.Command,
                            Command = ImportStepLine(ChildValue(stepElement, "Command"), commandPaths, shown, number, report),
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
        int votes = commands.Count(auto => auto.Trigger == AutoTrigger.Vote);
        if (votes > 0)
        {
            report.Imported.Add(
                Inv(
                    $"Vote auto commands ({votes}): Interval, TriggerCount and TriggerRatio are imported as they are; Essentials uses them as Sens Essentials does (Interval is how long the vote lasts, TriggerCount the seconds before the same player can start another vote, TriggerRatio the share of online players that must vote yes)"
                )
            );
        }

        if (simSpeedSettings > 0)
            report.Imported.Add(
                Inv($"Sim speed duration, cooldown and hysteresis ({simSpeedSettings} command(s))")
            );
    }

    /// <summary>The commands of this plugin by path without the root, or null when the table is not available.</summary>
    private static HashSet<string> KnownCommandPaths()
    {
        CommandLevelTable table = CommandPermissions.LevelProvider();
        return table == null || table.Count == 0
            ? null
            : new HashSet<string>(table.Paths, StringComparer.OrdinalIgnoreCase);
    }

    private static AutoTrigger ImportTrigger(string text, string shown, ImportReport report)
    {
        string trigger = text.Trim();
        if (trigger.Length == 0)
            return AutoTrigger.Disabled;

        if (TryParseEnum(trigger, out AutoTrigger parsed))
            return parsed;

        report.Warnings.Add(
            $"Auto command '{shown}': the trigger '{trigger}' is not a trigger, so it is Disabled and runs only with !ess admin runauto"
        );
        return AutoTrigger.Disabled;
    }

    /// <summary>
    /// Sets the Interval of a command that is not a sim speed event. Sens Essentials read a text that
    /// is not a time as zero and refused to run a Timed, PlayerCount or GridCount command below a
    /// second and a Scheduled one at 24 hours or more; those are reported, as Essentials refuses them
    /// too. A Scheduled time that cannot be read was midnight there, and a vote length that cannot
    /// be used falls back to the vote length setting.
    /// </summary>
    private static void ImportInterval(string text, ref AutoCommand command, string shown, ImportReport report)
    {
        bool readable = TimeText.TryParse(text, out TimeSpan span);
        command.Interval = readable ? text : "";

        switch (command.Trigger)
        {
            case AutoTrigger.Scheduled:
                if (!readable)
                {
                    command.Interval = "00:00:00";
                    if (text.Length > 0)
                        report.Warnings.Add(
                            $"Auto command '{shown}': the interval '{text}' is not a time; Sens Essentials ran it at midnight, so it is 00:00:00"
                        );
                }

                break;

            case AutoTrigger.Vote:
                if ((readable && span < TimeSpan.FromSeconds(1)) || (!readable && text.Length > 0))
                {
                    command.Interval = "";
                    report.Warnings.Add(
                        $"Auto command '{shown}': the interval '{text}' is not a vote length of at least 1 second, so the vote length setting is used"
                    );
                }

                break;

            case AutoTrigger.Timed:
            case AutoTrigger.PlayerCount:
            case AutoTrigger.GridCount:
                break;

            default:
                if (!readable && text.Length > 0)
                {
                    command.Interval = "";
                    report.Warnings.Add(
                        $"Auto command '{shown}': the interval '{text}' is not a time and this trigger does not use it, so it is blank"
                    );
                }

                break;
        }

        string problem = AutoCommandRules.IntervalProblem(command);
        if (problem != null)
            report.Warnings.Add(
                $"Auto command '{shown}': will not run on its own, because the {problem} (interval '{text}'); Sens Essentials did not run it either"
            );
    }

    private static string ImportDelay(string text, string shown, int step, ImportReport report)
    {
        if (TimeText.IsBlankOrTime(text))
            return text;

        report.Warnings.Add(
            Inv($"Auto command '{shown}' step {step}: the delay '{text}' is not a time; Sens Essentials waited no time, so it is blank")
        );
        return "";
    }

    /// <summary>
    /// A step line as this plugin can run it. Sens Essentials ran any command of the host; a step here
    /// reaches only the !ess commands, so a line is mapped through the table of Sens commands, and one
    /// that cannot run is kept as it was and reported.
    /// </summary>
    private static string ImportStepLine(
        string line,
        HashSet<string> commandPaths,
        string shown,
        int step,
        ImportReport report
    )
    {
        if (SensCommandMap.TryMapStepLine(line, commandPaths, out string mapped, out string problem))
        {
            if (!string.Equals(mapped, line, StringComparison.Ordinal))
                report.Imported.Add(Inv($"Auto command '{shown}' step {step}: '{line.Trim()}' became '{mapped}'"));

            return mapped;
        }

        report.Warnings.Add(Inv($"Auto command '{shown}' step {step}: will not run: '{line.Trim()}': {problem}"));
        return line;
    }

    /// <summary>
    /// Sens Essentials keeps the sim speed settings in their own elements: the duration the sim speed
    /// must stay past the ratio, the cooldown between runs and the optional hysteresis. They map to
    /// TriggerCount (seconds held), Interval (cooldown) and the two hysteresis fields. An element that
    /// is not in the file has the Sens Essentials default: 5 seconds and 30 seconds, as the Magnetar
    /// build leaves out an option that is at its default.
    /// </summary>
    private static void ImportSimSpeed(XElement commandElement, ref AutoCommand command, ImportReport report)
    {
        TimeSpan duration = SensTime(commandElement, "SimSpeedDuration", TimeSpan.FromSeconds(5), command.Name, report);
        TimeSpan cooldown = SensTime(commandElement, "SimSpeedCooldown", TimeSpan.FromSeconds(30), command.Name, report);

        command.TriggerCount = duration.TotalSeconds;

        // A zero cooldown means none in Sens. Here a blank or zero Interval means 60 seconds, and
        // triggers are checked once a second, so one second is the nearest to none.
        command.Interval = (cooldown > TimeSpan.Zero ? cooldown : TimeSpan.FromSeconds(1)).ToString(
            "c",
            CultureInfo.InvariantCulture
        );

        if (commandElement.Element("HysteresisEnabled") != null || commandElement.Element("HysteresisRatio") != null)
        {
            float recovery = ParseFloat(ChildValue(commandElement, "HysteresisRatio"));
            command.HysteresisEnabled = ParseBool(ChildValue(commandElement, "HysteresisEnabled").Trim());

            // Unset, zero, negative or not a number mean the default; Sens caps it at 1.
            command.HysteresisRatio = recovery > 0f
                ? Math.Min(recovery, 1f)
                : TriggerMath.DefaultRecoveryRatio;
        }
    }

    private static TimeSpan SensTime(
        XElement parent,
        string name,
        TimeSpan fallback,
        string commandName,
        ImportReport report
    )
    {
        XElement element = parent.Element(name);
        if (element == null)
            return fallback;

        string text = element.Value.Trim();
        if (TriggerMath.TryParseSpan(text, out TimeSpan span) && span >= TimeSpan.Zero)
            return span;

        string used = fallback.ToString("c", CultureInfo.InvariantCulture);
        report.Skipped.Add(
            Inv($"Auto command '{commandName}': {name} '{text}' is not a time, using {used}")
        );
        return fallback;
    }

    private static void ImportInfoCommands(
        XElement element,
        PluginConfig target,
        ImportReport report
    )
    {
        List<Shared.Config.InfoCommand> commands = new List<Shared.Config.InfoCommand>();
        HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (XElement commandElement in element.Elements())
        {
            // Sens Essentials answered a chat message that was the whole Command text, whatever the
            // characters, with or without the !. Essentials answers the first word of a !line, in
            // letters, digits, - and _. The surrounding spaces, the ! and the case change nothing.
            string configured = ChildValue(commandElement, "Command");
            string shown = configured.Trim();
            string problem = InfoCommandRules.NameProblem(configured);
            Shared.Config.InfoCommand info = new Shared.Config.InfoCommand
            {
                Command = problem == null ? "!" + InfoCommandRules.ConfiguredName(configured) : shown,
                ChatResponse = ChildValue(commandElement, "ChatResponse"),
                DialogResponse = ChildValue(commandElement, "DialogResponse"),
                URL = ChildAny(commandElement, "URL", "Url"),
            };
            commands.Add(info);

            if (problem != null)
                report.Warnings.Add($"Info command '{shown}': will not answer in chat, because {problem}");
            else if (!InfoCommandRules.HasResponse(info))
                report.Warnings.Add(
                    $"Info command '{shown}': will not answer in chat, because it has no chat, dialog or URL response (Sens Essentials swallowed the message and showed nothing)"
                );
            else if (!names.Add(InfoCommandRules.ConfiguredName(configured)))
                report.Warnings.Add(
                    $"Info command '{shown}': another info command already has this name, and the first one that has a response answers"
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
                            Delay = ImportPresetDelay(ChildValue(itemElement, "Delay").Trim(), "Block preset", presetElement, report),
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
        report.Imported.Add($"{element.Name.LocalName} ({presets.Count} preset(s))");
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
                            Delay = ImportPresetDelay(ChildValue(targetElement, "Delay").Trim(), "Cleanup preset", presetElement, report),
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

    private static string ImportPresetDelay(string text, string kind, XElement presetElement, ImportReport report)
    {
        if (TimeText.IsBlankOrTime(text))
            return text;

        report.Warnings.Add(
            $"{kind} '{ChildValue(presetElement, "Name").Trim()}': the delay '{text}' is not a time; Sens Essentials waited no time, so it is blank"
        );
        return "";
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

    private static void ImportPlayerPermissions(
        XElement element,
        PluginConfig target,
        ImportReport report
    )
    {
        List<CommandPermissionRule> rules = new List<CommandPermissionRule>();
        HashSet<ulong> seen = new HashSet<ulong>();
        CommandLevelTable registry = CommandPermissions.LevelProvider();
        int players = 0;
        int sourceRules = 0;
        foreach (XElement playerElement in element.Elements())
        {
            string name = ChildValue(playerElement, "PlayerName").Trim();
            string idText = ChildValue(playerElement, "SteamId").Trim();
            string label = name.Length > 0 ? name : idText.Length > 0 ? idText : "(unnamed)";

            // Sens Essentials finds a player by Steam id only, uses the first entry of an id, and
            // ignores an entry without one. A rule of Allow now lends a rank, so an entry that did
            // nothing before must not start to apply because of a name.
            if (
                !ulong.TryParse(idText, NumberStyles.None, CultureInfo.InvariantCulture, out ulong steamId)
                || steamId == 0
            )
            {
                report.Skipped.Add(
                    $"Player '{label}': the entry has no Steam ID, so its rules did nothing in Sens Essentials and are not imported"
                );
                continue;
            }

            if (!seen.Add(steamId))
            {
                report.Skipped.Add(
                    $"Player '{label}': another entry above uses the same Steam ID; Sens Essentials uses only the first, so this one is not imported"
                );
                continue;
            }

            players++;
            List<SensRule> source = new List<SensRule>();
            XElement rulesElement = playerElement.Element("Rules");
            foreach (XElement ruleElement in rulesElement?.Elements() ?? Enumerable.Empty<XElement>())
            {
                string access = ChildValue(ruleElement, "Access").Trim();
                bool allow = access.Equals("Allow", StringComparison.OrdinalIgnoreCase);
                if (!allow && !access.Equals("Deny", StringComparison.OrdinalIgnoreCase))
                {
                    report.Skipped.Add(
                        $"Rule '{ChildValue(ruleElement, "Command")}' of {label}: the access '{access}' is neither Allow nor Deny, so it was not imported"
                    );
                    continue;
                }

                source.Add(new SensRule(ChildValue(ruleElement, "Command"), allow));
            }

            sourceRules += source.Count;
            SensRuleMapping mapping = SensCommandMap.MapRules(
                steamId.ToString(CultureInfo.InvariantCulture),
                label,
                source,
                registry
            );
            rules.AddRange(mapping.Rules);
            report.Imported.AddRange(mapping.Mapped);
            report.Skipped.AddRange(mapping.Skipped);
            report.Warnings.AddRange(mapping.Warnings);
        }

        // The switch is imported by ImportSensEssentials as the file has it; the rules never set it.
        target.PlayerPermissions = rules;
        report.Imported.Add(
            Inv(
                $"PlayerPermissions ({sourceRules} rule(s) of {players} player(s); {rules.Count} Essentials rule(s) written, with the command paths mapped to this plugin's)"
            )
        );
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
            string name = ChildValue(handlerElement, "Name").Trim();
            string shown = name.Length == 0 ? "(unnamed)" : name;

            foreach (string levelName in new[] { "MinLevel", "MaxLevel" })
            {
                string levelText = ChildValue(handlerElement, levelName).Trim();
                if (levelText.Length > 0 && !TryParseSensLevel(levelText, out _))
                    report.Warnings.Add(
                        $"Discord handler '{shown}': {levelName} '{levelText}' is not a log level, so the default is used"
                    );
            }

            // Sens Essentials posts to a webhook; this plugin posts to a channel through the bot. A
            // handler cannot work until its channel is set, so it comes in switched off, as the
            // migration guide says, whatever it was before.
            handlers.Add(
                new DiscordLogHandlerConfig
                {
                    Name = name,
                    ChannelId = "",
                    Enabled = false,
                    MinLevel = ParseSensLevel(ChildValue(handlerElement, "MinLevel"), DiscordLogLevel.Warning),
                    MaxLevel = ParseSensLevel(ChildValue(handlerElement, "MaxLevel"), DiscordLogLevel.Fatal),
                    LoggerNames = ChildValue(handlerElement, "LoggerNames"),
                    IgnoredLoggerNames = ChildValue(handlerElement, "IgnoredLoggerNames"),
                    RolePings = ChildValue(handlerElement, "RolePings"),
                    UserPings = ChildValue(handlerElement, "UserPings"),
                    OnlyWhenServerOnline = ParseBool(ChildValue(handlerElement, "OnlyWhenServerOnline")),
                    IncludeStackTrace = true,
                }
            );

            bool wasOn =
                handlerElement.Element("Enabled") == null || ParseBool(ChildValue(handlerElement, "Enabled").Trim());
            report.Imported.Add(
                $"Discord handler '{shown}': switched off with an empty channel{(wasOn ? " (it was on)" : "")}; set its channel ID in the UI, then turn it on"
            );

            // The URL itself is a secret and is never written to a report.
            if (ChildValue(handlerElement, "WebhookUrl").Trim().Length > 0)
                report.Skipped.Add(
                    $"Discord handler '{shown}': the webhook URL is not imported; webhooks are not supported"
                );
        }

        target.DiscordLogHandlers = handlers;
        if (handlers.Count > 0)
        {
            report.Imported.Add(
                Inv($"DiscordLogHandlers ({handlers.Count} handler(s), all switched off until each has a channel ID)")
            );
        }
    }

    /// <summary>
    /// A Sens Essentials log level by its name (Trace, Debug, Info, Warn, Error, Fatal; Warning and
    /// Critical are accepted too) or its number, which is NLog's order. Anything else gives the fallback.
    /// </summary>
    internal static DiscordLogLevel ParseSensLevel(string text, DiscordLogLevel fallback) =>
        TryParseSensLevel(text, out DiscordLogLevel level) ? level : fallback;

    private static bool TryParseSensLevel(string text, out DiscordLogLevel level)
    {
        level = DiscordLogLevel.Trace;
        string value = (text ?? "").Trim();
        if (value.Length == 0)
            return false;

        switch (value.ToLowerInvariant())
        {
            case "trace":
                return true;
            case "debug":
                level = DiscordLogLevel.Debug;
                return true;
            case "info":
                level = DiscordLogLevel.Info;
                return true;
            case "warn":
            case "warning":
                level = DiscordLogLevel.Warning;
                return true;
            case "error":
                level = DiscordLogLevel.Error;
                return true;
            case "fatal":
            case "critical":
                level = DiscordLogLevel.Fatal;
                return true;
        }

        if (
            !int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int ordinal)
            || ordinal < 0
            || ordinal > (int)DiscordLogLevel.Fatal
        )
            return false;

        level = (DiscordLogLevel)ordinal;
        return true;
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
            Plugin.Instance?.Log.Debug(e, "Could not apply the legacy value for {0}", property.Name);
            error = e.GetType().Name + ": " + e.Message;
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
        where T : struct => TryParseEnum(text, out T value) ? value : fallback;

    private static bool TryParseEnum<T>(string text, out T value)
        where T : struct
    {
        // Enum.TryParse accepts any number, so a value the model does not have must be refused here.
        // A flags enum (the days of the week) can hold a combination of its members.
        if (!Enum.TryParse(text, true, out value))
            return false;

        return typeof(T).IsDefined(typeof(FlagsAttribute), false) || Enum.IsDefined(typeof(T), value);
    }

    /// <summary>The text of the first of the named child elements that is present, or empty.</summary>
    private static string ChildAny(XElement parent, params string[] names)
    {
        foreach (string name in names)
        {
            XElement child = parent.Element(name);
            if (child != null)
                return child.Value;
        }

        return "";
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

    // Written under a temporary name and renamed into place, so a crash or full disk never leaves
    // a truncated file behind.
    private static void WriteTextAtomically(string path, string text)
    {
        string directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);

        string temporary = path + ".tmp";
        byte[] bytes = new UTF8Encoding(false).GetBytes(text);
        using (FileStream stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            using (BinaryWriter writer = new BinaryWriter(stream, Encoding.UTF8, true))
            {
                writer.Write(bytes);
                writer.Flush();
            }

            stream.Flush(true);
        }

        if (File.Exists(path))
            File.Replace(temporary, path, null);
        else
            File.Move(temporary, path);
    }

    private static PluginConfig LoadConfig()
    {
        using (FileStream stream = File.OpenRead(PluginPaths.ConfigFile))
            return SafeXml.Deserialize(new XmlSerializer(typeof(PluginConfig)), stream) as PluginConfig;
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
            DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)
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

        ConfigImporter.ImportReport report = ConfigImporter.Check(source, EssentialsPorts.Logger);
        return report.ToText();
    }

    [Command("admin importconfig apply", "Import a legacy Essentials config, then archive or delete it.")]
    [Permission(MyPromoteLevel.Admin)]
    public string Apply(string path = null)
    {
        if (!TryResolvePath(path, out string source, out string error))
            return error;

        ConfigImporter.ImportReport report = ConfigImporter.Apply(source, EssentialsPorts.Logger, archive: true);
        return report.HasErrors
            ? "Import failed; the legacy file was kept.\n" + report.ToText()
            : "Import complete. The imported values are live.\n" + report.ToText();
    }

    [Command("admin importconfig", "List the legacy configs found on this server.")]
    [Permission(MyPromoteLevel.Admin)]
    public string Sources()
    {
        IReadOnlyList<string> sources = EssentialsPorts.LegacyConfigSources();
        if (sources.Count == 0)
            return "No legacy Essentials configs were found.";

        return "Legacy configs:\n" + JoinWith('\n', sources);
    }

    [Command("admin configcheck", "Validate the current Essentials configuration and report problems.")]
    [Permission(MyPromoteLevel.Admin)]
    public IEnumerable<string> ConfigCheck()
    {
        PluginConfig config = EssentialsPorts.Config();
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

        IReadOnlyList<string> sources = EssentialsPorts.LegacyConfigSources();
        if (sources.Count == 0)
        {
            error = "No legacy config was found. Pass a full path to the file.";
            return false;
        }

        if (sources.Count > 1)
        {
            error = "Several legacy configs exist; pass the one to import:\n"
                + JoinWith('\n', sources);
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

            // A sim speed event is a heuristic of its own tab; its action is the
            // automation entry's steps, which may be added there at any time.
            if (
                (command.Steps == null || command.Steps.Count == 0)
                && command.Trigger != AutoTrigger.SimSpeed
            )
                problems.Add($"Auto command '{name}': it has no steps.");

            if (command.Trigger == AutoTrigger.Vote && !TriggerMath.IsRatio(command.TriggerRatio))
                problems.Add($"Auto command '{name}': the vote ratio must be a number from 0 to 1.");

            if (command.Trigger == AutoTrigger.SimSpeed && !TriggerMath.IsRatio(command.TriggerRatio))
                problems.Add($"Auto command '{name}': the sim speed ratio must be a number from 0 to 1.");

            if (
                command.Trigger == AutoTrigger.SimSpeed
                && !TriggerMath.IsRatio(command.HysteresisRatio)
            )
                problems.Add(
                    $"Auto command '{name}': the hysteresis recovery ratio must be a number from 0 to 1."
                );

            // The time rules are the runtime's own (AutoCommandRules), so a config that passes here runs.
            if (!TimeText.IsBlankOrTime(command.Interval))
                problems.Add(
                    $"Auto command '{name}': the interval '{command.Interval}' is not a time. {TimeText.Help}"
                );
            else if (AutoCommandRules.IntervalProblem(command) is { } intervalProblem)
                problems.Add($"Auto command '{name}': {intervalProblem}.");

            List<CommandStep> commandSteps = command.Steps ?? new List<CommandStep>();
            for (int stepNumber = 1; stepNumber <= commandSteps.Count; stepNumber++)
            {
                string delay = commandSteps[stepNumber - 1].Delay;
                if (!TimeText.IsBlankOrTime(delay))
                    problems.Add(
                        Inv(
                            $"Auto command '{name}': step {stepNumber} has the delay '{delay}', which is not a time. {TimeText.Help}"
                        )
                    );
            }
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
        Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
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

            string[] words = SensCommandMap.Words(rule.Command);
            if (rule.Allowed && words.Length == 1 && words[0] == "*")
                problems.Add(
                    $"Permission rule ({kind}) '{rule.Subject}': an Allow rule of * lends every command up to the Admin rank to everyone it names."
                );

            if (kind == "player" && rule.Subject?.Trim() == "0")
                problems.Add(
                    "Permission rule (player): 0 is not a Steam ID, so this rule never applies. Enter the player's Steam ID or name."
                );

            if (string.IsNullOrWhiteSpace(rule.Subject) || words.Length == 0)
                continue;

            // The same player and command twice: the second does nothing, or fights the first.
            string key = rule.Subject.Trim() + "|" + JoinWith(' ', words) + "|" + rule.Scope.ToString();
            if (!seen.TryGetValue(key, out bool earlier))
                seen.Add(key, rule.Allowed);
            else if (earlier == rule.Allowed)
                problems.Add(
                    $"Permission rule ({kind}) '{rule.Subject}' '{rule.Command}': the rule is listed more than once."
                );
            else
                problems.Add(
                    $"Permission rule ({kind}) '{rule.Subject}' '{rule.Command}': there is both an Allow and a Deny rule; Deny wins."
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

    private static readonly char[] IdSeparators = { ',', ' ' };

    private static bool IdsAreValid(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return true;

        return value
            .Split(IdSeparators, StringSplitOptions.RemoveEmptyEntries)
            .All(part => part.All(char.IsDigit));
    }
}
