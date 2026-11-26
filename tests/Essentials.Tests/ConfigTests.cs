using System;
using System.Collections.Generic;
using System.IO;
using ServerPlugin.Features.Administration;
using Shared.Config;
using Shared.Logging;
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

        Assert.Contains(ConfigValidator.Validate(config), problem => problem.Contains("used more than once"));
    }

    [Fact]
    public void Auto_command_without_steps_is_reported()
    {
        PluginConfig config = new PluginConfig
        {
            AutoCommands = [new AutoCommand { Name = "Empty", Steps = [] }],
        };

        Assert.Contains(ConfigValidator.Validate(config), problem => problem.Contains("no steps"));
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

        Assert.Contains(ConfigValidator.Validate(config), problem => problem.Contains("Missing"));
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
            problem => problem.Contains("channel ID is required")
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
            problem => problem.Contains("id is used more than once")
        );
    }

    [Fact]
    public void Negative_home_cooldown_is_reported()
    {
        PluginConfig config = new PluginConfig { HomeCooldownSeconds = -1 };
        Assert.Contains(
            ConfigValidator.Validate(config),
            problem => problem.Contains("cooldown cannot be negative")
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
        File.WriteAllText(
            path,
            """
            <EssentialsConfig>
              <Motd>Hello</Motd>
              <StopShipsOnStart>true</StopShipsOnStart>
              <BackpackLimit>7</BackpackLimit>
              <UnknownOption>1</UnknownOption>
              <AutoCommands>
                <AutoCommand>
                  <Name>Morning</Name>
                  <CommandTrigger>Timed</CommandTrigger>
                  <Interval>00:10:00</Interval>
                  <Steps>
                    <CommandStep>
                      <Delay>00:00:01</Delay>
                      <Command>!ess admin save</Command>
                    </CommandStep>
                  </Steps>
                </AutoCommand>
              </AutoCommands>
              <InfoCommands>
                <InfoCommand>
                  <Command>rules</Command>
                  <ChatResponse>Be nice</ChatResponse>
                </InfoCommand>
              </InfoCommands>
              <PlayerPermissions>
                <PlayerPermission>
                  <PlayerName>Bob</PlayerName>
                  <SteamId>12</SteamId>
                  <Rules>
                    <CommandRule>
                      <Command>admin *</Command>
                      <Access>Deny</Access>
                    </CommandRule>
                  </Rules>
                </PlayerPermission>
              </PlayerPermissions>
            </EssentialsConfig>
            """
        );

        try
        {
            ConfigImporter.ImportReport report = ConfigImporter.Check(path, new NullLogger());

            Assert.False(report.HasErrors);
            Assert.Contains(report.Imported, line => line.StartsWith("Motd"));
            Assert.Contains(report.Imported, line => line.StartsWith("StopShipsOnStart"));
            Assert.Contains(report.Imported, line => line.StartsWith("BackpackLimit"));
            Assert.Contains(report.Imported, line => line.StartsWith("AutoCommands (1"));
            Assert.Contains(report.Imported, line => line.StartsWith("InfoCommands (1"));
            Assert.Contains(report.Imported, line => line.StartsWith("PlayerPermissions (1"));
            Assert.Contains(report.Skipped, line => line.Contains("UnknownOption"));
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
        File.WriteAllText(
            path,
            """
            <EssentialsConfig>
              <BlockLists>
                <BlockList>
                  <Name>Reactors</Name>
                  <Action>TurnOff</Action>
                  <Items>
                    <BlockListItem>
                      <Selector>Type</Selector>
                      <Value>Reactor</Value>
                      <Delay>00:00:01</Delay>
                    </BlockListItem>
                  </Items>
                  <Conditions>
                    <BlockListCondition>
                      <Condition>HasGridType</Condition>
                      <Parameter>ship</Parameter>
                    </BlockListCondition>
                  </Conditions>
                </BlockList>
              </BlockLists>
              <CleanupPresets>
                <CleanupPreset>
                  <Name>Loose objects</Name>
                  <Action>DeleteFloatingObjects</Action>
                  <ApplyToAll>false</ApplyToAll>
                </CleanupPreset>
              </CleanupPresets>
            </EssentialsConfig>
            """
        );

        try
        {
            ConfigImporter.ImportReport report = ConfigImporter.Check(path, new NullLogger());
            Assert.False(report.HasErrors);
            Assert.Contains(report.Imported, line => line.StartsWith("BlockLists (1"));
            Assert.Contains(report.Imported, line => line.StartsWith("CleanupPresets (1"));
        }
        finally
        {
            File.Delete(path);
        }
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
