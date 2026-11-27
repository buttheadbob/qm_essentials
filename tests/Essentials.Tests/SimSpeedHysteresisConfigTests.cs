using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Serialization;
using ServerPlugin.Features.Administration;
using ServerPlugin.Features.Automation;
using Shared.Config;
using Shared.Logging;
using Shared.Tools;
using Xunit;

namespace Essentials.Tests;

/// <summary>Sim speed hysteresis in the config: validation, the Sens Essentials import and the saved XML.</summary>
public class SimSpeedHysteresisConfigTests
{
    // ----- Validation -------------------------------------------------------

    private static AutoCommand SimCommand(float recovery, AutoTrigger trigger = AutoTrigger.SimSpeed) =>
        new AutoCommand
        {
            Name = "Lag",
            Trigger = trigger,
            Compare = TriggerCompare.LessThan,
            TriggerRatio = 0.4f,
            HysteresisEnabled = true,
            HysteresisRatio = recovery,
            Steps = [new CommandStep { Action = StepAction.None }],
        };

    private static List<string> HysteresisProblems(AutoCommand command) =>
        ConfigValidator
            .Validate(new PluginConfig { AutoCommands = [command] })
            .Where(problem => SharedText.ContainsOrdinal(problem, "hysteresis"))
            .ToList();

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    [InlineData(-0.1f)]
    [InlineData(1.01f)]
    [InlineData(5f)]
    public void A_hysteresis_ratio_outside_zero_to_one_is_reported(float recovery)
    {
        List<string> problems = HysteresisProblems(SimCommand(recovery));

        string problem = Assert.Single(problems);
        Assert.Contains("'Lag'", problem, StringComparison.Ordinal);
        Assert.Contains("0 to 1", problem, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(0.7f)]
    [InlineData(1f)]
    public void A_hysteresis_ratio_from_zero_to_one_is_accepted(float recovery)
    {
        Assert.Empty(HysteresisProblems(SimCommand(recovery)));
    }

    [Fact]
    public void A_hysteresis_ratio_is_only_checked_for_the_sim_speed_trigger()
    {
        Assert.Empty(HysteresisProblems(SimCommand(5f, AutoTrigger.Disabled)));
    }

    // ----- Import from Sens Essentials ---------------------------------------

    private static string SensFile(string commands) =>
        "<EssentialsConfig><AutoCommands>" + commands + "</AutoCommands></EssentialsConfig>";

    private static string SensCommand(
        string trigger,
        string interval,
        string triggerCount,
        string simSpeed,
        string name = "Lag"
    ) =>
        "<AutoCommand><Name>" + name + "</Name>"
        + "<CommandTrigger>" + trigger + "</CommandTrigger>"
        + "<Compare>LessThan</Compare>"
        + "<Interval>" + interval + "</Interval>"
        + "<TriggerRatio>0.4</TriggerRatio>"
        + "<TriggerCount>" + triggerCount + "</TriggerCount>"
        + simSpeed
        + "<Steps><CommandStep><Delay>00:00:00</Delay><Command>!admin runcleanup Dead</Command></CommandStep></Steps>"
        + "</AutoCommand>";

    private static string SensSimSpeed(
        string duration,
        string cooldown,
        string enabled,
        string ratio
    ) =>
        "<SimSpeedDuration>" + duration + "</SimSpeedDuration>"
        + "<SimSpeedCooldown>" + cooldown + "</SimSpeedCooldown>"
        + "<HysteresisEnabled>" + enabled + "</HysteresisEnabled>"
        + "<HysteresisRatio>" + ratio + "</HysteresisRatio>";

    private static PluginConfig Import(string xml, out ConfigImporter.ImportReport report)
    {
        string path = Path.Combine(Path.GetTempPath(), "sim-speed-import-" + Guid.NewGuid() + ".cfg");
        TestFiles.WriteAllTextAtomically(path, xml);
        try
        {
            PluginConfig config = new PluginConfig();
            report = ConfigImporter.ImportInto(path, config, new QuietLogger());
            return config;
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void A_sens_sim_speed_event_keeps_its_duration_cooldown_and_hysteresis()
    {
        string xml = SensFile(
            SensCommand("SimSpeed", "00:00:00", "0", SensSimSpeed("00:00:10", "00:10:00", "true", "0.8"))
        );

        PluginConfig config = Import(xml, out ConfigImporter.ImportReport report);

        Assert.False(report.HasErrors);
        AutoCommand command = Assert.Single(config.AutoCommands);
        Assert.Equal(AutoTrigger.SimSpeed, command.Trigger);
        Assert.Equal(TriggerCompare.LessThan, command.Compare);
        Assert.Equal(0.4f, command.TriggerRatio);
        Assert.Equal(10d, command.TriggerCount);
        Assert.Equal("00:10:00", command.Interval);
        Assert.True(command.HysteresisEnabled);
        Assert.Equal(0.8f, command.HysteresisRatio);
        Assert.Contains(
            report.Imported,
            line => line.StartsWith("Sim speed duration, cooldown and hysteresis (1 command(s))", StringComparison.Ordinal)
        );
        Assert.Contains(report.Imported, line => line.StartsWith("AutoCommands (1", StringComparison.Ordinal));
        Assert.Empty(report.Skipped);
    }

    [Fact]
    public void The_imported_sim_speed_event_is_valid_and_can_run()
    {
        string xml = SensFile(
            SensCommand("SimSpeed", "00:00:00", "0", SensSimSpeed("00:00:10", "00:10:00", "true", "0.8"))
        );

        PluginConfig config = Import(xml, out _);
        AutoCommand command = config.AutoCommands.Single();

        Assert.Null(
            new AutoCommandRuntime("id", command, () => DateTime.UtcNow, _ => { }).Problem
        );
        Assert.DoesNotContain(
            ConfigValidator.Validate(config),
            problem => SharedText.ContainsOrdinal(problem, "'Lag'")
        );
    }

    [Fact]
    public void A_sens_sim_speed_event_without_hysteresis_imports_it_off()
    {
        string xml = SensFile(
            SensCommand("SimSpeed", "00:00:00", "0", SensSimSpeed("00:00:05", "00:00:30", "false", "0.7"))
        );

        PluginConfig config = Import(xml, out _);

        AutoCommand command = config.AutoCommands.Single();
        Assert.False(command.HysteresisEnabled);
        Assert.Equal(0.7f, command.HysteresisRatio);
        Assert.Equal(5d, command.TriggerCount);
        Assert.Equal("00:00:30", command.Interval);
    }

    [Theory]
    [InlineData("0", 0.7f)]
    [InlineData("-0.3", 0.7f)]
    [InlineData("", 0.7f)]
    [InlineData("NaN", 0.7f)]
    [InlineData("1.5", 1f)]
    [InlineData("0.55", 0.55f)]
    public void A_sens_recovery_ratio_that_is_unset_or_out_of_range_is_normalised(string ratio, float expected)
    {
        string xml = SensFile(
            SensCommand("SimSpeed", "00:00:00", "0", SensSimSpeed("00:00:05", "00:00:30", "true", ratio))
        );

        PluginConfig config = Import(xml, out _);

        Assert.Equal(expected, config.AutoCommands.Single().HysteresisRatio);
        Assert.Empty(HysteresisProblems(config.AutoCommands.Single()));
    }

    [Fact]
    public void A_sens_sim_speed_event_with_no_cooldown_keeps_the_nearest_to_none()
    {
        string xml = SensFile(
            SensCommand("SimSpeed", "00:00:00", "0", SensSimSpeed("00:00:05", "00:00:00", "false", "0.7"))
        );

        PluginConfig config = Import(xml, out _);

        AutoCommand command = config.AutoCommands.Single();
        Assert.Equal("00:00:01", command.Interval);
        Assert.Equal(TimeSpan.FromSeconds(1), TriggerMath.Cooldown(command.Interval));
    }

    [Fact]
    public void An_unreadable_sens_duration_is_reported_and_replaced_by_the_sens_default()
    {
        string xml = SensFile(
            SensCommand("SimSpeed", "00:00:00", "0", SensSimSpeed("soon", "00:00:30", "false", "0.7"))
        );

        PluginConfig config = Import(xml, out ConfigImporter.ImportReport report);

        Assert.Equal(5d, config.AutoCommands.Single().TriggerCount);
        Assert.Contains(
            report.Skipped,
            line => SharedText.ContainsOrdinal(line, "SimSpeedDuration 'soon'")
        );
    }

    [Fact]
    public void A_sens_sim_speed_event_without_a_duration_and_cooldown_gets_the_sens_defaults()
    {
        string xml = SensFile(SensCommand("SimSpeed", "00:05:00", "30", ""));

        PluginConfig config = Import(xml, out ConfigImporter.ImportReport report);

        AutoCommand command = config.AutoCommands.Single();
        Assert.Equal(5d, command.TriggerCount);
        Assert.Equal("00:00:30", command.Interval);
        Assert.False(command.HysteresisEnabled);
        Assert.Contains(
            report.Imported,
            line => line.StartsWith("Sim speed duration, cooldown and hysteresis (1 command(s))", StringComparison.Ordinal)
        );
        Assert.Empty(report.Skipped);
    }

    [Fact]
    public void A_sens_sim_speed_event_with_only_one_of_the_two_keeps_the_default_of_the_other()
    {
        string xml = SensFile(
            SensCommand("SimSpeed", "00:00:00", "0", "<SimSpeedCooldown>00:02:00</SimSpeedCooldown>")
        );

        AutoCommand command = Import(xml, out _).AutoCommands.Single();

        Assert.Equal(5d, command.TriggerCount);
        Assert.Equal("00:02:00", command.Interval);
    }

    [Fact]
    public void The_sens_sim_speed_elements_of_other_triggers_are_ignored()
    {
        string xml = SensFile(
            SensCommand(
                "Timed",
                "00:10:00",
                "0",
                SensSimSpeed("00:00:05", "00:00:30", "true", "0.9"),
                name: "Restart"
            )
        );

        PluginConfig config = Import(xml, out ConfigImporter.ImportReport report);

        AutoCommand command = config.AutoCommands.Single();
        Assert.Equal(AutoTrigger.Timed, command.Trigger);
        Assert.Equal("00:10:00", command.Interval);
        Assert.Equal(0d, command.TriggerCount);
        Assert.False(command.HysteresisEnabled);
        Assert.DoesNotContain(
            report.Imported,
            line => SharedText.ContainsOrdinal(line, "Sim speed duration")
        );
    }

    // ----- Saved config -----------------------------------------------------

    [Fact]
    public void The_hysteresis_fields_survive_saving_and_loading_the_config()
    {
        PluginConfig config = new PluginConfig
        {
            AutoCommands =
            [
                new AutoCommand
                {
                    Id = "lag",
                    Name = "Lag",
                    Trigger = AutoTrigger.SimSpeed,
                    Compare = TriggerCompare.GreaterThan,
                    TriggerRatio = 0.9f,
                    TriggerCount = 12,
                    Interval = "00:10:00",
                    HysteresisEnabled = true,
                    HysteresisRatio = 0.55f,
                    Steps = [new CommandStep { Action = StepAction.Command, Command = "!save" }],
                },
            ],
        };

        PluginConfig loaded = RoundTrip(config, out string xml);

        Assert.Contains("<HysteresisEnabled>true</HysteresisEnabled>", xml, StringComparison.Ordinal);
        Assert.Contains("<HysteresisRatio>0.55</HysteresisRatio>", xml, StringComparison.Ordinal);
        AutoCommand command = Assert.Single(loaded.AutoCommands);
        Assert.True(command.HysteresisEnabled);
        Assert.Equal(0.55f, command.HysteresisRatio);
        Assert.Equal(12d, command.TriggerCount);
        Assert.Equal("00:10:00", command.Interval);
        Assert.Equal(0.9f, command.TriggerRatio);
    }

    [Fact]
    public void A_saved_config_without_the_hysteresis_fields_loads_with_it_off_and_the_default_ratio()
    {
        PluginConfig config = new PluginConfig
        {
            AutoCommands =
            [
                new AutoCommand
                {
                    Id = "lag",
                    Name = "Lag",
                    Trigger = AutoTrigger.SimSpeed,
                    Steps = [new CommandStep { Action = StepAction.None }],
                },
            ],
        };
        string xml = Serialize(config)
            .Replace("<HysteresisEnabled>false</HysteresisEnabled>", "")
            .Replace("<HysteresisRatio>0.7</HysteresisRatio>", "");
        Assert.DoesNotContain("Hysteresis", xml, StringComparison.Ordinal);

        PluginConfig loaded = Deserialize(xml);

        AutoCommand command = Assert.Single(loaded.AutoCommands);
        Assert.False(command.HysteresisEnabled);
        Assert.Equal(0.7f, TriggerMath.RecoveryRatio(command.HysteresisRatio));
    }

    private static PluginConfig RoundTrip(PluginConfig config, out string xml)
    {
        xml = Serialize(config);
        return Deserialize(xml);
    }

    private static string Serialize(PluginConfig config)
    {
        using (StringWriter writer = new StringWriter(CultureInfo.InvariantCulture))
        {
            new XmlSerializer(typeof(PluginConfig)).Serialize(writer, config);
            return writer.ToString();
        }
    }

    private static PluginConfig Deserialize(string xml)
    {
        XmlReaderSettings settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
        };
        using (StringReader text = new StringReader(xml))
        using (XmlReader reader = XmlReader.Create(text, settings))
            return (PluginConfig?)new XmlSerializer(typeof(PluginConfig)).Deserialize(reader)
                ?? throw new InvalidOperationException("The XML holds no configuration.");
    }

    private sealed class QuietLogger : IPluginLogger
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
