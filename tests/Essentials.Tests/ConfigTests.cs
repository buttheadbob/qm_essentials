using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ServerPlugin.Features.Administration;
using Shared.Config;
using Shared.Logging;
using Shared.Tools;
using Xunit;

namespace Essentials.Tests;

public class ConfigValidationTests
{
    [Fact]
    public void Duplicate_auto_command_names_are_reported()
    {
        PluginConfig config = new PluginConfig
        {
            AutoCommands =
            [
                Command("Morning"),
                Command("morning"),
            ],
        };

        Assert.Contains(
            ConfigValidator.Validate(config),
            problem => SharedText.ContainsOrdinal(problem, "used more than once")
        );
    }

    [Fact]
    public void Auto_command_without_steps_is_reported()
    {
        PluginConfig config = new PluginConfig
        {
            AutoCommands = [new AutoCommand { Name = "Empty", Steps = [] }],
        };

        Assert.Contains(ConfigValidator.Validate(config), problem => SharedText.ContainsOrdinal(problem, "no steps"));
    }

    [Fact]
    public void RunAuto_target_must_exist()
    {
        PluginConfig config = new PluginConfig
        {
            AutoCommands =
            [
                new AutoCommand
                {
                    Name = "First",
                    Steps =
                    [
                        new CommandStep { Action = StepAction.RunAuto, Command = "Missing" },
                    ],
                },
            ],
        };

        Assert.Contains(ConfigValidator.Validate(config), problem => SharedText.ContainsOrdinal(problem, "Missing"));
    }

    [Fact]
    public void Enabled_discord_handler_needs_a_channel()
    {
        PluginConfig config = new PluginConfig
        {
            DiscordLogHandlers =
            [
                new DiscordLogHandlerConfig
                {
                    Name = "Logs",
                    Enabled = true,
                    MinLevel = DiscordLogLevel.Warning,
                    MaxLevel = DiscordLogLevel.Fatal,
                },
            ],
        };

        Assert.Contains(
            ConfigValidator.Validate(config),
            problem => SharedText.ContainsOrdinal(problem, "channel ID is required")
        );
    }

    [Fact]
    public void Duplicate_auto_command_ids_are_reported()
    {
        PluginConfig config = new PluginConfig
        {
            AutoCommands =
            [
                new AutoCommand { Id = "same", Name = "One", Steps = [new CommandStep()] },
                new AutoCommand { Id = "same", Name = "Two", Steps = [new CommandStep()] },
            ],
        };

        Assert.Contains(
            ConfigValidator.Validate(config),
            problem => SharedText.ContainsOrdinal(problem, "id is used more than once")
        );
    }

    [Fact]
    public void Negative_home_cooldown_is_reported()
    {
        PluginConfig config = new PluginConfig { HomeCooldownSeconds = -1 };
        Assert.Contains(
            ConfigValidator.Validate(config),
            problem => SharedText.ContainsOrdinal(problem, "cooldown cannot be negative")
        );
    }

    private static AutoCommand Command(string name) =>
        new AutoCommand
        {
            Name = name,
            Steps = [new CommandStep { Action = StepAction.None }],
        };
}

