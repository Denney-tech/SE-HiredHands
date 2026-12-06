using System;
using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.Definitions;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;

namespace HiredHands.Game.Server
{
	/// <summary>
	/// The server's side of projection weld orders (<see cref="WeldOrders"/>): the projector checkbox's requests, each
	/// order's lifetime (checked every second), the orders the plugin's engineers may weld, and the one-time prompt
	/// an engineer sends about an unordered projection, spoken as a radio line.
	/// </summary>
	public sealed class ProjectionDesk
	{
		public const string File = "WeldOrders.txt";

		private const int CheckInterval = 60;

		private readonly WeldOrders m_orders = new WeldOrders();
		private readonly PluginLink m_plugin;

		/// <summary>Speaks a radio line: faction, author, text, and the block it is spoken from.</summary>
		private readonly Action<IMyFaction, string, string, IMyCubeBlock> m_speak;

		private readonly List<IMyPlayer> m_players = new List<IMyPlayer>();
		private int m_nextCheck = CheckInterval;

		public ProjectionDesk(PluginLink plugin, Action<IMyFaction, string, string, IMyCubeBlock> speak)
		{
			m_plugin = plugin;
			m_speak = speak;
		}

		public void Load(string text)
		{
			m_orders.ReadAll(text);
			foreach (var o in m_orders.All)
				m_plugin.SetWeldOrder(o.ProjectorId, true);
		}

		public string Save()
		{
			return m_orders.WriteAll();
		}

		/// <summary>Handles <see cref="RequestKind.SetWeldOrder"/> and <see cref="RequestKind.WeldOrderQuery"/>.</summary>
		public void OnRequest(Request q, ulong sender, long identity, IMyFaction faction)
		{
			if (q.Kind == RequestKind.WeldOrderQuery)
			{
				Net.SendToClient(sender, MessageCodec.EncodeWeldOrders(Ids()));
				return;
			}

			var projector = MyAPIGateway.Entities.GetEntityById(q.BlockId) as IMyProjector;
			if (!q.Flag)
			{
				var old = m_orders.Get(q.BlockId);
				if (old != null && projector != null && HasAccess(projector, identity))
				{
					End(old, projector, null);
					Reply(sender, "Crew stopped building the projection on " + projector.CustomName + ".");
				}

				Broadcast();
				return;
			}

			bool inFaction = FactionOps.IsPlayerFaction(faction);
			bool access = projector != null && HasAccess(projector, identity);
			bool weldable = projector != null && AllowsWelding(projector);
			string problem = Rules.WeldOrderProblem(inFaction, projector != null, access, weldable, Projecting(projector));
			if (problem != null)
			{
				Reply(sender, problem);
				Broadcast(); // puts the sender's checkbox back
				return;
			}

			var order = new WeldOrder { ProjectorId = projector.EntityId, OrderedBy = identity, Blueprint = BlueprintOf(projector) };
			m_orders.Set(order);
			m_plugin.SetWeldOrder(order.ProjectorId, true);
			string text = "Crew engineers will build " + order.Blueprint + " from " + projector.CustomName + ", one block at a time. " +
				"The new blocks belong to the projector's owner.";
			Reply(sender, text);
			Log.Info("Weld order: " + order.Blueprint + " on " + projector.CustomName + " (" + projector.EntityId + ").");
			Broadcast();
		}

		/// <summary>Ends orders whose projection finished, went away or changed blueprint.</summary>
		public void Update(int tick)
		{
			if (tick < m_nextCheck || m_orders.Count == 0)
				return;
			m_nextCheck = tick + CheckInterval;
			bool changed = false;
			foreach (var o in new List<WeldOrder>(m_orders.All))
			{
				var projector = MyAPIGateway.Entities.GetEntityById(o.ProjectorId) as IMyProjector;
				bool projecting = Projecting(projector);
				string reason = WeldOrders.EndReason(o, projecting, projecting ? projector.RemainingBlocks : 0, projecting ? BlueprintOf(projector) : string.Empty);
				if (reason == null)
					continue;
				End(o, projector, reason);
				changed = true;
			}

			if (changed)
				Broadcast();
		}

		/// <summary>An engineer could weld an unordered projection: says so once per projector per blueprint.</summary>
		public void OnPrompt(PluginMessage e, CrewRecord speaker)
		{
			long projectorId;
			string blueprint, projectorName;
			if (speaker == null || !WeldOrders.TryParsePromptDetail(e.Detail, out projectorId, out blueprint, out projectorName))
				return;
			var projector = MyAPIGateway.Entities.GetEntityById(projectorId) as IMyProjector;
			var faction = MyAPIGateway.Session.Factions.TryGetFactionById(speaker.FactionId);
			if (projector == null || faction == null || !m_orders.ShouldPrompt(projectorId, blueprint))
				return;
			m_speak(faction, Announcements.Author(faction.Tag, speaker.Name), WeldOrders.PromptText(projector.CustomName, blueprint), projector);
		}

		private static bool Projecting(IMyProjector projector)
		{
			return projector != null && !projector.MarkedForClose && projector.IsWorking && projector.IsProjecting && projector.ProjectedGrid != null;
		}

		private static string BlueprintOf(IMyProjector projector)
		{
			return WeldOrders.Blueprint(projector.ProjectedGrid.DisplayName, projector.TotalBlocks);
		}

		private static bool HasAccess(IMyProjector projector, long identity)
		{
			var relation = projector.GetUserRelationToOwner(identity);
			return relation == MyRelationsBetweenPlayerAndBlock.Owner || relation == MyRelationsBetweenPlayerAndBlock.FactionShare;
		}

		/// <summary>Holo tables and other scaling projectors can't have their projections welded.</summary>
		private static bool AllowsWelding(IMyProjector projector)
		{
			var definition = MyDefinitionManager.Static.GetCubeBlockDefinition(projector.BlockDefinition) as MyProjectorDefinition;
			return definition == null || (definition.AllowWelding && !definition.AllowScaling);
		}

		private static void Reply(ulong steamId, string text)
		{
			Net.SendToClient(steamId, MessageCodec.EncodeNotice(text));
		}

		private void End(WeldOrder o, IMyProjector projector, string reason)
		{
			m_orders.Remove(o.ProjectorId);
			m_plugin.SetWeldOrder(o.ProjectorId, false);
			if (projector == null)
				m_orders.Forget(o.ProjectorId);
			string name = projector != null ? projector.CustomName : "The projector";
			string text = WeldOrders.EndText(reason, name, o.Blueprint);
			if (text != null)
				ServerCore.NotifyIdentity(o.OrderedBy, text);
			Log.Info("Weld order ended (" + (reason ?? "unticked") + "): " + o.Blueprint + " on " + name + ".");
		}

		private List<long> Ids()
		{
			var ids = new List<long>();
			foreach (var o in m_orders.All)
				ids.Add(o.ProjectorId);
			return ids;
		}

		/// <summary>Sends every player the ordered projectors, for their checkboxes.</summary>
		private void Broadcast()
		{
			string encoded = MessageCodec.EncodeWeldOrders(Ids());
			m_players.Clear();
			MyAPIGateway.Players.GetPlayers(m_players);
			foreach (var p in m_players)
			{
				if (!p.IsBot)
					Net.SendToClient(p.SteamUserId, encoded);
			}

			m_players.Clear();
		}
	}
}
