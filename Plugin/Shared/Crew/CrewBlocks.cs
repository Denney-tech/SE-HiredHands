using System;
using HiredHands.Core;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Blocks;
using Sandbox.Game.Entities.Cube;

namespace Shared.Crew;

/// <summary>The blocks a crew member is assigned to.</summary>
public enum CrewBlockKind
{
    /// <summary>The block the crew member works at: any terminal block that is not a bed, a seat included.</summary>
    Post,

    /// <summary>The crew member's bed: a cryo chamber block (every vanilla bed is one).</summary>
    Bed,
}

/// <summary>
/// Resolves a crew member's post and bed from the block ids the mod records in its <see cref="Assignment"/>. Not by
/// block ownership: no vanilla bed, desk or couch can have an owner (user decision 2026-11-22).
/// </summary>
public static class CrewBlocks
{
    public static bool TryParseKind(string text, out CrewBlockKind kind)
    {
        return Enum.TryParse(text, true, out kind) && Enum.IsDefined(typeof(CrewBlockKind), kind);
    }

    public static bool IsKind(MyCubeBlock block, CrewBlockKind kind)
    {
        bool bed = block is MyCryoChamber;
        return kind == CrewBlockKind.Bed ? bed : !bed;
    }

    /// <summary>The assigned block of this kind if it still exists, works and is of the right kind; otherwise null.</summary>
    public static MyTerminalBlock Find(Assignment assignment, CrewBlockKind kind)
    {
        long id = assignment == null ? 0 : kind == CrewBlockKind.Bed ? assignment.BedId : assignment.PostId;
        if (id == 0)
            return null;
        var block = MyEntities.GetEntityById(id) as MyTerminalBlock;
        return block != null && !block.MarkedForClose && block.IsFunctional && IsKind(block, kind) ? block : null;
    }
}
