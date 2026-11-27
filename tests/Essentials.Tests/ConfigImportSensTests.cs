using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PluginSdk.Commands;
using ServerPlugin.Features.Administration;
using ServerPlugin.Features.Automation;
using Shared.Config;
using Shared.Tools;
using VRage.Game.ModAPI;
using Xunit;

namespace Essentials.Tests;

/// <summary>
/// Importing a Sens Essentials config: both shapes it is saved in (the Torch build's EssentialsConfig and
/// the Magnetar build's MagnetarConfig), the Discord handlers, the command permission rules with their
/// paths mapped to this plugin's, and the enforcement switch.
/// </summary>
[Collection(EssentialsStaticsCollection.Name)]
public sealed class ConfigImportSensTests : IDisposable
{
    private const ulong BobId = 76561198000000002UL;

    // What the Magnetar config storage writes for the MagnetarConfig of the Sens Essentials Magnetar
    // build: the root is the type name, an option that is at its default is only a comment, a list is
    // an element named after the option with one element per entry named after the entry struct, and
    // the fields of a struct are elements named after the fields (see Docs/Migration.md).
    private const string MagnetarFile = """
        <?xml version="1.0" encoding="utf-8"?>
        <MagnetarConfig xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance" xmlns:xsd="http://www.w3.org/2001/XMLSchema">
          <!-- Stop every moving entity when the server starts -->
          <!-- <StopShipsOnStart>false</StopShipsOnStart> -->
          <StopShipsOnStart>true</StopShipsOnStart>

          <!-- Backpacks each player may have in the world -->
          <!-- <BackpackLimit>1</BackpackLimit> -->

          <!-- Shown to every player when they spawn. %player% is replaced with their name -->
          <!-- <Motd></Motd> -->
          <Motd>Welcome %player%</Motd>

          <!-- Opened in the player's Steam overlay instead of showing the MOTD text -->
          <MotdUrl>https://example.invalid/welcome</MotdUrl>

          <NewUserMotdUrl>true</NewUserMotdUrl>

          <!-- Commands that run on a timer -->
          <AutoCommands>
            <AutoCommandEntry>
              <Name>Restart vote</Name>
              <Trigger>Vote</Trigger>
              <Interval>00:01:00</Interval>
              <DayOfWeek>All</DayOfWeek>
              <Compare>LessThan</Compare>
              <TriggerCount>600</TriggerCount>
              <TriggerRatio>0.6</TriggerRatio>
              <SimSpeedDuration>00:00:05</SimSpeedDuration>
              <SimSpeedCooldown>00:00:30</SimSpeedCooldown>
              <HysteresisEnabled>false</HysteresisEnabled>
              <HysteresisRatio>0.7</HysteresisRatio>
              <Steps>
                <AutoCommandStepEntry>
                  <Command>!ess admin restart</Command>
                  <Delay>00:00:10</Delay>
                </AutoCommandStepEntry>
              </Steps>
            </AutoCommandEntry>
            <AutoCommandEntry>
              <Name>Slow server</Name>
              <Trigger>SimSpeed</Trigger>
              <Interval>00:00:00</Interval>
              <DayOfWeek>All</DayOfWeek>
              <Compare>LessThan</Compare>
              <TriggerCount>0</TriggerCount>
              <TriggerRatio>0.5</TriggerRatio>
              <SimSpeedDuration>00:00:20</SimSpeedDuration>
              <SimSpeedCooldown>00:15:00</SimSpeedCooldown>
              <HysteresisEnabled>true</HysteresisEnabled>
              <HysteresisRatio>0.8</HysteresisRatio>
              <Steps>
                <AutoCommandStepEntry>
                  <Command>!ess admin save</Command>
                  <Delay>00:00:00</Delay>
                </AutoCommandStepEntry>
              </Steps>
            </AutoCommandEntry>
            <AutoCommandEntry>
              <Name>Friday save</Name>
              <Trigger>Scheduled</Trigger>
              <Interval>04:00:00</Interval>
              <DayOfWeek>Friday</DayOfWeek>
              <Compare>LessThan</Compare>
              <TriggerCount>0</TriggerCount>
              <TriggerRatio>0</TriggerRatio>
              <SimSpeedDuration>00:00:05</SimSpeedDuration>
              <SimSpeedCooldown>00:00:30</SimSpeedCooldown>
              <HysteresisEnabled>false</HysteresisEnabled>
              <HysteresisRatio>0.7</HysteresisRatio>
              <Steps>
                <AutoCommandStepEntry>
                  <Command>!ess admin save</Command>
                  <Delay>00:00:00</Delay>
                </AutoCommandStepEntry>
              </Steps>
            </AutoCommandEntry>
          </AutoCommands>

          <InfoCommands>
            <InfoCommandEntry>
              <Command>rules</Command>
              <ChatResponse>Be nice</ChatResponse>
              <DialogResponse>The rules, in a dialog</DialogResponse>
              <Url>https://example.invalid/rules</Url>
            </InfoCommandEntry>
          </InfoCommands>

          <BlockPresets>
            <BlockPresetEntry>
              <Name>Reactors off</Name>
              <Action>TurnOff</Action>
              <Items>
                <BlockPresetItemEntry>
                  <Selector>Subtype</Selector>
                  <Value>LargeBlockLargeGenerator</Value>
                  <Delay>00:00:01</Delay>
                </BlockPresetItemEntry>
              </Items>
              <Conditions>
                <BlockPresetConditionEntry>
                  <Condition>HasGridType</Condition>
                  <Parameter>ship</Parameter>
                </BlockPresetConditionEntry>
              </Conditions>
            </BlockPresetEntry>
          </BlockPresets>

          <CleanupPresets>
            <CleanupPresetEntry>
              <Name>Debris</Name>
              <Action>DeleteFloatingObjects</Action>
              <ApplyToAll>false</ApplyToAll>
              <Targets>
                <CleanupTargetEntry>
                  <Condition>HasTypeFast</Condition>
                  <Parameter>Reactor</Parameter>
                  <Delay>00:00:02</Delay>
                </CleanupTargetEntry>
              </Targets>
              <Conditions>
                <CleanupConditionEntry>
                  <Condition>PcuLessThan</Condition>
                  <Parameter>100</Parameter>
                </CleanupConditionEntry>
              </Conditions>
            </CleanupPresetEntry>
          </CleanupPresets>

          <DiscordLoggingEnabled>true</DiscordLoggingEnabled>

          <DiscordLogHandlers>
            <DiscordHandlerEntry>
              <Name>Errors</Name>
              <Enabled>true</Enabled>
              <WebhookUrl>https://discord.invalid/api/webhooks/1/the-secret</WebhookUrl>
              <MinLevel>Warn</MinLevel>
              <MaxLevel>Error</MaxLevel>
              <LoggerNames>Torch,Essentials*</LoggerNames>
              <IgnoredLoggerNames />
              <RolePings>111,222</RolePings>
              <UserPings />
              <OnlyWhenServerOnline>true</OnlyWhenServerOnline>
            </DiscordHandlerEntry>
          </DiscordLogHandlers>

          <SuitRefillEnabled>true</SuitRefillEnabled>
          <SuitRefillFood>false</SuitRefillFood>
        </MagnetarConfig>
        """;

