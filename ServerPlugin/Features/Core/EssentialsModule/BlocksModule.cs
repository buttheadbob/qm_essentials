using System;
using System.Collections.Generic;
using System.Linq;
using PluginSdk.Commands;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Cube;

namespace ServerPlugin.Features.Core;

public sealed partial class EssentialsModule
{
    [Command("admin blocks on type", "Turn on all blocks of the given type.")]
    public void OnType(string type, params string[] conditions)
    {
        IEnumerable<MyFunctionalBlock> blocks = FunctionalBlocks(conditions, out string error);
        if (blocks == null)
        {
            Context.Respond(error);
            return;
        }

        int count = 0;
        foreach (MyFunctionalBlock block in blocks)
        {
            string blockType = block.BlockDefinition.Id.TypeId.ToString().Substring(16);
            if (string.Equals(type, blockType, StringComparison.InvariantCultureIgnoreCase))
            {
                block.Enabled = true;
                count++;
            }
        }

        Context.Respond($"Enabled {count} blocks of type {type}.");
    }

    [Command("admin blocks on subtype", "Turn on all blocks of the given subtype.")]
    public void OnSubtype(string subtype, params string[] conditions)
    {
        IEnumerable<MyFunctionalBlock> blocks = FunctionalBlocks(conditions, out string error);
        if (blocks == null)
        {
            Context.Respond(error);
            return;
        }

        int count = 0;
        foreach (MyFunctionalBlock block in blocks)
        {
            string blockType = block.BlockDefinition.Id.SubtypeName;
            if (string.Equals(subtype, blockType, StringComparison.InvariantCultureIgnoreCase))
            {
                block.Enabled = true;
                count++;
            }
        }

        Context.Respond($"Enabled {count} blocks of subtype {subtype}.");
    }

    [Command("admin blocks off type", "Turn off all blocks of the given type.")]
    public void OffType(string type, params string[] conditions)
    {
        IEnumerable<MyFunctionalBlock> blocks = FunctionalBlocks(conditions, out string error);
        if (blocks == null)
        {
            Context.Respond(error);
            return;
        }

        int count = 0;
        foreach (MyFunctionalBlock block in blocks)
        {
            string blockType = block.BlockDefinition.Id.TypeId.ToString().Substring(16);
            if (
                string.Equals(type, blockType, StringComparison.InvariantCultureIgnoreCase)
                && block.Enabled
            )
            {
                block.Enabled = false;
                count++;
            }
        }

        Context.Respond($"Disabled {count} blocks of type {type}.");
    }

    [Command("admin blocks off subtype", "Turn off all blocks of the given subtype.")]
    public void OffSubtype(string subtype, params string[] conditions)
    {
        IEnumerable<MyFunctionalBlock> blocks = FunctionalBlocks(conditions, out string error);
        if (blocks == null)
        {
            Context.Respond(error);
            return;
        }

        int count = 0;
        foreach (MyFunctionalBlock block in blocks)
        {
            string blockType = block.BlockDefinition.Id.SubtypeName;
            if (string.Equals(subtype, blockType, StringComparison.InvariantCultureIgnoreCase))
            {
                block.Enabled = false;
                count++;
            }
        }

        Context.Respond($"Disabled {count} blocks of subtype {subtype}.");
    }

    [Command("admin blocks remove subtype", "Remove all blocks of the given subtype.")]
    public void RemoveSubtype(string subtype, params string[] conditions)
    {
        IEnumerable<MyFunctionalBlock> blocks = FunctionalBlocks(conditions, out string error);
        if (blocks == null)
        {
            Context.Respond(error);
            return;
        }

        List<MySlimBlock> toRemove = blocks
            .Where(block =>
                string.Equals(
                    subtype,
                    block.BlockDefinition.Id.SubtypeName,
                    StringComparison.InvariantCultureIgnoreCase
                )
            )
            .Select(block => block.SlimBlock)
            .ToList();

        foreach (MySlimBlock block in toRemove)
            block.CubeGrid?.RemoveBlock(block);

        Context.Respond($"Removed {toRemove.Count} blocks of subtype {subtype}.");
    }

