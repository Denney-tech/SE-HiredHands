using System;
using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;

namespace HiredHands.Game.Server
{
	/// <summary>The server's handling of one player's request (or the scenario hook's on their behalf).</summary>
	public partial class ServerCore
	{
		/// <summary>One request from the player with this identity; <paramref name="sender"/> 0 is the scenario hook,
		/// whose replies go to the log.</summary>
		private void HandleRequest(Request q, long identity, ulong sender)
		{
			var faction = MyAPIGateway.Session.Factions.TryGetPlayerFaction(identity);
			if (q.Kind == RequestKind.SetWeldOrder || q.Kind == RequestKind.WeldOrderQuery)
			{
				m_projections.OnRequest(q, sender, identity, faction); // checks the faction itself (Rules.WeldOrderProblem)
				return;
			}

			if (q.Kind == RequestKind.SupplyRequest)
			{
				var problem = Rules.SupplyRequestProblem(FactionOps.IsPlayerFaction(faction), m_plugin.Handshake.Ready);
				if (problem == null)
					m_plugin.RequestSupply(identity);
				Reply(sender, problem ?? "Your faction's quartermasters on or near your grid will bring magazines for your guns, and medkits, powerkits and food, up to 2 each.");
				return;
			}

			if (!FactionOps.IsPlayerFaction(faction))
			{
				Reply(sender, "You need to be in a player faction to employ crew.");
				return;
			}

			if (q.Kind == RequestKind.PostsQuery)
			{
				SendPosts(sender, faction.FactionId);
				return;
			}

			m_factions.RefreshIdentities();
			bool mayManage = !m_settings.ManageLeadersOnly || FactionOps.IsLeader(faction, identity);
			var r = m_roster.Get(q.CrewId);
			switch (q.Kind)
			{
				case RequestKind.RosterQuery:
					break;
				case RequestKind.Assign:
					HandleAssign(sender, faction, mayManage, r, q.BlockId, q.Watch);
					break;
				case RequestKind.Recall:
				{
					string p = Rules.RecallProblem(r, faction.FactionId, mayManage);
					if (p != null)
					{
						Reply(sender, p);
						break;
					}

					if (r.State == CrewState.Standby)
					{
						ClearAssignment(r);
						BroadcastPosts(faction.FactionId);
					}
					else
					{
						m_recallRequested.Add(r.Id);
						Reconcile(r);
					}

					Reply(sender, r.State == CrewState.Reserve ? r.Name + " is back in reserve." : "Could not recall " + r.Name + " right now.");
					break;
				}

				case RequestKind.Dismiss:
				{
					string p = Rules.DismissProblem(r, faction.FactionId, mayManage);
					if (p != null)
					{
						Reply(sender, p);
						break;
					}

					FactionOps.Kick(faction, r.IdentityId);
					m_plugin.Forget(r.IdentityId);
					m_roster.Remove(r.Id);
					BroadcastPosts(faction.FactionId);
					NotifyFaction(faction.FactionId, r.Name + " was dismissed and has left the faction.");
					Log.Info("Dismissed " + r.Name + " (" + faction.Tag + ").");
					break;
				}

				case RequestKind.SetAppearance:
					HandleAppearance(sender, faction, mayManage, r, q);
					break;
				case RequestKind.AssignBed:
					HandleBed(sender, faction, mayManage, r, q.BlockId);
					break;
				case RequestKind.ClearBed:
				{
					string p = Rules.ClearBedProblem(r, faction.FactionId, mayManage);
					if (p == null)
					{
						r.BedId = 0;
						Publish(r);
						BroadcastPosts(faction.FactionId);
					}

					Reply(sender, p ?? r.Name + " has no bed now and sleeps on the floor at their post.");
					break;
				}

				case RequestKind.JoinSquad:
					HandleJoinSquad(sender, faction, mayManage, r, identity);
					break;
				case RequestKind.StandDown:
					HandleStandDown(sender, faction, string.IsNullOrEmpty(q.CrewId) ? null : r, identity, !string.IsNullOrEmpty(q.CrewId));
					break;
				case RequestKind.Escort:
					HandleEscort(sender, faction, mayManage, r, identity);
					break;
				case RequestKind.StandDownEscort:
					HandleStandDownEscort(sender, faction, identity);
					break;
				case RequestKind.SquadOrder:
					HandleSquadOrder(sender, faction, identity, q);
					return;
				case RequestKind.SquadStatus:
					HandleSquadStatus(sender, faction, identity);
					return;
				case RequestKind.Fly:
					HandleFly(sender, faction, mayManage, string.IsNullOrEmpty(q.CrewId) ? null : r, identity, q);
					if (string.IsNullOrEmpty(q.CrewId))
						return;
					break;
				case RequestKind.StopFlight:
					HandleStopFlight(sender, faction, mayManage, string.IsNullOrEmpty(q.CrewId) ? null : r, identity);
					if (string.IsNullOrEmpty(q.CrewId))
						return;
					break;
				case RequestKind.Disembark:
					HandleDisembark(sender, faction, identity);
					return;
				case RequestKind.EscortVehicle:
					HandleEscortVehicle(sender, faction, mayManage, r, identity);
					break;
				case RequestKind.SetOre:
					HandleSetOre(sender, faction, mayManage, r, q);
					break;
				case RequestKind.SetMeal:
					if (string.IsNullOrEmpty(q.CrewId))
					{
						SetPostedMeal(sender, faction, mayManage, q);
						return;
					}

					Reply(sender, SetMeal(faction, mayManage, r, q.Name));
					break;
				case RequestKind.SetCrop:
					if (string.IsNullOrEmpty(q.CrewId))
					{
						SetPostedCrop(sender, faction, mayManage, q);
						return;
					}

					Reply(sender, SetCrop(faction, mayManage, r, q.Name));
					break;
				case RequestKind.Broker:
					HandleBroker(sender, faction, mayManage, r, identity, q);
					if (string.IsNullOrEmpty(q.CrewId))
						return;
					break;
				case RequestKind.DealAnswer:
					if (!string.IsNullOrEmpty(q.CrewId) && r == null)
					{
						Reply(sender, "That deal has closed.");
						return;
					}

					if (r != null && q.Name == DealPrompts.RaiseKind)
						AnswerNamedRaise(sender, faction, mayManage, identity, q.Flag, r);
					else
						HandleDealAnswer(sender, faction, mayManage, identity, q.Flag, r, q.Proposal);
					return;
				case RequestKind.Interact:
					HandleInteract(sender, faction, mayManage, identity, q.BlockId);
					return;
				case RequestKind.Ledger:
					SendLedger(sender, faction);
					return;
				case RequestKind.SetWatch:
				{
					string p = Rules.WatchProblem(r, faction.FactionId, mayManage, q.Watch);
					if (p == null)
					{
						r.Watch = q.Watch;
						Publish(r);
					}

					Reply(sender, p ?? r.Name + " is on watch " + (q.Watch + 1) + " now.");
					break;
				}
			}

			SendView(sender, faction, identity, q.BlockId);
		}

		/// <summary>Why a player may not take this offer right now, or null. Used by the contract gate and on completion.</summary>
	}
}