    private readonly List<string> tempFiles = new List<string>();

    public void Dispose()
    {
        CommandPermissions.ConfigProvider = CommandPermissions.PortsConfig;
        foreach (string path in tempFiles)
        {
            if (File.Exists(path))
                File.Delete(path);
        }
    }

    private PluginConfig Import(string xml, out ConfigImporter.ImportReport report)
    {
        string path = Path.Combine(Path.GetTempPath(), "sens-import-" + Guid.NewGuid().ToString("N") + ".cfg");
        TestFiles.WriteAllTextAtomically(path, xml);
        tempFiles.Add(path);

        PluginConfig config = new PluginConfig();
        report = ConfigImporter.ImportInto(path, config, new TestLogger());
        return config;
    }

    // ----- the Magnetar build's file ---------------------------------------------------------

    [Fact]
    public void A_magnetar_file_is_recognised_and_its_options_are_imported()
    {
        PluginConfig config = Import(MagnetarFile, out ConfigImporter.ImportReport report);

        Assert.False(report.HasErrors);
        Assert.Contains(report.Imported, line => line.StartsWith("Source: Sens Essentials for Magnetar", StringComparison.Ordinal));
        Assert.True(config.StopShipsOnStart);
        Assert.Equal("Welcome %player%", config.Motd);
        Assert.Equal("https://example.invalid/welcome", config.MotdUrl);
        Assert.True(config.NewUserMotdUrl);
        Assert.True(config.DiscordLoggingEnabled);
        Assert.True(config.SuitRefillEnabled);
        Assert.False(config.SuitRefillFood);
        Assert.True(config.SuitRefillOxygen);

        // The only thing a Magnetar file loses is the webhook of its Discord handler.
        string skipped = Assert.Single(report.Skipped);
        Assert.Contains("webhook", skipped, StringComparison.Ordinal);
    }

    [Fact]
    public void A_magnetar_file_keeps_the_sens_default_of_an_option_it_leaves_out()
    {
        PluginConfig config = Import(MagnetarFile, out ConfigImporter.ImportReport report);

        Assert.Equal(1, config.BackpackLimit);
        Assert.Contains(report.Imported, line => line.StartsWith("BackpackLimit = 1", StringComparison.Ordinal));
    }