public class ConfigImportTests
{
    [Fact]
    public void Sens_essentials_file_maps_known_options_and_reports_unknown_ones()
    {
        string path = Path.Combine(Path.GetTempPath(), "essentials-import-" + Guid.NewGuid() + ".cfg");
        TestFiles.WriteAllTextAtomically(path, string.Join("\n", SensEssentialsFileLines));

        try
        {
            ConfigImporter.ImportReport report = ConfigImporter.Check(path, new NullLogger());

            Assert.False(report.HasErrors);
            Assert.Contains(report.Imported, line => line.StartsWith("Motd", StringComparison.Ordinal));
            Assert.Contains(report.Imported, line => line.StartsWith("StopShipsOnStart", StringComparison.Ordinal));
            Assert.Contains(report.Imported, line => line.StartsWith("BackpackLimit", StringComparison.Ordinal));
            Assert.Contains(report.Imported, line => line.StartsWith("AutoCommands (1", StringComparison.Ordinal));
            Assert.Contains(report.Imported, line => line.StartsWith("InfoCommands (1", StringComparison.Ordinal));
            Assert.Contains(report.Imported, line => line.StartsWith("PlayerPermissions (1", StringComparison.Ordinal));
            Assert.Contains(report.Skipped, line => SharedText.ContainsOrdinal(line, "UnknownOption"));
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Sens_essentials_presets_map_to_the_new_model()
    {
        string path = Path.Combine(Path.GetTempPath(), "essentials-presets-" + Guid.NewGuid() + ".cfg");
        TestFiles.WriteAllTextAtomically(path, string.Join("\n", SensPresetsFileLines));

        try
        {
            ConfigImporter.ImportReport report = ConfigImporter.Check(path, new NullLogger());
            Assert.False(report.HasErrors);
            Assert.Contains(report.Imported, line => line.StartsWith("BlockLists (1", StringComparison.Ordinal));
            Assert.Contains(report.Imported, line => line.StartsWith("CleanupPresets (1", StringComparison.Ordinal));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static readonly string[] SensEssentialsFileLines =
    [
        "<EssentialsConfig>",
        "  <Motd>Hello</Motd>",
        "  <StopShipsOnStart>true</StopShipsOnStart>",
        "  <BackpackLimit>7</BackpackLimit>",
        "  <UnknownOption>1</UnknownOption>",
        "  <AutoCommands>",
        "    <AutoCommand>",
        "      <Name>Morning</Name>",
        "      <CommandTrigger>Timed</CommandTrigger>",
        "      <Interval>00:10:00</Interval>",
        "      <Steps>",
        "        <CommandStep>",
        "          <Delay>00:00:01</Delay>",
        "          <Command>!ess admin save</Command>",
        "        </CommandStep>",
        "      </Steps>",
        "    </AutoCommand>",
        "  </AutoCommands>",
        "  <InfoCommands>",
        "    <InfoCommand>",
        "      <Command>rules</Command>",
        "      <ChatResponse>Be nice</ChatResponse>",
        "    </InfoCommand>",
        "  </InfoCommands>",
        "  <PlayerPermissions>",
        "    <PlayerPermission>",
        "      <PlayerName>Bob</PlayerName>",
        "      <SteamId>12</SteamId>",
        "      <Rules>",
        "        <CommandRule>",
        "          <Command>admin *</Command>",
        "          <Access>Deny</Access>",
        "        </CommandRule>",
        "      </Rules>",
        "    </PlayerPermission>",
        "  </PlayerPermissions>",
        "</EssentialsConfig>",
    ];

    private static readonly string[] SensPresetsFileLines =
    [
        "<EssentialsConfig>",
        "  <BlockLists>",
        "    <BlockList>",
        "      <Name>Reactors</Name>",
        "      <Action>TurnOff</Action>",
        "      <Items>",
        "        <BlockListItem>",
        "          <Selector>Type</Selector>",
        "          <Value>Reactor</Value>",
        "          <Delay>00:00:01</Delay>",
        "        </BlockListItem>",
        "      </Items>",
        "      <Conditions>",
        "        <BlockListCondition>",
        "          <Condition>HasGridType</Condition>",
        "          <Parameter>ship</Parameter>",
        "        </BlockListCondition>",
        "      </Conditions>",
        "    </BlockList>",
        "  </BlockLists>",
        "  <CleanupPresets>",
        "    <CleanupPreset>",
        "      <Name>Loose objects</Name>",
        "      <Action>DeleteFloatingObjects</Action>",
        "      <ApplyToAll>false</ApplyToAll>",
        "    </CleanupPreset>",
        "  </CleanupPresets>",
        "</EssentialsConfig>",
    ];

    private static readonly string[] SenxsConfigLines =
    [
        """<S_Config xmlns:xsi="http://www.w3.org/2001/XMLSchema-instance">""",
        "  <MasterSwitch>true</MasterSwitch>",
        "  <Log2Discord>true</Log2Discord>",
        "  <Log2DiscordRateLimitPerSecond>3</Log2DiscordRateLimitPerSecond>",
        "  <Log2DiscordStackTraceEmbedLimit>4500</Log2DiscordStackTraceEmbedLimit>",
        "  <AdminToolsEnable>true</AdminToolsEnable>",
        "  <AdminRefillOxygen>true</AdminRefillOxygen>",
        "  <AdminRefillHydrogen>false</AdminRefillHydrogen>",
        "  <IsLobby>true</IsLobby>",
        "  <LogHandlers>",
        "    <LogHandler>",
        "      <Name>Errors</Name>",
        "      <MinLogLevel>4</MinLogLevel>",
        "      <MaxLogLevel>9</MaxLogLevel>",
        "      <DiscordWebHook>https://discord.invalid/api/webhooks/1/x</DiscordWebHook>",
        "      <LogNames><string>Torch</string><string>Essentials*</string></LogNames>",
        "      <LogNames_Ignore><string>Noisy</string></LogNames_Ignore>",
        "      <RolesToPing><unsignedLong>111</unsignedLong><unsignedLong>222</unsignedLong></RolesToPing>",
        "      <MembersToPing />",
        "      <OnlyWhenServerOnline>true</OnlyWhenServerOnline>",
        "    </LogHandler>",
        "    <LogHandler>",
        "      <Name>Existing</Name>",
        "    </LogHandler>",
        "  </LogHandlers>",
        "</S_Config>",
    ];

    private static readonly string SenxsConfig = string.Join("\n", SenxsConfigLines);

    private static PluginConfig ImportSenxs(PluginConfig target, string xml, out ConfigImporter.ImportReport report)
    {
        string path = Path.Combine(Path.GetTempPath(), "senxs-import-" + Guid.NewGuid() + ".cfg");
        TestFiles.WriteAllTextAtomically(path, xml);
        try
        {
            report = ConfigImporter.ImportInto(path, target, new NullLogger());
            return target;
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Senxs_utilities_maps_the_discord_handlers_and_suit_refill()
    {
        PluginConfig config = ImportSenxs(new PluginConfig(), SenxsConfig, out ConfigImporter.ImportReport report);

        Assert.False(report.HasErrors);
        Assert.True(config.DiscordLoggingEnabled);
        Assert.True(config.SuitRefillEnabled);
        Assert.True(config.SuitRefillEveryone);
        Assert.False(config.SuitRefillHydrogen);
        Assert.True(config.SuitRefillOxygen);

        DiscordLogHandlerConfig handler = config.DiscordLogHandlers.Single(h => h.Name == "Errors");
        Assert.False(handler.Enabled);
        Assert.Equal("", handler.ChannelId);
        Assert.Equal(DiscordLogLevel.Error, handler.MinLevel);
        Assert.Equal(DiscordLogLevel.Fatal, handler.MaxLevel);
        Assert.Equal("Torch,Essentials*", handler.LoggerNames);
        Assert.Equal("Noisy", handler.IgnoredLoggerNames);
        Assert.Equal("111,222", handler.RolePings);
        Assert.Equal("", handler.UserPings);
        Assert.True(handler.OnlyWhenServerOnline);
        Assert.Contains(report.Skipped, line => SharedText.ContainsOrdinal(line, "webhook"));
    }

    [Fact]
    public void Senxs_utilities_keeps_the_rest_of_the_current_config()
    {
        PluginConfig current = new PluginConfig
        {
            Motd = "Welcome",
            BackpackLimit = 9,
            DiscordLogHandlers = new List<DiscordLogHandlerConfig>
            {
                new DiscordLogHandlerConfig { Name = "existing", ChannelId = "123", Enabled = true },
            },
        };

        PluginConfig config = ImportSenxs(current, SenxsConfig, out ConfigImporter.ImportReport report);

        Assert.Equal("Welcome", config.Motd);
        Assert.Equal(9, config.BackpackLimit);
        Assert.Equal(2, config.DiscordLogHandlers.Count);
        Assert.True(config.DiscordLogHandlers[0].Enabled);
        Assert.Equal("123", config.DiscordLogHandlers[0].ChannelId);
        Assert.Contains(
            report.Skipped,
            line => SharedText.ContainsOrdinal(line, "'Existing'") && SharedText.ContainsOrdinal(line, "already exists")
        );
    }

    [Fact]
    public void Senxs_master_switch_off_turns_the_features_off()
    {
        string xml = SenxsConfig.Replace("<MasterSwitch>true", "<MasterSwitch>false");

        PluginConfig config = ImportSenxs(new PluginConfig(), xml, out _);

        Assert.False(config.DiscordLoggingEnabled);
        Assert.False(config.SuitRefillEnabled);
    }

    private sealed class NullLogger : IPluginLogger
    {
        public bool IsTraceEnabled => false;
        public bool IsDebugEnabled => false;
        public bool IsInfoEnabled => false;
        public bool IsWarningEnabled => false;
        public bool IsErrorEnabled => false;
        public bool IsCriticalEnabled => false;

        public void Trace(Exception ex, string message, params object[] data) { }
        public void Debug(Exception ex, string message, params object[] data) { }
        public void Info(Exception ex, string message, params object[] data) { }
        public void Warning(Exception ex, string message, params object[] data) { }
        public void Error(Exception ex, string message, params object[] data) { }
        public void Critical(Exception ex, string message, params object[] data) { }
        public void Trace(string message, params object[] data) { }
        public void Debug(string message, params object[] data) { }
        public void Info(string message, params object[] data) { }
        public void Warning(string message, params object[] data) { }
        public void Error(string message, params object[] data) { }
        public void Critical(string message, params object[] data) { }
    }
}
