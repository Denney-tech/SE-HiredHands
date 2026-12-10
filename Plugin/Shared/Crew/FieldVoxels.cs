using System;
using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.Game.GameSystems;
using VRage.Voxels;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// What crew on a field job know of the ground, read from the planet's voxels as the hand drill's ore detector reads
/// them for a player's HUD (MyOreDetectorComponent, 20 m): the ores around a point, and whether a point is still rock.
/// Field jobs work on planets and moons for now (user, 2026-11-28).
/// </summary>
internal static class FieldVoxels
{
    /// <summary>A voxel this full or more is rock (the game's iso level is half of 255).</summary>
    private const byte Solid = 128;

    private static HashSet<string> common;

    private static HashSet<string> bulk;

    /// <summary>The planet whose gravity <paramref name="at"/> is in, or null (space, asteroids).</summary>
    public static MyPlanet PlanetAt(Vector3D at)
    {
        if (MyGravityProviderSystem.CalculateNaturalGravityInPoint(at).LengthSquared() < 0.01f)
            return null;
        return MyGamePruningStructure.GetClosestPlanet(at);
    }

    /// <summary>Down, by the planet's gravity at <paramref name="at"/>.</summary>
    public static Vector3D Up(Vector3D at)
    {
        var g = (Vector3D)MyGravityProviderSystem.CalculateNaturalGravityInPoint(at);
        return g.LengthSquared() > 0.0001 ? -Vector3D.Normalize(g) : Vector3D.Up;
    }

    /// <summary>The ore a voxel material gives (its MinedOre), or null.</summary>
    public static string OreOf(byte material)
    {
        return material == byte.MaxValue ? null : MyDefinitionManager.Static.GetVoxelMaterialDefinition(material)?.MinedOre;
    }

    public static void Clear()
    {
        common = null;
        bulk = null;
    }

