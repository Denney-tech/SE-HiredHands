using System;
using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.Game.Entities;
using Sandbox.Game.GameSystems;
using Sandbox.Game.World;
using Sandbox.ModAPI;
using Shared.Plugin;
using VRage;
using VRageMath;

namespace Shared.Crew;

/// <summary>
/// The Water Mod's API (<see cref="WaterRules"/>, mod compatibility 2026-12-09), which it sends once from its
/// BeforeStart as other mods' API does: the listener goes up as the session starts loading. Without the mod nothing
/// is under water and nothing too deep.
/// </summary>
internal static class WaterLink
{
    private static bool listening;

    private static Func<Vector3D, MyPlanet, bool> isUnderwater;

    private static Func<Vector3D, MyPlanet, float?> depth;

    private static Func<Vector3D, MyPlanet> closestWater;

    /// <summary>A planet's water: its material's density and the buoyancy (GetPhysicsData).</summary>
    private static Func<MyPlanet, MyTuple<float, float>> physics;

    /// <summary>Whether the Water Mod's API arrived this session.</summary>
    public static bool Present => isUnderwater != null;

    /// <summary>All of its API as it arrived (the scenarios make water with it), or null.</summary>
    internal static Dictionary<string, Delegate> Api { get; private set; }

    /// <summary>Subscribes to the session's start of loading and its unloading (once, from
    /// <see cref="Patches.PatchHelpers.Configure"/>).</summary>
    public static void Init()
    {
        MySession.OnLoading += Listen;
        MySession.OnUnloading += Clear;
    }

    /// <summary>Whether a point is under the water.</summary>
    public static bool Underwater(Vector3D at)
    {
        if (isUnderwater == null)
            return false;
        try
        {
            return isUnderwater(at, null);
        }
        catch (Exception e)
        {
            Common.Logger.Warning($"The Water Mod's IsUnderwater failed: {e.Message}");
            isUnderwater = null;
            return false;
        }
    }

    /// <summary>Whether a walk's goal lies deeper than a body should go (<see cref="WaterRules.TooDeep"/>).</summary>
    public static bool TooDeep(Vector3D at)
    {
        if (depth == null)
            return false;
        float? d;
        try
        {
            d = depth(at, null);
        }
        catch (Exception e)
        {
            Common.Logger.Warning($"The Water Mod's GetDepth failed: {e.Message}");
            depth = null;
            return false;
        }

        // Its depth is negative below the surface; its pressure goes by the water's own density.
        return d is float f && f < 0 && WaterRules.TooDeep(-f, MyGravityProviderSystem.CalculateNaturalGravityInPoint(at).Length(), DensityAt(at));
    }

    /// <summary>The density of the water nearest a point (kg/m3), or water's when the API can't tell.</summary>
    private static double DensityAt(Vector3D at)
    {
        try
        {
            var planet = closestWater?.Invoke(at);
            return planet != null && physics != null ? physics(planet).Item1 : WaterRules.Density;
        }
        catch (Exception e)
        {
            Common.Logger.Warning($"The Water Mod's water density failed: {e.Message}");
            physics = null;
            return WaterRules.Density;
        }
    }

    /// <summary>Where a head is for a body standing at <paramref name="feet"/>: up against the planet's gravity.</summary>
    public static Vector3D Head(Vector3D feet)
    {
        var g = MyGravityProviderSystem.CalculateNaturalGravityInPoint(feet);
        return g.LengthSquared() < 1e-6f ? feet : feet - (Vector3D.Normalize(g) * WaterRules.HeadMeters);
    }

    private static void Listen()
    {
        Clear();
        if (MyAPIGateway.Utilities == null)
            return;
        MyAPIGateway.Utilities.RegisterMessageHandler(WaterRules.Channel, OnApi);
        listening = true;
    }

    private static void Clear()
    {
        if (listening)
        {
            try
            {
                MyAPIGateway.Utilities?.UnregisterMessageHandler(WaterRules.Channel, OnApi);
            }
            catch (Exception e)
            {
                Common.Logger.Warning($"Unregistering the Water Mod's API channel failed: {e.Message}");
            }
        }

        listening = false;
        isUnderwater = null;
        depth = null;
        closestWater = null;
        physics = null;
        Api = null;
    }

    private static void OnApi(object payload)
    {
        if (payload is not Dictionary<string, Delegate> api)
            return;
        bool verified = api.TryGetValue("VerifyVersion", out var verify) && verify is Func<int, string, bool> v && v(WaterRules.ApiVersion, "Hired Hands");
        if (!verified)
        {
            Common.Logger.Warning($"The Water Mod's API refused version {WaterRules.ApiVersion}: crew ignore its water.");
            return;
        }

        Api = api;
        isUnderwater = api.TryGetValue("IsUnderwater", out var u) ? u as Func<Vector3D, MyPlanet, bool> : null;
        depth = api.TryGetValue("GetDepth", out var d) ? d as Func<Vector3D, MyPlanet, float?> : null;
        closestWater = api.TryGetValue("GetClosestWater", out var cw) ? cw as Func<Vector3D, MyPlanet> : null;
        physics = api.TryGetValue("GetPhysicsData", out var ph) ? ph as Func<MyPlanet, MyTuple<float, float>> : null;
        Common.Logger.Info($"The Water Mod's API arrived: {(isUnderwater != null ? "IsUnderwater" : "no IsUnderwater")}, {(depth != null ? "GetDepth" : "no GetDepth")}.");
    }
}
