using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using HarmonyLib;
using Sandbox.Game.Entities.Blocks;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.Multiplayer;
using Sandbox.Game.Weapons;
using Sandbox.Game.World;
using VRageMath;
using Shared.Plugin;
using Shared.Tools;

namespace Shared.Patches;

/// <summary>
/// Lets crew engineers place projected blocks with the real hand welder (user, 2026-11-26). <c>MyWelder.Shoot</c>
/// builds a projection only for the local player's character (a player's client sends the build to the server); a
/// bot runs on the server, so that one check is opened for a crew bot whose engineer action armed it
/// (<see cref="Arm"/>). Everything else is the welder's own: its ray picks the projected block
/// (<c>MyWelder.FindProjectedBlock</c>), its research, block limit and first-component checks decide, and it calls
/// <c>MyProjectorBase.Build</c> with its holder as owner and builder, as for anyone. One shot places one block: the
/// arm is used up by the build, which <see cref="TakePlaced"/> hands to the engineer.
/// </summary>
[HarmonyPatch]
public static class WelderPatches
{
    /// <summary>Crew characters allowed to place their next projected block, and the block each aims at.</summary>
    private static readonly Dictionary<long, MySlimBlock> Armed = new();

    /// <summary>What each crew character's welder placed: the projector and the cell on the projector's grid.</summary>
    private static readonly Dictionary<long, (MyProjectorBase Projector, Vector3I Cell)> Placed = new();

    /// <summary>The holder of the welder whose Shoot is running.</summary>
    [System.ThreadStatic]
    private static MyCharacter shooter;

    public static bool Patched { get; private set; }

    /// <summary>
    /// Lets the character's next shot place <paramref name="projected"/>. Like a real block the bot welds (its
    /// AimedBlock), the welder is handed the block rather than finding it with its 2 m ray, which from beside a floor
    /// hole ends just short of it. The bot stands within reach; the welder's own checks still decide.
    /// </summary>
    public static void Arm(long characterId, MySlimBlock projected) => Armed[characterId] = projected;

    public static void Disarm(long characterId) => Armed.Remove(characterId);

    /// <summary>The block the character's welder placed since the last call, if any.</summary>
    public static bool TakePlaced(long characterId, out MyProjectorBase projector, out Vector3I cell)
    {
        projector = null;
        cell = default;
        if (!Placed.TryGetValue(characterId, out var placed))
            return false;
        Placed.Remove(characterId);
        projector = placed.Projector;
        cell = placed.Cell;
        return true;
    }

    public static void Clear()
    {
        Armed.Clear();
        Placed.Clear();
    }

    /// <summary>Stands in for <c>MySession.Static.LocalCharacter</c> in the welder's projection check: an armed crew
    /// bot counts as the welder's local character on the server.</summary>
    public static MyCharacter LocalCharacterFor(MySession session)
    {
        var owner = shooter;
        if (owner != null && Sync.IsServer && Armed.ContainsKey(owner.EntityId))
            return owner;
        return session.LocalCharacter;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(MyWelder), nameof(MyWelder.Shoot))]
    private static void ShootPrefix(MyCharacter ___Owner) => shooter = ___Owner;

    [HarmonyPostfix]
    [HarmonyPatch(typeof(MyWelder), nameof(MyWelder.Shoot))]
    private static void ShootPostfix() => shooter = null;

    /// <summary>An armed crew bot's shot finds the projected block it aims at (see <see cref="Arm"/>).</summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(MyWelder), nameof(MyWelder.FindProjectedBlock))]
    private static bool FindProjectedBlockPrefix(ref MyWelder.ProjectionRaycastData __result)
    {
        var owner = shooter;
        if (owner == null || !Sync.IsServer || !Armed.TryGetValue(owner.EntityId, out var block))
            return true;
        var projector = block?.CubeGrid?.Projector;
        __result = projector == null || block.CubeGrid.MarkedForClose
            ? new MyWelder.ProjectionRaycastData { raycastResult = Sandbox.ModAPI.BuildCheckResult.NotFound }
            : new MyWelder.ProjectionRaycastData(projector.CanBuild(block, true), block, projector);
        return false;
    }

    [HarmonyTranspiler]
    [HarmonyPatch(typeof(MyWelder), nameof(MyWelder.Shoot))]
    private static IEnumerable<CodeInstruction> ShootTranspiler(IEnumerable<CodeInstruction> instructions)
    {
        var il = instructions.ToList();
        var local = AccessTools.PropertyGetter(typeof(MySession), nameof(MySession.LocalCharacter));
        var found = local == null ? new List<int>() : il.FindAllIndex(ci => ci.Calls(local));
        if (found.Count != 1)
        {
            Common.Logger.Warning($"MyWelder.Shoot changed in a game update (LocalCharacter {found.Count}x): crew can't place projected blocks");
            return il;
        }

        // In place, so the instruction keeps its labels. The session is on the stack either way.
        il[found[0]].opcode = OpCodes.Call;
        il[found[0]].operand = AccessTools.Method(typeof(WelderPatches), nameof(LocalCharacterFor));
        Patched = true;
        return il;
    }

    /// <summary>
    /// A build by an armed crew bot's welder: hand it to the engineer and use up the arm. A prefix, because the build
    /// hides the projected block; the real cell is mapped as MyProjectorBase.BuildInternal maps it.
    /// </summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(MyProjectorBase), nameof(MyProjectorBase.Build))]
    private static void BuildPrefix(MyProjectorBase __instance, MySlimBlock cubeBlock, long builder)
    {
        if (cubeBlock?.CubeGrid == null || !Armed.Remove(builder))
            return;
        var cell = __instance.CubeGrid.WorldToGridInteger(cubeBlock.CubeGrid.GridIntegerToWorld(cubeBlock.Position));
        Placed[builder] = (__instance, cell);
    }
}