    /// <summary>Whether a find is what the miner wants: the ore it names, or with none named any deposit ore, not a
    /// common one (<see cref="FieldRules.CommonOres"/>: stone, ice, a modded planet's ground), mined only when named.</summary>
    public static bool Wanted(string ore, string wanted)
    {
        if (string.IsNullOrEmpty(ore))
            return false;
        if (string.IsNullOrEmpty(wanted))
        {
            Load();
            return !common.Contains(ore);
        }

        return string.Equals(ore, wanted, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Whether an ore is only ever bulk rock (<see cref="FieldRules.BulkOres"/>), not worth a report.</summary>
    public static bool IsBulk(string ore)
    {
        Load();
        return bulk.Contains(ore);
    }

    private static void Load()
    {
        if (common != null)
            return;
        var materials = MyDefinitionManager.Static.GetVoxelMaterialDefinitions().Select(m => new KeyValuePair<string, bool>(m.MinedOre, m.IsRare)).ToList();
        common = FieldRules.CommonOres(materials);
        bulk = FieldRules.BulkOres(materials);
        common.Add("Stone"); // the game's own name for rock without a material
        bulk.Add("Stone");
    }

    /// <summary>
    /// Every rock cell within <paramref name="radius"/> of <paramref name="from"/>, at the level of detail
    /// <paramref name="lod"/> (cells of 2^lod m): its centre and ore. <paramref name="visit"/> returns false to stop.
    /// </summary>
    public static void Scan(MyPlanet planet, Vector3D from, double radius, int lod, Func<Vector3D, string, bool> visit)
    {
        if (planet?.Storage == null)
            return;
        var box = new BoundingBoxD(from - radius, from + radius);
        if (!planet.GetContainedVoxelCoords(ref box, out var min, out var max))
            return;
        min >>= lod;
        max >>= lod;
        var data = new MyStorageData();
        data.Resize(min, max);
        planet.Storage.ReadRange(data, MyStorageDataTypeFlags.ContentAndMaterial, lod, min, max);
        double cell = 1 << lod;
        double r2 = radius * radius;
        var size = max - min + 1;
        for (int z = 0; z < size.Z; z++)
        {
            for (int y = 0; y < size.Y; y++)
            {
                for (int x = 0; x < size.X; x++)
                {
                    var p = new Vector3I(x, y, z);
                    int i = data.ComputeLinear(ref p);
                    if (data.Content(i) < Solid)
                        continue;
                    var at = CellCentre(planet, min + p, lod, cell);
                    if (Vector3D.DistanceSquared(at, from) > r2)
                        continue;
                    if (!visit(at, OreOf(data.Material(i))))
                        return;
                }
            }
        }
    }

    /// <summary>The nearest cell of a wanted ore (<see cref="Wanted"/>) within <paramref name="radius"/> that passes
    /// <paramref name="allowed"/>; false with none.</summary>
    public static bool TryFindOre(MyPlanet planet, Vector3D from, double radius, string wanted, Func<Vector3D, bool> allowed, out Vector3D found, out string ore)
    {
        var best = Vector3D.Zero;
        string bestOre = null;
        double bestDistance = double.MaxValue;
        Scan(planet, from, radius, 0, (at, o) =>
        {
            if (!Wanted(o, wanted))
                return true;
            double d = Vector3D.DistanceSquared(at, from);
            if (d < bestDistance && allowed(at))
            {
                bestDistance = d;
                best = at;
                bestOre = o;
            }

            return true;
        });
        found = best;
        ore = bestOre;
        return bestOre != null;
    }

    /// <summary>The nearest cell of each ore (not stone) within <paramref name="radius"/>, for a scout's report. At
    /// <paramref name="lod"/> 0 (1 m cells) a small deposit isn't blurred into the rock round it.</summary>
    public static Dictionary<string, Vector3D> OresNear(MyPlanet planet, Vector3D from, double radius, int lod)
    {
        var nearest = new Dictionary<string, Vector3D>();
        var distances = new Dictionary<string, double>();
        Scan(planet, from, radius, lod, (at, ore) =>
        {
            if (string.IsNullOrEmpty(ore) || IsBulk(ore))
                return true;
            double d = Vector3D.DistanceSquared(at, from);
            if (!distances.TryGetValue(ore, out var best) || d < best)
            {
                distances[ore] = d;
                nearest[ore] = at;
            }

            return true;
        });
        return nearest;
    }

    /// <summary>The ore of the voxel nearest <paramref name="at"/> when it is still rock, else null.</summary>
    public static string RockAt(MyPlanet planet, Vector3D at)
    {
        if (planet?.Storage == null)
            return null;
        var nearest = at + 0.5; // GetContainedVoxelCoords floors; the voxel sample nearest is half a metre up each axis
        var box = new BoundingBoxD(nearest, nearest);
        if (!planet.GetContainedVoxelCoords(ref box, out var min, out _))
            return null;
        var data = new MyStorageData();
        data.Resize(min, min);
        planet.Storage.ReadRange(data, MyStorageDataTypeFlags.ContentAndMaterial, 0, min, min);
        return data.Content(0) < Solid ? null : OreOf(data.Material(0)) ?? "Stone";
    }

    /// <summary>Where a voxel's value is sampled: the planet's corner plus its coordinate, with no half-voxel offset
    /// (MyVoxelCoordSystems.VoxelCoordToWorldPosition); a coarser level's voxel is taken at the middle of the ones it
    /// covers. A drill's cut-out clears the voxels whose sample points it covers, so diggers aim at these.</summary>
    /// <summary>The content (0 to 255) of the voxel nearest <paramref name="at"/>, for traces.</summary>
    public static int ContentAt(MyPlanet planet, Vector3D at)
    {
        if (planet?.Storage == null)
            return -1;
        var nearest = at + 0.5;
        var box = new BoundingBoxD(nearest, nearest);
        if (!planet.GetContainedVoxelCoords(ref box, out var min, out _))
            return -1;
        var data = new MyStorageData();
        data.Resize(min, min);
        planet.Storage.ReadRange(data, MyStorageDataTypeFlags.Content, 0, min, min);
        return data.Content(0);
    }

    private static Vector3D CellCentre(MyPlanet planet, Vector3I lodCoord, int lod, double cell)
    {
        var voxel = (lodCoord << lod) - planet.StorageMin;
        return planet.PositionLeftBottomCorner + new Vector3D(voxel.X, voxel.Y, voxel.Z) + ((cell - 1) * 0.5);
    }
}
