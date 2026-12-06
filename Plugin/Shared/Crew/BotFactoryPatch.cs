using System.Reflection;
using HarmonyLib;
using Sandbox.Game.AI;
using Shared.Plugin;

namespace Shared.Crew;

/// <summary>
/// The game registers bot behaviours from the assemblies of the plugins in <c>MyPlugins.Plugins</c>
/// (<c>MyBotFactoryBase..ctor</c>). Pulsar and Magnetar put only their own loader there, never the plugins they load,
/// so this postfix hands the factory our assembly the same way. The factory is built in <c>MyAIComponent.LoadData</c>,
/// before saved bots are recreated, so restored crew find their behaviour too.
/// </summary>
[HarmonyPatch(typeof(MyBotFactoryBase), MethodType.Constructor)]
public static class BotFactoryPatch
{
    private static readonly MethodInfo LoadBotData = AccessTools.Method(typeof(MyBotFactoryBase), "LoadBotData");

    // ReSharper disable once UnusedMember.Local
    private static void Postfix(MyBotFactoryBase __instance)
    {
        LoadBotData.Invoke(__instance, new object[] { typeof(HiredHandsCrewActions).Assembly });
        Common.Logger.Info($"Registered the {HiredHandsCrewActions.BehaviorType} bot behaviour");
        if (AstronautTargets.Problem != null)
            Common.Logger.Error($"Game member {AstronautTargets.Problem} not found; crew cannot walk to their posts (game updated?)");
    }
}
