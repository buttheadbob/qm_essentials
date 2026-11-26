using System;
using System.Collections.Generic;
using System.Linq;
using Shared.Config;

namespace ServerPlugin.Features.Automation;

/// <summary>One generated preset step.</summary>
public readonly struct PresetStep
{
    public PresetStep(string command, TimeSpan delay)
    {
        Command = command;
        Delay = delay;
    }

    public string Command { get; }
    public TimeSpan Delay { get; }
}

/// <summary>
/// Builds the server command lines a preset runs. This is pure: it does not touch
/// the game, so the command text and delays are unit-tested directly.
/// </summary>
public static class PresetBuilder
{
    public static List<PresetStep> BlockSteps(BlockPreset preset)
    {
        List<PresetStep> steps = new List<PresetStep>();
        List<BlockPresetItem> items = preset.Items ?? new List<BlockPresetItem>();
        List<PresetCondition> conditions = preset.Conditions ?? new List<PresetCondition>();

        foreach (BlockPresetItem item in items)
        {
            if (string.IsNullOrWhiteSpace(item.Value))
                continue;

            string command =
                "!ess admin blocks "
                + ActionName(preset.Action)
                + " "
                + SelectorName(item.Selector)
                + " "
                + Quote(item.Value);
            command += ConditionText(conditions);
            steps.Add(new PresetStep(command, ParseDelay(item.Delay)));
        }

        return steps;
    }

    public static List<PresetStep> CleanupSteps(CleanupPreset preset)
    {
        List<PresetStep> steps = new List<PresetStep>();
        List<PresetCondition> conditions = preset.Conditions ?? new List<PresetCondition>();

        if (preset.Action == CleanupPresetAction.DeleteFloatingObjects)
        {
            steps.Add(new PresetStep("!ess admin cleanup delete floatingobjects", TimeSpan.Zero));
            return steps;
        }

        if (preset.ApplyToAll)
        {
            string command = "!ess admin cleanup delete" + ConditionText(conditions);
            steps.Add(new PresetStep(command, TimeSpan.Zero));
            return steps;
        }

        foreach (CleanupTarget target in preset.Targets ?? new List<CleanupTarget>())
        {
            if (string.IsNullOrWhiteSpace(target.Condition))
                continue;

            string command =
                "!ess admin cleanup delete "
                + Quote(target.Condition)
                + (string.IsNullOrWhiteSpace(target.Parameter) ? "" : " " + Quote(target.Parameter));
            command += ConditionText(conditions);
            steps.Add(new PresetStep(command, ParseDelay(target.Delay)));
        }

        return steps;
    }

    /// <summary>A problem that would make the preset do nothing or be unsafe, or null.</summary>
    public static string Problem(BlockPreset preset)
    {
        if (string.IsNullOrWhiteSpace(preset.Name))
            return "the preset needs a name";
        if (preset.Items == null || preset.Items.Count == 0)
            return "the preset needs at least one item";
        if (preset.Items.Any(item => string.IsNullOrWhiteSpace(item.Value)))
            return "every block item needs a value";
        return null;
    }

    /// <summary>A problem that would make the preset do nothing or be unsafe, or null.</summary>
    public static string Problem(CleanupPreset preset)
    {
        if (string.IsNullOrWhiteSpace(preset.Name))
            return "the preset needs a name";

        if (preset.Action == CleanupPresetAction.DeleteFloatingObjects)
            return null;

        if (preset.ApplyToAll)
        {
            return preset.Conditions == null || preset.Conditions.Count == 0
                ? "Apply To All needs at least one condition"
                : null;
        }

        if (preset.Targets == null || preset.Targets.Count == 0)
            return "the preset needs at least one target, or Apply To All";

        return preset.Targets.Any(target => string.IsNullOrWhiteSpace(target.Condition))
            ? "every target needs a condition"
            : null;
    }

    public static TimeSpan ParseDelay(string text) =>
        TimeSpan.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out TimeSpan delay)
        && delay > TimeSpan.Zero
            ? delay
            : TimeSpan.Zero;

    public static string Quote(string value)
    {
        if (string.IsNullOrEmpty(value))
            return "\"\"";

        if (!value.Any(char.IsWhiteSpace) && value.IndexOf('"') < 0)
            return value;

        return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";
    }

    private static string ConditionText(List<PresetCondition> conditions)
    {
        System.Text.StringBuilder text = new System.Text.StringBuilder();
        foreach (PresetCondition condition in conditions)
        {
            if (string.IsNullOrWhiteSpace(condition.Condition))
                continue;
            text.Append(' ').Append(Quote(condition.Condition));
            if (!string.IsNullOrWhiteSpace(condition.Parameter))
                text.Append(' ').Append(Quote(condition.Parameter));
        }
        return text.ToString();
    }

    private static string ActionName(BlockPresetAction action) =>
        action switch
        {
            BlockPresetAction.On => "on",
            BlockPresetAction.Off => "off",
            BlockPresetAction.Remove => "remove",
            _ => "on",
        };

    private static string SelectorName(BlockPresetSelector selector) =>
        selector switch
        {
            BlockPresetSelector.Subtype => "subtype",
            BlockPresetSelector.General => "general",
            _ => "type",
        };
}
