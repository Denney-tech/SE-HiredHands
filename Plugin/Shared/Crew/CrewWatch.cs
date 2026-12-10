using System;
using Sandbox.Game.AI;
using Sandbox.Game.World;
using Shared.Plugin;

namespace Shared.Crew;

/// <summary>Samples every crew bot on the server about twice a second: its movement
/// (<see cref="HiredHandsCrewActions.WatchMovement"/>), its surplus before standby
/// (<see cref="HiredHandsCrewActions.WatchSurplus"/>), its field job (<see cref="HiredHandsCrewActions.WatchField"/>) and its
/// needs (<see cref="HiredHandsCrewActions.WatchNeeds"/>); every 100 frames the world's hazards reach crew bodies
/// (<see cref="CrewHazards"/>).</summary>
public static class CrewWatch
{
    private const int IntervalFrames = 30;

    private static int frame;

    public static void Update()
    {
        try
        {
            CrewHazards.Update();
        }
        catch (Exception e)
        {
            Common.Logger.Error(e, "Crew hazards failed");
        }

        if (++frame < IntervalFrames)
            return;
        frame = 0;

        var session = MySession.Static;
        var bots = MyAIComponent.Static?.Bots;
        if (session == null || !session.Ready || !session.IsServer || bots == null)
            return;

        double now = session.ElapsedPlayTime.TotalSeconds;
        try
        {
            EscortWatch.Update(now);
        }
        catch (Exception e)
        {
            Common.Logger.Error(e, "Escort watch failed");
        }

        try
        {
            BrokerWatch.Update(now);
        }
        catch (Exception e)
        {
            Common.Logger.Error(e, "Broker watch failed");
        }

        try
        {
            OrderWatch.Update(now);
        }
        catch (Exception e)
        {
            Common.Logger.Error(e, "Order watch failed");
        }

        try
        {
            PurseWatch.Update(now);
        }
        catch (Exception e)
        {
            Common.Logger.Error(e, "Purse watch failed");
        }

        try
        {
            ModNeedsWatch.Update(now);
        }
        catch (Exception e)
        {
            Common.Logger.Error(e, "iSurvival's needs list failed");
        }

        foreach (var pair in bots.GetAllBots())
        {
            if (pair.Value.BotActions is not HiredHandsCrewActions crew)
                continue;
            try
            {
                crew.WatchMovement(now);
                crew.WatchSurplus();
                crew.WatchWaiting();
                crew.WatchResearch();
                crew.WatchEscort();
                crew.WatchField(now);
                crew.WatchNeeds(now);
            }
            catch (Exception e)
            {
                Common.Logger.Error(e, "Crew watch failed");
            }
        }
    }
}
