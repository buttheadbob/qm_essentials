using System;
using System.Collections.Generic;
using System.Linq;
using PluginSdk.Commands;
using Shared.Config;
using Shared.Core;
using VRage.Game.ModAPI;

namespace ServerPlugin.Features.Automation;

/// <summary>
/// Runs the saved block and cleanup presets through the same StepDirector queue as
/// auto commands, so their delays, cancellation and world checks are identical.
/// </summary>
[CommandRoot("ess", "Essentials", "Essentials server commands")]
public sealed class PresetCommands : CommandModule
{
    [Command("admin runpreset", "Run a saved block preset.")]
    [Permission(MyPromoteLevel.Admin)]
    public string RunPreset(string name)
    {
        BlockPreset? preset = FindBlockPreset(name);
        if (preset == null)
            return $"No block preset named '{name}'.";

        string problem = PresetBuilder.Problem(preset.Value);
        if (problem != null)
            return $"Block preset '{preset.Value.Name}' cannot run: {problem}.";

        List<PresetStep> steps = PresetBuilder.BlockSteps(preset.Value);
        return Start($"preset:{preset.Value.Name}", steps, "Block preset");
    }

    [Command("admin runcleanup", "Run a saved cleanup preset.")]
    [Permission(MyPromoteLevel.Admin)]
    public string RunCleanup(string name)
    {
        CleanupPreset? preset = FindCleanupPreset(name);
        if (preset == null)
            return $"No cleanup preset named '{name}'.";

        string problem = PresetBuilder.Problem(preset.Value);
        if (problem != null)
            return $"Cleanup preset '{preset.Value.Name}' cannot run: {problem}.";

        List<PresetStep> steps = PresetBuilder.CleanupSteps(preset.Value);
        return Start($"preset:{preset.Value.Name}", steps, "Cleanup preset");
    }

    [Command("admin presets", "List the saved block and cleanup presets.")]
    [Permission(MyPromoteLevel.Admin)]
    public IEnumerable<string> List()
    {
        PluginConfig config = Plugin.Instance?.PluginConfig;
        if (config == null)
        {
            yield return "Configuration is not loaded.";
            yield break;
        }

        List<BlockPreset> blocks = config.BlockPresets ?? new List<BlockPreset>();
        List<CleanupPreset> cleanups = config.CleanupPresets ?? new List<CleanupPreset>();

        yield return $"Presets: {blocks.Count} block, {cleanups.Count} cleanup";

        foreach (BlockPreset preset in blocks)
        {
            string problem = PresetBuilder.Problem(preset);
            yield return problem == null
                ? $"- {preset.Name} [block, {preset.Action}, {preset.Items?.Count ?? 0} item(s)]"
                : $"- {preset.Name} [block, blocked: {problem}]";
        }

        foreach (CleanupPreset preset in cleanups)
        {
            string problem = PresetBuilder.Problem(preset);
            yield return problem == null
                ? $"- {preset.Name} [cleanup, {preset.Action}]"
                : $"- {preset.Name} [cleanup, blocked: {problem}]";
        }
    }

    [Command("admin cancelpreset", "Cancel the running instances of a preset.")]
    [Permission(MyPromoteLevel.Admin)]
    public string CancelPreset(string name)
    {
        string source = "preset:" + name;
        int count = 0;
        foreach (StepDirector.RunInfo run in StepDirector.SnapshotDetails())
        {
            if (!string.Equals(run.Source, source, StringComparison.OrdinalIgnoreCase))
                continue;
            StepDirector.Stop(run.Handle);
            count++;
        }

        return count == 0
            ? $"No preset named '{name}' is running."
            : $"Cancelled {count} instance(s) of preset '{name}'.";
    }

    private static string Start(string source, List<PresetStep> steps, string kind)
    {
        if (steps.Count == 0)
            return $"{kind} has no runnable steps.";

        if (Plugin.Instance?.AutoCommands == null)
            return "Auto commands are not available.";

        AutoStep[] autoSteps = steps
            .Select(step => new AutoStep(step.Command, step.Delay))
            .ToArray();

        return StepDirector.StartPreset(source, autoSteps)
            ? $"{kind} '{source.Substring("preset:".Length)}' started with {steps.Count} step(s)."
            : "No world is loaded.";
    }

    private static BlockPreset? FindBlockPreset(string name)
    {
        List<BlockPreset> presets = Plugin.Instance?.PluginConfig?.BlockPresets;
        if (presets == null)
            return null;

        foreach (BlockPreset preset in presets)
        {
            if (string.Equals(preset.Name, name, StringComparison.OrdinalIgnoreCase))
                return preset;
        }

        return null;
    }

    private static CleanupPreset? FindCleanupPreset(string name)
    {
        List<CleanupPreset> presets = Plugin.Instance?.PluginConfig?.CleanupPresets;
        if (presets == null)
            return null;

        foreach (CleanupPreset preset in presets)
        {
            if (string.Equals(preset.Name, name, StringComparison.OrdinalIgnoreCase))
                return preset;
        }

        return null;
    }
}