    [Fact]
    public void A_magnetar_file_with_a_backpack_limit_keeps_it()
    {
        PluginConfig config = Import(
            "<MagnetarConfig><BackpackLimit>6</BackpackLimit></MagnetarConfig>",
            out ConfigImporter.ImportReport report
        );

        Assert.Equal(6, config.BackpackLimit);
        Assert.DoesNotContain(report.Imported, line => line.StartsWith("BackpackLimit = 1", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("1200", 1200)]
    [InlineData("0", 0)]
    [InlineData("99999", 2500)]
    [InlineData("-5", 0)]
    public void A_magnetar_files_stack_trace_limit_becomes_the_inline_limit(string text, int expected)
    {
        PluginConfig config = Import(
            "<MagnetarConfig><DiscordStackTraceEmbedLimit>" + text + "</DiscordStackTraceEmbedLimit></MagnetarConfig>",
            out ConfigImporter.ImportReport report
        );

        Assert.Equal(expected, config.DiscordStackTraceInlineLimit);
        Assert.Contains(report.Imported, line => line.StartsWith("DiscordStackTraceEmbedLimit -> ", StringComparison.Ordinal));
    }

    [Fact]
    public void A_stack_trace_limit_that_is_not_a_number_is_skipped_and_the_default_stays()
    {
        PluginConfig config = Import(
            "<MagnetarConfig><DiscordStackTraceEmbedLimit>lots</DiscordStackTraceEmbedLimit></MagnetarConfig>",
            out ConfigImporter.ImportReport report
        );

        Assert.Equal(2000, config.DiscordStackTraceInlineLimit);
        Assert.Contains(report.Skipped, line => SharedText.ContainsOrdinal(line, "'lots' is not a number"));
    }

    [Fact]
    public void A_magnetar_files_auto_commands_keep_trigger_interval_day_and_steps()
    {
        PluginConfig config = Import(MagnetarFile, out ConfigImporter.ImportReport report);

        Assert.Equal(3, config.AutoCommands.Count);

        AutoCommand vote = config.AutoCommands.Single(command => command.Name == "Restart vote");
        Assert.Equal(AutoTrigger.Vote, vote.Trigger);
        Assert.Equal("00:01:00", vote.Interval);
        Assert.Equal(600d, vote.TriggerCount);
        Assert.Equal(0.6f, vote.TriggerRatio);
        CommandStep step = Assert.Single(vote.Steps);
        Assert.Equal("!ess admin restart", step.Command);
        Assert.Equal("00:00:10", step.Delay);
        Assert.Equal(StepAction.Command, step.Action);

        AutoCommand slow = config.AutoCommands.Single(command => command.Name == "Slow server");
        Assert.Equal(AutoTrigger.SimSpeed, slow.Trigger);
        Assert.Equal(TriggerCompare.LessThan, slow.Compare);
        Assert.Equal(0.5f, slow.TriggerRatio);
        Assert.Equal(20d, slow.TriggerCount);
        Assert.Equal("00:15:00", slow.Interval);
        Assert.True(slow.HysteresisEnabled);
        Assert.Equal(0.8f, slow.HysteresisRatio);

        AutoCommand friday = config.AutoCommands.Single(command => command.Name == "Friday save");
        Assert.Equal(AutoTrigger.Scheduled, friday.Trigger);
        Assert.Equal(AutoDayOfWeek.Friday, friday.DayOfWeek);
        Assert.Equal("04:00:00", friday.Interval);

        Assert.Contains(report.Imported, line => line.StartsWith("AutoCommands (3", StringComparison.Ordinal));
    }

    [Fact]
    public void The_vote_settings_are_reported_as_they_are_used()
    {
        ConfigImporter.ImportReport report;
        Import(MagnetarFile, out report);

        string line = Assert.Single(
            report.Imported,
            text => text.StartsWith("Vote auto commands (1)", StringComparison.Ordinal)
        );
        Assert.Contains("Interval", line, StringComparison.Ordinal);
        Assert.Contains("TriggerCount", line, StringComparison.Ordinal);
        Assert.Contains("TriggerRatio", line, StringComparison.Ordinal);
    }

    [Fact]
    public void A_vote_ratio_and_count_are_kept_in_range_as_sens_does()
    {
        const string xml = """
            <EssentialsConfig>
              <AutoCommands>
                <AutoCommand>
                  <Name>Vote</Name>
                  <CommandTrigger>Vote</CommandTrigger>
                  <Interval>00:00:30</Interval>
                  <TriggerCount>-5</TriggerCount>
                  <TriggerRatio>2.5</TriggerRatio>
                </AutoCommand>
              </AutoCommands>
            </EssentialsConfig>
            """;

        PluginConfig config = Import(xml, out _);

        AutoCommand vote = Assert.Single(config.AutoCommands);
        Assert.Equal(0d, vote.TriggerCount);
        Assert.Equal(1f, vote.TriggerRatio);
    }

    [Fact]
    public void A_magnetar_files_info_command_keeps_its_url()
    {
        PluginConfig config = Import(MagnetarFile, out _);

        Shared.Config.InfoCommand info = Assert.Single(config.InfoCommands);
        Assert.Equal("!rules", info.Command);
        Assert.Equal("Be nice", info.ChatResponse);
        Assert.Equal("The rules, in a dialog", info.DialogResponse);
        Assert.Equal("https://example.invalid/rules", info.URL);
    }

    [Fact]
    public void A_torch_files_info_command_keeps_its_url_too()
    {
        PluginConfig config = Import(
            "<EssentialsConfig><InfoCommands><InfoCommand><Command>rules</Command><URL>https://example.invalid/torch</URL></InfoCommand></InfoCommands></EssentialsConfig>",
            out _
        );

        Assert.Equal("https://example.invalid/torch", Assert.Single(config.InfoCommands).URL);
    }

    [Fact]
    public void A_magnetar_files_block_presets_are_imported()
    {
        PluginConfig config = Import(MagnetarFile, out ConfigImporter.ImportReport report);

        BlockPreset preset = Assert.Single(config.BlockPresets);
        Assert.Equal("Reactors off", preset.Name);
        Assert.Equal(BlockPresetAction.Off, preset.Action);
        BlockPresetItem item = Assert.Single(preset.Items);
        Assert.Equal(BlockPresetSelector.Subtype, item.Selector);
        Assert.Equal("LargeBlockLargeGenerator", item.Value);
        Assert.Equal("00:00:01", item.Delay);
        PresetCondition condition = Assert.Single(preset.Conditions);
        Assert.Equal("hasgridtype", condition.Condition);
        Assert.Equal("ship", condition.Parameter);
        Assert.Contains(report.Imported, line => line.StartsWith("BlockPresets (1", StringComparison.Ordinal));
    }

    [Fact]
    public void A_magnetar_files_cleanup_presets_are_imported()
    {
        PluginConfig config = Import(MagnetarFile, out _);

        CleanupPreset preset = Assert.Single(config.CleanupPresets);
        Assert.Equal("Debris", preset.Name);
        Assert.Equal(CleanupPresetAction.DeleteFloatingObjects, preset.Action);
        Assert.False(preset.ApplyToAll);
        CleanupTarget target = Assert.Single(preset.Targets);
        Assert.Equal("hastype-fast", target.Condition);
        Assert.Equal("Reactor", target.Parameter);
        Assert.Equal("00:00:02", target.Delay);
        PresetCondition condition = Assert.Single(preset.Conditions);
        Assert.Equal("pculessthan", condition.Condition);
        Assert.Equal("100", condition.Parameter);
    }

    [Fact]
    public void A_magnetar_files_discord_handler_comes_in_switched_off_without_its_webhook()
    {
        PluginConfig config = Import(MagnetarFile, out ConfigImporter.ImportReport report);

        DiscordLogHandlerConfig handler = Assert.Single(config.DiscordLogHandlers);
        Assert.Equal("Errors", handler.Name);
        Assert.False(handler.Enabled);
        Assert.Equal("", handler.ChannelId);
        Assert.Equal(DiscordLogLevel.Warning, handler.MinLevel);
        Assert.Equal(DiscordLogLevel.Error, handler.MaxLevel);
        Assert.Equal("Torch,Essentials*", handler.LoggerNames);
        Assert.Equal("", handler.IgnoredLoggerNames);
        Assert.Equal("111,222", handler.RolePings);
        Assert.Equal("", handler.UserPings);
        Assert.True(handler.OnlyWhenServerOnline);
        Assert.True(handler.IncludeStackTrace);

        Assert.Contains(
            report.Imported,
            line => SharedText.ContainsOrdinal(line, "'Errors'") && SharedText.ContainsOrdinal(line, "channel")
        );
        Assert.Contains(
            report.Skipped,
            line => SharedText.ContainsOrdinal(line, "'Errors'") && SharedText.ContainsOrdinal(line, "webhook")
        );
        Assert.DoesNotContain("the-secret", report.ToText(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_magnetar_file_has_no_permissions_and_leaves_the_switch_off()
    {
        PluginConfig config = Import(MagnetarFile, out ConfigImporter.ImportReport report);

        Assert.False(config.EnableCommandPermissions);
        Assert.Empty(config.PlayerPermissions);
        Assert.Empty(report.Warnings);
    }

    [Fact]
    public void The_names_of_both_builds_are_read_in_one_file()
    {
        const string xml = """
            <MagnetarConfig>
              <AutoCommands>
                <AutoCommandEntry><Name>New</Name><Trigger>OnStart</Trigger></AutoCommandEntry>
                <AutoCommand><Name>Old</Name><CommandTrigger>Timed</CommandTrigger><Interval>00:05:00</Interval></AutoCommand>
              </AutoCommands>
            </MagnetarConfig>
            """;

        PluginConfig config = Import(xml, out _);

        Assert.Equal(AutoTrigger.OnStart, config.AutoCommands.Single(command => command.Name == "New").Trigger);
        Assert.Equal(AutoTrigger.Timed, config.AutoCommands.Single(command => command.Name == "Old").Trigger);
    }

    [Fact]
    public void A_trigger_that_is_not_a_trigger_is_disabled_rather_than_a_number_of_the_enum()
    {
        const string xml = "<EssentialsConfig><AutoCommands><AutoCommand><Name>X</Name><CommandTrigger>99</CommandTrigger></AutoCommand></AutoCommands></EssentialsConfig>";

        PluginConfig config = Import(xml, out _);

        Assert.Equal(AutoTrigger.Disabled, Assert.Single(config.AutoCommands).Trigger);
    }

    [Fact]
    public void A_file_with_a_doctype_is_refused()
    {
        const string xml = """
            <?xml version="1.0"?>
            <!DOCTYPE EssentialsConfig [<!ENTITY x "boom">]>
            <EssentialsConfig><Motd>&x;</Motd></EssentialsConfig>
            """;

        Import(xml, out ConfigImporter.ImportReport report);

        Assert.True(report.HasErrors);
        Assert.Contains(report.Errors, line => line.StartsWith("Could not read the XML", StringComparison.Ordinal));
    }

    // ----- the Discord handlers ----------------------------------------------------------------

    [Fact]
    public void A_torch_files_handlers_import_switched_off_with_their_levels_mapped_by_name()
    {
        const string xml = """
            <EssentialsConfig>
              <DiscordLogHandlers>
                <DiscordLogHandler>
                  <Name>Warnings</Name>
                  <Enabled>true</Enabled>
                  <WebhookUrl>https://discord.invalid/api/webhooks/2/other-secret</WebhookUrl>
                  <MinLevel>Warn</MinLevel>
                  <MaxLevel>Warn</MaxLevel>
                </DiscordLogHandler>
                <DiscordLogHandler>
                  <Name>Everything</Name>
                  <Enabled>false</Enabled>
                  <MinLevel>Trace</MinLevel>
                  <MaxLevel>Fatal</MaxLevel>
                </DiscordLogHandler>
              </DiscordLogHandlers>
            </EssentialsConfig>
            """;

        PluginConfig config = Import(xml, out ConfigImporter.ImportReport report);

        DiscordLogHandlerConfig warnings = config.DiscordLogHandlers.Single(handler => handler.Name == "Warnings");
        Assert.False(warnings.Enabled);
        Assert.Equal("", warnings.ChannelId);
        Assert.Equal(DiscordLogLevel.Warning, warnings.MinLevel);
        Assert.Equal(DiscordLogLevel.Warning, warnings.MaxLevel);

        DiscordLogHandlerConfig everything = config.DiscordLogHandlers.Single(handler => handler.Name == "Everything");
        Assert.False(everything.Enabled);
        Assert.Equal(DiscordLogLevel.Trace, everything.MinLevel);
        Assert.Equal(DiscordLogLevel.Fatal, everything.MaxLevel);

        Assert.Contains(report.Imported, line => SharedText.ContainsOrdinal(line, "'Warnings'") && SharedText.ContainsOrdinal(line, "(it was on)"));
        Assert.Contains(report.Imported, line => SharedText.ContainsOrdinal(line, "'Everything'") && !SharedText.ContainsOrdinal(line, "(it was on)"));
        Assert.DoesNotContain("other-secret", report.ToText(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Trace", DiscordLogLevel.Trace)]
    [InlineData("Debug", DiscordLogLevel.Debug)]
    [InlineData("Info", DiscordLogLevel.Info)]
    [InlineData("Warn", DiscordLogLevel.Warning)]
    [InlineData("warn", DiscordLogLevel.Warning)]
    [InlineData("Warning", DiscordLogLevel.Warning)]
    [InlineData("Error", DiscordLogLevel.Error)]
    [InlineData("Fatal", DiscordLogLevel.Fatal)]
    [InlineData("Critical", DiscordLogLevel.Fatal)]
    [InlineData("3", DiscordLogLevel.Warning)]
    [InlineData(" 5 ", DiscordLogLevel.Fatal)]
    public void A_sens_log_level_maps_by_name_or_number(string text, DiscordLogLevel expected)
    {
        Assert.Equal(expected, ConfigImporter.ParseSensLevel(text, DiscordLogLevel.Debug));
    }

    [Theory]
    [InlineData("")]
    [InlineData("loud")]
    [InlineData("9")]
    [InlineData("-1")]
    public void An_unknown_sens_log_level_gives_the_fallback(string text)
    {
        Assert.Equal(DiscordLogLevel.Info, ConfigImporter.ParseSensLevel(text, DiscordLogLevel.Info));
    }

    // ----- command permission rules -----------------------------------------------------------

    private static string PermissionsFile(string rules, string flag = "", string flagAfter = "") =>
        "<EssentialsConfig>"
        + flag
        + "<PlayerPermissions>"
        + rules
        + "</PlayerPermissions>"
        + flagAfter
        + "</EssentialsConfig>";

    private static string Player(string name, string steamId, params string[] rules) =>
        "<PlayerPermission><PlayerName>"
        + name
        + "</PlayerName><SteamId>"
        + steamId
        + "</SteamId><Rules>"
        + string.Concat(rules)
        + "</Rules></PlayerPermission>";

    private static string Rule(string command, string access) =>
        "<CommandRule><Command>" + command + "</Command><Access>" + access + "</Access></CommandRule>";

    private static bool Has(PluginConfig config, string command, bool allowed) =>
        config.PlayerPermissions.Any(rule =>
            rule.Subject == BobId.ToString(System.Globalization.CultureInfo.InvariantCulture)
            && rule.Command == command
            && rule.Allowed == allowed
            && rule.Scope == PermissionScope.Both
        );

    [Fact]
    public void A_torch_path_is_mapped_to_the_path_of_this_plugin()
    {
        string xml = PermissionsFile(
            Player("Bob", "76561198000000002", Rule("grids setowner", "Deny"), Rule("w", "Deny"), Rule("economy give", "Deny"))
        );

        PluginConfig config = Import(xml, out ConfigImporter.ImportReport report);

        Assert.True(Has(config, "admin setgridowner", false));
        Assert.True(Has(config, "msg", false));
        Assert.True(Has(config, "admin econ give", false));
        Assert.Equal(3, config.PlayerPermissions.Count);
        Assert.Contains(
            report.Imported,
            line => SharedText.ContainsOrdinal(line, "'grids setowner'") && SharedText.ContainsOrdinal(line, "'admin setgridowner'")
        );
        Assert.Contains(report.Imported, line => line.StartsWith("PlayerPermissions (3 rule(s) of 1 player(s); 3", StringComparison.Ordinal));
    }

    [Fact]
    public void An_imported_deny_rule_still_denies_the_command_it_named()
    {
        string xml = PermissionsFile(
            Player("Bob", "76561198000000002", Rule("grids setowner", "Deny")),
            flag: "<EnableCommandPermissions>true</EnableCommandPermissions>"
        );
        PluginConfig config = Import(xml, out _);
        CommandPermissions.ConfigProvider = () => config;
        CommandCaller bob = new CommandCaller(BobId, 7L, "Bob", MyPromoteLevel.Admin);

        Assert.False(CommandPermissions.IsAllowed(bob, "!ess admin setgridowner Ship Alice"));
        Assert.True(CommandPermissions.IsAllowed(bob, "!ess admin kick Alice"));
    }

    [Fact]
    public void A_broad_rule_covers_the_commands_it_covered_and_a_narrow_one_keeps_its_exception()
    {
        string xml = PermissionsFile(
            Player("Bob", "76561198000000002", Rule("admin", "Deny"), Rule("admin stats", "Allow"))
        );

        PluginConfig config = Import(xml, out _);

        Assert.True(Has(config, "admin stats", true));
        Assert.False(Has(config, "admin stats", false));
        Assert.True(Has(config, "admin runauto", false));
        Assert.True(Has(config, "admin listauto", false));
        Assert.True(Has(config, "admin list mute", false));
        // The Sens rule "admin" never covered the Sens commands outside the admin group.
        Assert.DoesNotContain(config.PlayerPermissions, rule => rule.Command == "admin");
        Assert.DoesNotContain(config.PlayerPermissions, rule => rule.Command == "admin kick");
    }

    [Fact]
    public void A_broad_rule_with_a_longer_deny_keeps_its_deny()
    {
        string xml = PermissionsFile(
            Player("Bob", "76561198000000002", Rule("cleanup", "Allow"), Rule("cleanup delete", "Deny"))
        );

        PluginConfig config = Import(xml, out _);

        Assert.True(Has(config, "admin cleanup scan", true));
        Assert.True(Has(config, "admin cleanup delete", false));
        Assert.True(Has(config, "admin cleanup delete floatingobjects", false));
    }

    [Fact]
    public void A_prefix_rule_that_spans_player_and_admin_commands_maps_to_both()
    {
        string xml = PermissionsFile(Player("Bob", "76561198000000002", Rule("economy", "Deny")));

        PluginConfig config = Import(xml, out _);

        Assert.True(Has(config, "econ top", false));
        Assert.True(Has(config, "econ check", false));
        Assert.True(Has(config, "econ pay", false));
        Assert.True(Has(config, "admin econ give", false));
        Assert.True(Has(config, "admin econ reset", false));
    }

    [Fact]
    public void A_rule_with_a_star_after_a_path_never_matched_in_sens_and_imports_as_nothing()
    {
        string xml = PermissionsFile(
            Player("Bob", "76561198000000002", Rule("grids *", "Deny"), Rule("admin *", "Allow"), Rule("*", "Allow"))
        );

        PluginConfig config = Import(xml, out ConfigImporter.ImportReport report);

        Assert.Equal("*", Assert.Single(config.PlayerPermissions).Command);
        Assert.True(Has(config, "*", true));
        Assert.Contains(report.Warnings, line => SharedText.ContainsOrdinal(line, "Allow rule of *"));
        Assert.Contains(
            report.Warnings,
            line => SharedText.ContainsOrdinal(line, "'grids *'") && SharedText.ContainsOrdinal(line, "never matched")
        );
        Assert.Contains(
            report.Warnings,
            line => SharedText.ContainsOrdinal(line, "'admin *'") && SharedText.ContainsOrdinal(line, "never matched")
        );
        Assert.DoesNotContain(report.Skipped, line => SharedText.ContainsOrdinal(line, "'grids *'"));
    }

    [Fact]
    public void A_star_in_the_middle_of_a_path_is_not_a_wildcard_either()
    {
        string xml = PermissionsFile(Player("Bob", "76561198000000002", Rule("admin * kick", "Deny")));

        PluginConfig config = Import(xml, out ConfigImporter.ImportReport report);

        Assert.Empty(config.PlayerPermissions);
        Assert.Contains(report.Warnings, line => SharedText.ContainsOrdinal(line, "'admin * kick'"));
    }

    [Fact]
    public void A_rule_with_no_essentials_command_is_reported_and_not_imported()
    {
        string xml = PermissionsFile(
            Player(
                "Bob",
                "76561198000000002",
                Rule("stop", "Allow"),
                Rule("plugins list", "Deny"),
                Rule("admin leavesharedconfig", "Deny"),
                Rule("grids setowner somebody", "Deny")
            )
        );

        PluginConfig config = Import(xml, out ConfigImporter.ImportReport report);

        Assert.Empty(config.PlayerPermissions);
        Assert.Contains(report.Skipped, line => SharedText.ContainsOrdinal(line, "'stop'"));
        Assert.Contains(report.Skipped, line => SharedText.ContainsOrdinal(line, "'plugins list'"));
        Assert.Contains(report.Skipped, line => SharedText.ContainsOrdinal(line, "leavesharedconfig"));
        Assert.Contains(report.Skipped, line => SharedText.ContainsOrdinal(line, "'grids setowner somebody'"));
    }

    [Fact]
    public void An_entry_without_a_steam_id_and_a_repeated_steam_id_are_not_imported()
    {
        string xml = PermissionsFile(
            Player("Bob", "76561198000000002", Rule("kick", "Deny"))
                + Player("Nameless", "0", Rule("ban", "Deny"))
                + Player("Blank", "", Rule("ban", "Deny"))
                + Player("Bob again", "76561198000000002", Rule("unban", "Deny"))
        );

        PluginConfig config = Import(xml, out ConfigImporter.ImportReport report);

        Assert.True(Has(config, "admin kick", false));
        Assert.Single(config.PlayerPermissions);
        Assert.Contains(report.Skipped, line => SharedText.ContainsOrdinal(line, "'Nameless'") && SharedText.ContainsOrdinal(line, "no Steam ID"));
        Assert.Contains(report.Skipped, line => SharedText.ContainsOrdinal(line, "'Blank'") && SharedText.ContainsOrdinal(line, "no Steam ID"));
        Assert.Contains(report.Skipped, line => SharedText.ContainsOrdinal(line, "'Bob again'") && SharedText.ContainsOrdinal(line, "same Steam ID"));
    }

    [Fact]
    public void A_rule_that_is_neither_allow_nor_deny_is_not_guessed()
    {
        string xml = PermissionsFile(Player("Bob", "76561198000000002", Rule("kick", "Maybe"), Rule("ban", "")));

        PluginConfig config = Import(xml, out ConfigImporter.ImportReport report);

        Assert.Empty(config.PlayerPermissions);
        Assert.Equal(2, report.Skipped.Count(line => SharedText.ContainsOrdinal(line, "neither Allow nor Deny")));
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public void The_enforcement_switch_is_imported_as_it_is_before_the_rules(string value, bool expected)
    {
        string xml = PermissionsFile(
            Player("Bob", "76561198000000002", Rule("kick", "Deny")),
            flag: "<EnableCommandPermissions>" + value + "</EnableCommandPermissions>"
        );

        PluginConfig config = Import(xml, out ConfigImporter.ImportReport report);

        Assert.Equal(expected, config.EnableCommandPermissions);
        Assert.Single(config.PlayerPermissions);
        Assert.Contains(report.Imported, line => line.StartsWith("Command permission enforcement is " + (expected ? "on" : "off"), StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("true", true)]
    [InlineData("false", false)]
    public void The_enforcement_switch_is_imported_as_it_is_after_the_rules(string value, bool expected)
    {
        string xml = PermissionsFile(
            Player("Bob", "76561198000000002", Rule("kick", "Deny")),
            flagAfter: "<EnableCommandPermissions>" + value + "</EnableCommandPermissions>"
        );

        PluginConfig config = Import(xml, out _);

        Assert.Equal(expected, config.EnableCommandPermissions);
    }

    [Fact]
    public void Rules_with_the_switch_off_are_kept_off_and_the_report_says_how_to_turn_them_on()
    {
        string xml = PermissionsFile(
            Player("Bob", "76561198000000002", Rule("kick", "Deny")),
            flag: "<EnableCommandPermissions>false</EnableCommandPermissions>"
        );

        PluginConfig config = Import(xml, out ConfigImporter.ImportReport report);

        Assert.False(config.EnableCommandPermissions);
        Assert.Contains(report.Warnings, line => SharedText.ContainsOrdinal(line, "enforcement is off"));
        Assert.Contains(report.Warnings, line => SharedText.ContainsOrdinal(line, "!ess admin permissions on"));
    }

    [Fact]
    public void A_file_without_the_switch_leaves_it_off_whatever_the_rules()
    {
        string xml = PermissionsFile(Player("Bob", "76561198000000002", Rule("kick", "Deny")));

        PluginConfig config = Import(xml, out _);

        Assert.False(config.EnableCommandPermissions);
    }

    // ----- the table of paths -----------------------------------------------------------------

    [Fact]
    public void Every_mapped_path_is_a_command_of_this_plugin()
    {
        CommandLevelTable own = CommandLevelTable.FromAssembly(typeof(CommandPermissions).Assembly, CommandPermissions.Root);

        foreach ((string oldPath, string newPath) in SensCommandMap.Pairs())
        {
            if (newPath == null)
                continue;

            Assert.True(
                own.Covers(SensCommandMap.Words(newPath)),
                "'" + oldPath + "' maps to '" + newPath + "', which is not a command of this plugin"
            );
        }
    }

    [Theory]
    [InlineData("!grids setowner", new[] { "grids", "setowner" })]
    [InlineData("  admin   stats ", new[] { "admin", "stats" })]
    [InlineData("admin *", new[] { "admin", "*" })]
    [InlineData("*", new[] { "*" })]
    [InlineData("!*", new[] { "*" })]
    [InlineData("* *", new[] { "*", "*" })]
    [InlineData("", new string[0])]
    public void The_words_of_a_rule_drop_the_bang_and_keep_every_star(string command, string[] expected)
    {
        Assert.Equal(expected, SensCommandMap.Words(command));
    }

    // ----- the validator ----------------------------------------------------------------------

    [Fact]
    public void The_validator_warns_about_an_allow_rule_of_star_a_zero_steam_id_and_duplicates()
    {
        PluginConfig config = new PluginConfig
        {
            PlayerPermissions =
            [
                new CommandPermissionRule { Subject = "Bob", Command = "*", Allowed = true, Scope = PermissionScope.Both },
                new CommandPermissionRule { Subject = "0", Command = "kick", Allowed = false, Scope = PermissionScope.Both },
                new CommandPermissionRule { Subject = "Bob", Command = "admin kick", Allowed = true, Scope = PermissionScope.Both },
                new CommandPermissionRule { Subject = "bob", Command = "admin kick", Allowed = true, Scope = PermissionScope.Both },
                new CommandPermissionRule { Subject = "Bob", Command = "admin ban", Allowed = true, Scope = PermissionScope.Both },
                new CommandPermissionRule { Subject = "Bob", Command = "admin ban", Allowed = false, Scope = PermissionScope.Both },
            ],
        };

        List<string> problems = ConfigValidator.Validate(config);

        Assert.Contains(problems, problem => SharedText.ContainsOrdinal(problem, "Allow rule of *"));
        Assert.Contains(problems, problem => SharedText.ContainsOrdinal(problem, "0 is not a Steam ID"));
        Assert.Contains(problems, problem => SharedText.ContainsOrdinal(problem, "'admin kick'") && SharedText.ContainsOrdinal(problem, "more than once"));
        Assert.Contains(problems, problem => SharedText.ContainsOrdinal(problem, "'admin ban'") && SharedText.ContainsOrdinal(problem, "Deny wins"));
    }

    [Fact]
    public void The_validator_is_quiet_about_ordinary_rules()
    {
        PluginConfig config = new PluginConfig
        {
            PlayerPermissions =
            [
                new CommandPermissionRule { Subject = "Bob", Command = "admin kick", Allowed = true, Scope = PermissionScope.Both },
                new CommandPermissionRule { Subject = "Bob", Command = "admin ban", Allowed = false, Scope = PermissionScope.Both },
            ],
        };

        Assert.Empty(ConfigValidator.Validate(config));
    }

    // ----- auto commands: steps, triggers and times -------------------------------------------

    private static string AutoFile(string? trigger, string? interval, params string[] steps) =>
        "<EssentialsConfig><AutoCommands><AutoCommand><Name>Night</Name>"
        + (trigger == null ? "" : "<CommandTrigger>" + trigger + "</CommandTrigger>")
        + (interval == null ? "" : "<Interval>" + interval + "</Interval>")
        + "<Steps>"
        + string.Concat(steps)
        + "</Steps></AutoCommand></AutoCommands></EssentialsConfig>";

    private static string Step(string command, string delay = "00:00:00") =>
        "<CommandStep><Delay>" + delay + "</Delay><Command>" + command + "</Command></CommandStep>";

    [Theory]
    [InlineData("!admin runpreset Night", "!ess admin runpreset Night")]
    [InlineData("admin runcleanup Dead", "!ess admin runcleanup Dead")]
    [InlineData("!admin listrunningauto", "!ess admin listauto")]
    [InlineData("!say Restart  in 5 minutes", "!ess admin say Restart  in 5 minutes")]
    [InlineData("!sutils refillSuit 76561198000000002 30", "!ess admin refillsuit 76561198000000002 30")]
    [InlineData("!economy top", "!ess econ top")]
    [InlineData("!info rules", "!ess info rules")]
    [InlineData("!grids setowner Ship Bob", "!ess admin setgridowner Ship Bob")]
    [InlineData("!cleanup delete floatingobjects", "!ess admin cleanup delete floatingobjects")]
    [InlineData("!blocks off category power", "!ess admin blocks off category power")]
    [InlineData("!blocks off general weapons ownedby nobody", "!ess admin blocks off general weapons ownedby nobody")]
    [InlineData("!blocks on subtype LargeBlockSmallGenerator", "!ess admin blocks on subtype LargeBlockSmallGenerator")]
    public void A_sens_step_line_becomes_the_essentials_command(string line, string expected)
    {
        PluginConfig config = Import(AutoFile("Timed", "00:10:00", Step(line)), out ConfigImporter.ImportReport report);

        Assert.Equal(expected, config.AutoCommands.Single().Steps.Single().Command);
        Assert.Empty(report.Warnings);
        Assert.Contains(
            report.Imported,
            text => SharedText.ContainsOrdinal(text, "'Night' step 1") && SharedText.ContainsOrdinal(text, "became")
        );
    }

    [Theory]
    [InlineData("!ess admin save")]
    [InlineData("ess admin restart now")]
    [InlineData("!ess help")]
    [InlineData("")]
    public void A_step_line_that_already_runs_is_kept_without_a_word(string line)
    {
        PluginConfig config = Import(AutoFile("Timed", "00:10:00", Step(line)), out ConfigImporter.ImportReport report);

        Assert.Equal(line, config.AutoCommands.Single().Steps.Single().Command);
        Assert.Empty(report.Warnings);
        Assert.DoesNotContain(report.Imported, text => SharedText.ContainsOrdinal(text, "became"));
    }

    [Theory]
    [InlineData("!stop", "a step reaches only the !ess commands")]
    [InlineData("!plugins list", "a step reaches only the !ess commands")]
    [InlineData("!admin leavesharedconfig", "shared configs")]
    [InlineData("!blocks off bogus power", "is not a command of Essentials")]
    [InlineData("!blocks off", "is not a command of Essentials")]
    [InlineData("!ess nothing here", "is not a command of Essentials")]
    public void A_step_line_that_cannot_run_is_kept_and_reported_with_its_command_and_step(string line, string reason)
    {
        PluginConfig config = Import(
            AutoFile("Timed", "00:10:00", Step("!ess admin save"), Step(line)),
            out ConfigImporter.ImportReport report
        );

        Assert.Equal(line, config.AutoCommands.Single().Steps[1].Command);
        string warning = Assert.Single(report.Warnings);
        Assert.Contains("'Night' step 2", warning, StringComparison.Ordinal);
        Assert.Contains("will not run", warning, StringComparison.Ordinal);
        Assert.Contains("'" + line + "'", warning, StringComparison.Ordinal);
        Assert.Contains(reason, warning, StringComparison.Ordinal);
    }

    [Fact]
    public void Step_lines_are_mapped_without_a_command_table_when_there_is_none()
    {
        Assert.True(SensCommandMap.TryMapStepLine("!admin runpreset X", null, out string mapped, out string? problem));
        Assert.Equal("!ess admin runpreset X", mapped);
        Assert.Null(problem);

        Assert.False(SensCommandMap.TryMapStepLine("!admin leavesharedconfig", null, out mapped, out problem));
        Assert.Equal("!admin leavesharedconfig", mapped);
        Assert.NotNull(problem);
    }

    [Fact]
    public void A_step_line_is_checked_against_the_command_paths_it_is_given()
    {
        HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "admin", "admin blocks off general" };

        Assert.True(SensCommandMap.TryMapStepLine("!blocks off general power", paths, out string mapped, out _));
        Assert.Equal("!ess admin blocks off general power", mapped);
        Assert.False(SensCommandMap.TryMapStepLine("!blocks off category power", paths, out _, out string? problem));
        Assert.Contains("'!ess admin blocks off category power'", problem, StringComparison.Ordinal);
    }

    [Fact]
    public void A_step_delay_that_is_not_a_time_is_blanked_and_reported()
    {
        PluginConfig config = Import(
            AutoFile("Timed", "00:10:00", Step("!ess admin save", "soon"), Step("!ess admin save", "00:00:05")),
            out ConfigImporter.ImportReport report
        );

        Assert.Equal("", config.AutoCommands.Single().Steps[0].Delay);
        Assert.Equal("00:00:05", config.AutoCommands.Single().Steps[1].Delay);
        string warning = Assert.Single(report.Warnings);
        Assert.Contains("'Night' step 1", warning, StringComparison.Ordinal);
        Assert.Contains("'soon'", warning, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Sometimes")]
    [InlineData("99")]
    public void A_trigger_that_is_not_a_trigger_is_reported(string trigger)
    {
        PluginConfig config = Import(AutoFile(trigger, null, Step("!ess admin save")), out ConfigImporter.ImportReport report);

        Assert.Equal(AutoTrigger.Disabled, config.AutoCommands.Single().Trigger);
        string warning = Assert.Single(report.Warnings);
        Assert.Contains("'Night'", warning, StringComparison.Ordinal);
        Assert.Contains("'" + trigger + "'", warning, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("Disabled")]
    public void A_missing_or_disabled_trigger_needs_no_word(string? trigger)
    {
        PluginConfig config = Import(AutoFile(trigger, null, Step("!ess admin save")), out ConfigImporter.ImportReport report);

        Assert.Equal(AutoTrigger.Disabled, config.AutoCommands.Single().Trigger);
        Assert.Empty(report.Warnings);
    }

    [Theory]
    [InlineData("Timed", "often")]
    [InlineData("Timed", "00:00:00")]
    [InlineData("PlayerCount", "")]
    [InlineData("GridCount", "00:00:00")]
    [InlineData("Scheduled", "25:00:00")]
    public void An_interval_the_trigger_cannot_run_with_is_reported_as_it_was_in_sens(string trigger, string interval)
    {
        PluginConfig config = Import(AutoFile(trigger, interval, Step("!ess admin save")), out ConfigImporter.ImportReport report);

        AutoCommand command = config.AutoCommands.Single();
        Assert.NotNull(AutoCommandRules.IntervalProblem(command));
        string warning = Assert.Single(report.Warnings);
        Assert.Contains("'Night'", warning, StringComparison.Ordinal);
        Assert.Contains("will not run on its own", warning, StringComparison.Ordinal);
    }

    [Fact]
    public void An_unreadable_interval_is_blanked_and_a_readable_one_is_kept()
    {
        Assert.Equal("", Import(AutoFile("Timed", "often", Step("!ess admin save")), out _).AutoCommands.Single().Interval);
        Assert.Equal("00:10:00", Import(AutoFile("Timed", " 00:10:00 ", Step("!ess admin save")), out _).AutoCommands.Single().Interval);
    }

    [Theory]
    [InlineData("often", true)]
    [InlineData("", false)]
    public void A_scheduled_time_that_is_not_a_time_was_midnight_in_sens(string interval, bool warned)
    {
        PluginConfig config = Import(AutoFile("Scheduled", interval, Step("!ess admin save")), out ConfigImporter.ImportReport report);

        AutoCommand command = config.AutoCommands.Single();
        Assert.Equal("00:00:00", command.Interval);
        Assert.Null(AutoCommandRules.IntervalProblem(command));
        Assert.Equal(warned ? 1 : 0, report.Warnings.Count);
    }

    [Theory]
    [InlineData("00:00:00", true)]
    [InlineData("often", true)]
    [InlineData("", false)]
    [InlineData("00:02:00", false)]
    public void A_vote_length_that_cannot_be_used_falls_back_to_the_vote_length_setting(string interval, bool warned)
    {
        PluginConfig config = Import(AutoFile("Vote", interval, Step("!ess admin save")), out ConfigImporter.ImportReport report);

        AutoCommand command = config.AutoCommands.Single();
        Assert.Equal(interval == "00:02:00" ? interval : "", command.Interval);
        Assert.Null(AutoCommandRules.IntervalProblem(command));
        Assert.Equal(warned ? 1 : 0, report.Warnings.Count);
    }

    [Fact]
    public void An_imported_config_with_a_bad_interval_or_delay_passes_the_validator_where_it_can_run()
    {
        PluginConfig config = Import(
            AutoFile("Scheduled", "often", Step("!ess admin save", "soon")),
            out _
        );

        Assert.DoesNotContain(ConfigValidator.Validate(config), problem => SharedText.ContainsOrdinal(problem, "not a time"));
    }

    // ----- Senxs Utilities ----------------------------------------------------------------------

    [Fact]
    public void A_senxs_file_without_the_admin_tools_switch_leaves_suit_refill_off_as_sens_does()
    {
        PluginConfig config = Import(
            "<S_Config><MasterSwitch>true</MasterSwitch><Log2Discord>true</Log2Discord></S_Config>",
            out _
        );

        Assert.False(config.SuitRefillEnabled);
        Assert.False(config.SuitRefillAdmins);
    }

    [Fact]
    public void A_senxs_file_with_the_admin_tools_switch_on_turns_suit_refill_on_for_admins()
    {
        PluginConfig config = Import(
            "<S_Config><MasterSwitch>true</MasterSwitch><AdminToolsEnable>true</AdminToolsEnable></S_Config>",
            out _
        );

        Assert.True(config.SuitRefillEnabled);
        Assert.True(config.SuitRefillAdmins);
    }

    // ----- info commands ------------------------------------------------------------------------

    private static string InfoFile(params string[] commands) =>
        "<EssentialsConfig><InfoCommands>"
        + string.Concat(commands.Select(command => "<InfoCommand>" + command + "</InfoCommand>"))
        + "</InfoCommands></EssentialsConfig>";

    private static string Info(string command, string chat = "Be nice") =>
        "<Command>" + command + "</Command><ChatResponse>" + chat + "</ChatResponse>";

    [Theory]
    [InlineData("rules", "!rules")]
    [InlineData("!rules", "!rules")]
    [InlineData("  !Rules  ", "!Rules")]
    [InlineData("discord-1_a", "!discord-1_a")]
    public void An_info_command_that_can_answer_is_normalised_and_needs_no_word(string command, string expected)
    {
        PluginConfig config = Import(InfoFile(Info(command)), out ConfigImporter.ImportReport report);

        Assert.Equal(expected, Assert.Single(config.InfoCommands).Command);
        Assert.Empty(report.Warnings);
    }

    [Theory]
    [InlineData("server rules", "spaces")]
    [InlineData("rules?", "letters, digits")]
    [InlineData("rules!", "letters, digits")]
    [InlineData("help", "'help' is a command of Essentials itself")]
    [InlineData("!stone", "'stone' is a command of Essentials itself")]
    [InlineData("ess", "'ess' is a command of Essentials itself")]
    [InlineData("", "it has no name")]
    [InlineData("!", "it has no name")]
    public void An_info_command_that_can_never_answer_is_reported_with_the_reason(string command, string reason)
    {
        PluginConfig config = Import(InfoFile(Info(command)), out ConfigImporter.ImportReport report);

        Assert.Equal(command.Trim(), Assert.Single(config.InfoCommands).Command);
        string warning = Assert.Single(report.Warnings);
        Assert.StartsWith("Info command '" + command.Trim() + "'", warning, StringComparison.Ordinal);
        Assert.Contains("will not answer", warning, StringComparison.Ordinal);
        Assert.Contains(reason, warning, StringComparison.Ordinal);
    }

    [Fact]
    public void An_info_command_without_a_response_is_reported()
    {
        PluginConfig config = Import(InfoFile("<Command>blank</Command>"), out ConfigImporter.ImportReport report);

        Assert.Equal("!blank", Assert.Single(config.InfoCommands).Command);
        string warning = Assert.Single(report.Warnings);
        Assert.Contains("'blank'", warning, StringComparison.Ordinal);
        Assert.Contains("no chat, dialog or URL response", warning, StringComparison.Ordinal);
    }

    [Fact]
    public void An_info_command_with_a_name_that_is_already_taken_is_reported()
    {
        PluginConfig config = Import(InfoFile(Info("rules"), Info("!RULES", "Again")), out ConfigImporter.ImportReport report);

        Assert.Equal(2, config.InfoCommands.Count);
        string warning = Assert.Single(report.Warnings);
        Assert.Contains("'!RULES'", warning, StringComparison.Ordinal);
        Assert.Contains("already has this name", warning, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_info_command_that_can_answer_is_found_by_the_chat_rules_after_the_import()
    {
        PluginConfig config = Import(InfoFile(Info("  Rules "), Info("!discord")), out _);

        Assert.True(ServerPlugin.InfoCommandRules.TryFind(config.InfoCommands, "rules", out _));
        Assert.True(ServerPlugin.InfoCommandRules.TryFind(config.InfoCommands, "DISCORD", out _));
    }

    // ----- Discord handlers and presets ---------------------------------------------------------

    [Fact]
    public void A_log_level_that_is_not_a_level_is_reported_and_the_default_is_used()
    {
        const string xml = """
            <EssentialsConfig><DiscordLogHandlers><DiscordLogHandler>
              <Name>Odd</Name><MinLevel>loud</MinLevel><MaxLevel>Critical</MaxLevel>
            </DiscordLogHandler></DiscordLogHandlers></EssentialsConfig>
            """;

        PluginConfig config = Import(xml, out ConfigImporter.ImportReport report);

        DiscordLogHandlerConfig handler = Assert.Single(config.DiscordLogHandlers);
        Assert.Equal(DiscordLogLevel.Warning, handler.MinLevel);
        Assert.Equal(DiscordLogLevel.Fatal, handler.MaxLevel);
        string warning = Assert.Single(report.Warnings);
        Assert.Contains("MinLevel 'loud'", warning, StringComparison.Ordinal);
    }

    [Fact]
    public void A_preset_delay_that_is_not_a_time_is_blanked_and_reported()
    {
        const string xml = """
            <EssentialsConfig>
              <BlockLists><BlockList><Name>Off</Name><Action>TurnOff</Action>
                <Items><BlockListItem><Selector>Type</Selector><Value>Reactor</Value><Delay>soon</Delay></BlockListItem></Items>
              </BlockList></BlockLists>
              <CleanupPresets><CleanupPreset><Name>Dead</Name><Action>Delete</Action>
                <Targets><CleanupTarget><Condition>HasPower</Condition><Delay>later</Delay></CleanupTarget></Targets>
              </CleanupPreset></CleanupPresets>
            </EssentialsConfig>
            """;

        PluginConfig config = Import(xml, out ConfigImporter.ImportReport report);

        Assert.Equal("", Assert.Single(Assert.Single(config.BlockPresets).Items).Delay);
        Assert.Equal("", Assert.Single(Assert.Single(config.CleanupPresets).Targets).Delay);
        Assert.Contains(report.Warnings, line => SharedText.ContainsOrdinal(line, "Block preset 'Off'") && SharedText.ContainsOrdinal(line, "'soon'"));
        Assert.Contains(report.Warnings, line => SharedText.ContainsOrdinal(line, "Cleanup preset 'Dead'") && SharedText.ContainsOrdinal(line, "'later'"));
    }

    [Theory]
    [InlineData("Name", "name")]
    [InlineData("BlocksLessThan", "blockslessthan")]
    [InlineData("HasTypeFast", "hastype-fast")]
    [InlineData("NoTypeFast", "notype-fast")]
    [InlineData("HasSubtypeFast", "hassubtype-fast")]
    [InlineData("NoSubtypeFast", "nosubtype-fast")]
    [InlineData("PoweredGridDistanceGreaterThan", "poweredgriddistancegreaterthan")]
    [InlineData("HasPilot", "haspilot")]
    public void A_sens_condition_name_becomes_the_token_of_the_cleanup_command(string sens, string expected)
    {
        string xml =
            "<EssentialsConfig><CleanupPresets><CleanupPreset><Name>P</Name><Action>Delete</Action>"
            + "<Conditions><CleanupCondition><Condition>" + sens + "</Condition><Parameter>x</Parameter></CleanupCondition></Conditions>"
            + "</CleanupPreset></CleanupPresets></EssentialsConfig>";

        PluginConfig config = Import(xml, out _);

        Assert.Equal(expected, Assert.Single(Assert.Single(config.CleanupPresets).Conditions).Condition);
    }
}
