using System;
using System.Collections.Generic;
using System.Reflection;
using Sandbox.Game.AI;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.World;
using Sandbox.ModAPI;
using SpaceEngineers.Game.SessionComponents;

namespace Shared.Crew;

/// <summary>
/// The world's hazards reach crew as they reach players (Phase 11). The game's hazard component
/// (MyHazardExposureComponent) applies its sources (solar, planetary, weather and block radiation, weather damage)
/// only to online human players, each player and source every 100 frames. This runs the same sources on every crew
/// body at the same rate, with the game's own checks and effect: a source that respects shelter skips a body in an
/// airtight room or a pressurized cockpit (CanBeAffected), the exposure is scaled to the 100 frames, exposures below
/// the component's threshold are ignored, and Apply raises radiation (minding immunity) or does the damage.
/// </summary>
public static class CrewHazards
{
    private const int IntervalFrames = 100;

    private static readonly FieldInfo ThresholdField =
        typeof(MyHazardExposureComponent).GetField("m_exposureLowerThreshold", BindingFlags.Instance | BindingFlags.NonPublic);

    private static readonly List<IMyHazardSource> Sources = new();

    private static int frame;

    public static void Update()
    {
        if (++frame < IntervalFrames)
            return;
        frame = 0;
        var session = MySession.Static;
        var bots = MyAIComponent.Static?.Bots;
        if (session == null || !session.Ready || !session.IsServer || bots == null || !session.Settings.EnableRadiation)
            return;
        var component = session.GetComponent<MyHazardExposureComponent>();
        if (component == null)
            return;
        component.GetCurrentlyProcessedSources(Sources);
        if (Sources.Count == 0)
            return;
        float threshold = ThresholdField?.GetValue(component) is float t ? t : 0f;

        foreach (var pair in bots.GetAllBots())
        {
            if (pair.Value.BotActions is not HiredHandsCrewActions crew || crew.Body is not MyCharacter body || body.IsDead || body.MarkedForClose
                || body.StatComp is not IMyHazardReceiver receiver)
                continue;
            foreach (var source in Sources)
            {
                if (!source.IgnoresSheltering && !receiver.CanBeAffected())
                    continue;
                float exposure = source.GetCurrentExposure(receiver);
                if (exposure == 0f)
                    continue;
                if (source.IsExposureScalingNeeded)
                    exposure *= IntervalFrames / 60f;
                if (Math.Abs(exposure) >= threshold)
                    receiver.Apply(exposure, source.StatId, source.DamageType);
            }
        }

        Sources.Clear();
    }
}