    [Command("admin blocks remove type", "Remove all blocks of the given type.")]
    public void RemoveType(string type, params string[] conditions)
    {
        IEnumerable<MyFunctionalBlock> blocks = FunctionalBlocks(conditions, out string error);
        if (blocks == null)
        {
            Context.Respond(error);
            return;
        }

        List<MySlimBlock> toRemove = blocks
            .Where(block =>
                string.Equals(
                    type,
                    block.BlockDefinition.Id.TypeId.ToString().Substring(16),
                    StringComparison.InvariantCultureIgnoreCase
                )
            )
            .Select(block => block.SlimBlock)
            .ToList();

        foreach (MySlimBlock block in toRemove)
            block.CubeGrid?.RemoveBlock(block);

        Context.Respond($"Removed {toRemove.Count} blocks of type {type}.");
    }

    [Command("admin blocks on general", "Turn on all blocks of the specified category.")]
    public void OnGeneral(BlockCategory category, params string[] conditions)
    {
        IEnumerable<MyFunctionalBlock> blocks = FunctionalBlocks(conditions, out string error);
        if (blocks == null)
        {
            Context.Respond(error);
            return;
        }

        int count = 0;
        foreach (
            MyFunctionalBlock block in blocks.Where(block => IsBlockTypeOf(block, category))
        )
        {
            block.Enabled = true;
            count++;
        }

        Context.Respond($"Enabled {count} {category} blocks.");
    }

    [Command("admin blocks off general", "Turn off all blocks of the specified category.")]
    public void OffGeneral(BlockCategory category, params string[] conditions)
    {
        IEnumerable<MyFunctionalBlock> blocks = FunctionalBlocks(conditions, out string error);
        if (blocks == null)
        {
            Context.Respond(error);
            return;
        }

        int count = 0;
        foreach (
            MyFunctionalBlock block in blocks.Where(block => IsBlockTypeOf(block, category))
        )
        {
            block.Enabled = false;
            count++;
        }

        Context.Respond($"Disabled {count} {category} blocks.");
    }

    private IEnumerable<MyFunctionalBlock> FunctionalBlocks(
        string[] conditions,
        out string error
    )
    {
        error = null;
        IEnumerable<MyCubeGrid> grids;
        if (conditions != null && conditions.Length > 0)
        {
            if (!TryScanCleanupGrids(conditions, out List<MyCubeGrid> matched, out error))
                return null;
            grids = matched;
        }
        else
        {
            grids = MyEntities.GetEntities().OfType<MyCubeGrid>();
        }

        return grids
            .Where(grid => grid.Projector == null)
            .SelectMany(grid => grid.GetFatBlocks().OfType<MyFunctionalBlock>());
    }

    private static IEnumerable<MySlimBlock> Blocks() =>
        MyEntities
            .GetEntities()
            .OfType<MyCubeGrid>()
            .Where(grid => grid.Projector == null)
            .SelectMany(grid => grid.GetBlocks());

    private static bool IsBlockTypeOf(MyFunctionalBlock block, BlockCategory category)
    {
        switch (category)
        {
            case BlockCategory.Power:
                return block.BlockDefinition.Id.TypeId == typeof(MyObjectBuilder_Reactor)
                    || block.BlockDefinition.Id.TypeId == typeof(MyObjectBuilder_BatteryBlock)
                    || block.BlockDefinition.Id.TypeId == typeof(MyObjectBuilder_SolarPanel)
                    || block.BlockDefinition.Id.TypeId
                        == typeof(MyObjectBuilder_FueledPowerProducer);

            case BlockCategory.Production:
                return block.BlockDefinition.Id.TypeId == typeof(MyObjectBuilder_Assembler)
                    || block.BlockDefinition.Id.TypeId == typeof(MyObjectBuilder_Refinery)
                    || block.BlockDefinition.Id.TypeId == typeof(MyObjectBuilder_OxygenGenerator);

            case BlockCategory.Weapons:
                return block.BlockDefinition.Id.TypeId == typeof(MyObjectBuilder_InteriorTurret)
                    || block.BlockDefinition.Id.TypeId == typeof(MyObjectBuilder_LargeGatlingTurret)
                    || block.BlockDefinition.Id.TypeId
                        == typeof(MyObjectBuilder_LargeMissileTurret);

            default:
                throw new ArgumentOutOfRangeException(nameof(category), category, null);
        }
    }

    public enum BlockCategory
    {
        Power,
        Production,
        Weapons,
    }
}
