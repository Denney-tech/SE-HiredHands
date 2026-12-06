using System.Collections.Generic;
using System.Linq;
using Sandbox.Game.Entities;
using Sandbox.Game.GameSystems;
using VRage.Game;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// Where a character can stand next to a block: an empty grid cell with a block under it and room for a character
/// above, "under" meaning toward gravity, or the block's own down where there is none. Used only for the two
/// allowed teleports (stuck, left behind), so a crew member lands on a floor beside its goal, never inside a wall.
/// </summary>
public static class StandSpot
{
    /// <summary>How many cells out from the block the search goes.</summary>
    private const int Reach = 3;

    public static bool TryFind(MyCubeBlock block, out MatrixD spot)
    {
        spot = MatrixD.Identity;
        return block != null && TryFind(block.CubeGrid, block.Min, block.Max, block.Orientation.Up, out spot);
    }

    /// <summary>The same for any block's cells (armour blocks have no <see cref="MyCubeBlock"/>).</summary>
    public static bool TryFind(MyCubeGrid grid, Vector3I blockMin, Vector3I blockMax, Base6Directions.Direction blockUp, out MatrixD spot)
    {
        spot = MatrixD.Identity;
        if (grid == null || grid.MarkedForClose)
            return false;

        var center = (grid.GridIntegerToWorld(blockMin) + grid.GridIntegerToWorld(blockMax)) / 2;
        var downStep = Down(grid, blockMin, blockMax, blockUp);
        int height = grid.GridSizeEnum == MyCubeSize.Large ? 1 : 4; // 2.5 m or 4 x 0.5 m of headroom

        bool found = false;
        double best = double.MaxValue;
        Vector3I bestCell = Vector3I.Zero;
        var min = blockMin - new Vector3I(Reach);
        var max = blockMax + new Vector3I(Reach);
        for (int x = min.X; x <= max.X; x++)
        {
            for (int y = min.Y; y <= max.Y; y++)
            {
                for (int z = min.Z; z <= max.Z; z++)
                {
                    var cell = new Vector3I(x, y, z);
                    if (!IsStandable(grid, cell, downStep, height))
                        continue;
                    double d = Vector3D.DistanceSquared(grid.GridIntegerToWorld(cell), center);
                    if (d < best)
                    {
                        best = d;
                        bestCell = cell;
                        found = true;
                    }
                }
            }
        }

        if (!found)
            return false;
        var downWorld = Vector3D.TransformNormal((Vector3D)(Vector3)downStep, grid.WorldMatrix);
        var up = -downWorld;
        var forward = Vector3D.CalculatePerpendicularVector(up);
        var feet = grid.GridIntegerToWorld(bestCell) + downWorld * (grid.GridSize / 2) + up * 0.05;
        spot = MatrixD.CreateWorld(feet, forward, up);
        return true;
    }

    /// <summary>Eye height of a standing character above its feet, near enough for reach checks.</summary>
    public const double EyeHeight = 1.6;

    /// <summary>How far a work spot keeps from other characters, so two engineers on one block don't share a spot.</summary>
    public const double CrowdGap = 1.0;

    /// <summary>How far a work spot keeps from the walls of its cell (the character's radius is 0.32 m).</summary>
    private const double WallGap = 0.4;

