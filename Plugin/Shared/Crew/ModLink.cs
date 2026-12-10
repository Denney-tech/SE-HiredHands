using System;
using HiredHands.Core;
using Sandbox.Game.World;
using Sandbox.ModAPI;
using Shared.Plugin;

namespace Shared.Crew;

/// <summary>
/// The plugin's end of <see cref="PluginProtocol"/>. Mod message handlers belong to a session, so the link
/// registers when a session appears and forgets everything when it goes. The mod sends Hello until it hears an Ack,
/// so it does not matter which side is ready first.
/// </summary>
public static class ModLink
{
    private static MySession registeredSession;
    private static long lastProposal;

    public static bool ModSeen { get; private set; }

    public static void Update()
    {
        var session = MySession.Static;
        if (session == registeredSession)
            return;

        if (registeredSession != null)
            Unregister();

        if (session != null && MyAPIGateway.Utilities != null)
        {
            MyAPIGateway.Utilities.RegisterMessageHandler(PluginProtocol.ToPluginChannel, OnMessage);
            registeredSession = session;
        }
    }

    /// <summary>Proposes a deal to the mod ("deal-offer"), numbered so the answer can name it; returns the number.</summary>
    public static long Propose(long identityId, string text)
    {
        long number = ++lastProposal;
        SendEvent(identityId, Brokerage.ProposeEvent, Brokerage.ProposalDetail(number, text));
        return number;
    }

    public static void SendEvent(long identityId, string eventName, string detail, string listener = "")
    {
        if (registeredSession == null || !ModSeen)
            return;
        MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToModChannel, PluginProtocol.Event(identityId, eventName, detail, listener));
    }

    /// <summary>An amount for the faction's ledger (Phase 15), from the faction's own account; costs are negative. The
    /// faction is named, so it is booked even when the crew member is gone by the time the mod reads it.</summary>
    public static void Book(long identityId, long factionId, LedgerCategory category, long amount)
    {
        if (amount != 0)
            SendEvent(identityId, Ledger.Event, Ledger.EventDetail(category, amount, factionId));
    }

    /// <summary>A crew body's levels, for its record (every 30 s, when the mod asks, and as the body goes).</summary>
    public static void SendVitals(long identityId, Vitals vitals)
    {
        if (registeredSession == null || !ModSeen)
            return;
        MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToModChannel, PluginProtocol.VitalsReport(identityId, vitals));
    }

    private static void Unregister()
    {
        try
        {
            MyAPIGateway.Utilities?.UnregisterMessageHandler(PluginProtocol.ToPluginChannel, OnMessage);
        }
        catch (Exception e)
        {
            Common.Logger.Warning($"Unregistering the mod link failed: {e.Message}");
        }

        registeredSession = null;
        ModSeen = false;
        CrewRegistry.Clear();
        BrokerWatch.Clear();
        OrderWatch.Clear();
        PurseWatch.Clear();
        KitItems.Clear();
        CrewTools.Clear();
        FieldVoxels.Clear();
        ModNeedsWatch.Clear();
        OwnershipPass.Reset();
        Patches.WelderPatches.Clear();
        DoorControls.Clear();
        Patches.ModelPatches.Clear();
    }

    private static void OnMessage(object payload)
    {
        var message = PluginProtocol.Parse(payload);
        switch (message.Kind)
        {
            case PluginMessageKind.Hello:
                if (!ModSeen)
                    Common.Logger.Info($"Hired Hands mod found (protocol {message.ProtocolVersion}, plugin speaks {PluginProtocol.Version})");
                ModSeen = true;
                MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToModChannel, PluginProtocol.Ack(PluginVersion, Patches.BotRemovalPatches.RangeMeters, Patches.ModelPatches.Patched));
                break;
            case PluginMessageKind.SpawnModel:
                Patches.ModelPatches.Pick(message.BotSubtype, message.Model);
                break;
            case PluginMessageKind.Assign:
                CrewRegistry.Set(message.Assignment);
                break;
            case PluginMessageKind.Forget:
                CrewRegistry.Remove(message.IdentityId);
                break;
            case PluginMessageKind.WeldOrder:
                if (message.Ordered)
                    CrewRegistry.WeldOrders.Add(message.ProjectorId);
                else
                    CrewRegistry.WeldOrders.Remove(message.ProjectorId);
                break;
            case PluginMessageKind.CrewIdentity:
                CrewRegistry.CrewIdentities.Add(message.IdentityId);
                break;
            case PluginMessageKind.SupplyRequest:
                CrewRegistry.SupplyRequests.Ask(message.IdentityId, Sandbox.Game.World.MySession.Static?.ElapsedPlayTime.TotalSeconds ?? 0);
                break;
            case PluginMessageKind.DealAnswer:
                BrokerWatch.Answer(message.IdentityId, message.Ordered, message.Proposal);
                OrderWatch.Answer(message.IdentityId, message.Ordered, message.Proposal);
                break;
            case PluginMessageKind.AirRequest:
                // Answered at once: the mod reads the answer as soon as its request returns.
                MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToModChannel, PluginProtocol.AirReport(message.Request,
                    HiredHandsCrewActions.AirAt(new VRageMath.Vector3D(message.X, message.Y, message.Z),
                        Sandbox.Game.Entities.MyEntities.GetEntityById(message.SeatId) as Sandbox.Game.Entities.MyCockpit)));
                break;
            case PluginMessageKind.VitalsRequest:
                // Answered at once: the mod reads the answer as soon as its request returns.
                if (MySession.Static?.Players.TryGetIdentity(message.IdentityId)?.Character is Sandbox.Game.Entities.Character.MyCharacter body && !body.IsDead
                    && body.StatComp != null)
                    SendVitals(message.IdentityId, HiredHandsCrewActions.ReadVitals(body));
                break;
        }
    }

    private static string PluginVersion => typeof(ModLink).Assembly.GetName().Version?.ToString() ?? "0";
}