    /// <summary>
    /// Where to stand to work on a block with a hand tool: on the floor of a nearby cell, never on the block itself
    /// (a tool aimed at the floor under the holder's feet points through the holder), with the eyes within
    /// <paramref name="reach"/> of the block. Of those spots, the one closest to <paramref name="from"/>, keeping
    /// <see cref="CrowdGap"/> from where other characters stand (<paramref name="avoid"/>, world positions).
    /// </summary>
    public static bool TryFindWorkSpot(MyCubeGrid grid, Vector3I blockMin, Vector3I blockMax, Base6Directions.Direction blockUp, Vector3D from, double reach, out Vector3D feet, IList<Vector3D> avoid = null)
    {
        feet = Vector3D.Zero;
        if (grid == null || grid.MarkedForClose)
            return false;
        var avoidLocal = avoid?.Select(p => Vector3D.Transform(p, grid.PositionComp.WorldMatrixNormalizedInv)).ToList();

        var downStep = Down(grid, blockMin, blockMax, blockUp);
        var down = (Vector3D)(Vector3)downStep;
        int height = grid.GridSizeEnum == MyCubeSize.Large ? 1 : 4;
        double size = grid.GridSize;
        var blockBox = new BoundingBoxD(((Vector3D)blockMin - 0.5) * size, ((Vector3D)blockMax + 0.5) * size);
        var blockCenter = blockBox.Center;
        var fromLocal = Vector3D.Transform(from, grid.PositionComp.WorldMatrixNormalizedInv);

        bool found = false;
        double best = double.MaxValue;
        var min = blockMin - new Vector3I(Reach);
        var max = blockMax + new Vector3I(Reach);
        for (int x = min.X; x <= max.X; x++)
        {
            for (int y = min.Y; y <= max.Y; y++)
            {
                for (int z = min.Z; z <= max.Z; z++)
                {
                    var cell = new Vector3I(x, y, z);
                    // Never inside the block (a projected block's cells are still empty).
                    if (cell.X >= blockMin.X && cell.X <= blockMax.X && cell.Y >= blockMin.Y && cell.Y <= blockMax.Y
                        && cell.Z >= blockMin.Z && cell.Z <= blockMax.Z)
                        continue;
                    var under = cell + downStep;
                    bool onBlock = under.X >= blockMin.X && under.X <= blockMax.X && under.Y >= blockMin.Y && under.Y <= blockMax.Y
                        && under.Z >= blockMin.Z && under.Z <= blockMax.Z;
                    if (onBlock || !IsStandable(grid, cell, downStep, height))
                        continue;

                    // The floor of the cell, inset from its walls, at the point nearest the block.
                    var c = (Vector3D)cell * size;
                    double half = size / 2;
                    double inset = System.Math.Min(WallGap, half);
                    var spot = Vector3D.Clamp(blockCenter, c - (half - inset), c + (half - inset));
                    spot = Flatten(spot, c + down * half, down);
                    var eyes = spot - down * EyeHeight;
                    if (blockBox.Distance(eyes) > reach
                        || (avoidLocal != null && avoidLocal.Any(p => Vector3D.DistanceSquared(p, spot) < CrowdGap * CrowdGap)))
                        continue;
                    double d = Vector3D.DistanceSquared(spot, fromLocal);
                    if (d < best)
                    {
                        best = d;
                        feet = spot;
                        found = true;
                    }
                }
            }
        }

        if (found)
            feet = Vector3D.Transform(feet, grid.WorldMatrix);
        return found;
    }

    /// <summary>Whether a character at <paramref name="feet"/> stands on one of the block's cells.</summary>
    public static bool StandsOn(MyCubeGrid grid, Vector3I blockMin, Vector3I blockMax, Base6Directions.Direction blockUp, Vector3D feet)
    {
        var downWorld = Vector3D.TransformNormal((Vector3D)(Vector3)Down(grid, blockMin, blockMax, blockUp), grid.WorldMatrix);
        var under = grid.WorldToGridInteger(feet + downWorld * 0.3);
        return under.X >= blockMin.X && under.X <= blockMax.X && under.Y >= blockMin.Y && under.Y <= blockMax.Y
            && under.Z >= blockMin.Z && under.Z <= blockMax.Z;
    }

    /// <summary>Whether a character can stand in <paramref name="cell"/>: a block under it (toward <paramref name="downStep"/>)
    /// and <paramref name="height"/> empty cells from it upward.</summary>
    internal static bool IsStandable(MyCubeGrid grid, Vector3I cell, Vector3I downStep, int height)
    {
        if (grid.GetCubeBlock(cell + downStep) == null)
            return false;
        for (int i = 0; i < height; i++)
        {
            if (grid.GetCubeBlock(cell - downStep * i) != null)
                return false;
        }

        return true;
    }

    /// <summary>The grid direction toward gravity at the block, or the block's own down where there is none.</summary>
    private static Vector3I Down(MyCubeGrid grid, Vector3I blockMin, Vector3I blockMax, Base6Directions.Direction blockUp)
    {
        var center = (grid.GridIntegerToWorld(blockMin) + grid.GridIntegerToWorld(blockMax)) / 2;
        var gravity = (Vector3D)MyGravityProviderSystem.CalculateTotalGravityInPoint(center);
        var down = gravity.LengthSquared() > 0.01
            ? grid.WorldMatrix.GetClosestDirection(gravity)
            : Base6Directions.GetOppositeDirection(blockUp);
        return Base6Directions.GetIntVector(down);
    }

    /// <summary>Moves <paramref name="point"/> along the axis <paramref name="down"/> onto the plane through <paramref name="floor"/>.</summary>
    private static Vector3D Flatten(Vector3D point, Vector3D floor, Vector3D down)
    {
        return point + down * Vector3D.Dot(floor - point, down);
    }

}
