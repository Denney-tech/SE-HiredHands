using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.ModAPI;

namespace HiredHands.Game.Server
{
	/// <summary>Brokers (Phase 14): their authority and lists, set by chat or the crew screen, the ordering of the chefs,
	/// quartermasters and top farmers who order for their base, and the answers to the deals they propose.</summary>
	public partial class ServerCore
	{
		private const string BrokerHelp = "Try /hh broker buying auto, /hh broker contracts ask, /hh broker cap 20000 or /hh broker off. "
			+ "Categories: buying, selling, deliveries, acquisitions, ship hauling, combat, escort, find, repair, salvage; levels: off, ask, auto.";

		/// <summary>How long a proposed deal waits for an answer, in ticks (the plugin's 2 minutes).</summary>
		private const int DealAnswerTicks = 120 * 60;

		/// <summary>The deals crew have proposed and nobody has answered yet: when, by the crew member's identity.</summary>
		private readonly Dictionary<long, int> m_openDeals = new Dictionary<long, int>();

		/// <summary>The number of each open deal (<see cref="Brokerage.ProposalDetail"/>), by the crew member's identity:
		/// answers name it, so a late answer never settles a newer deal.</summary>
		private readonly Dictionary<long, long> m_openProposals = new Dictionary<long, long>();

		/// <summary><c>/hh broker</c>, <c>/hh want</c>, <c>/hh sell</c>: for the crew member named (the crew screen),
		/// else every broker in the sender's squad, else the brokers posted on the grid the sender aims at.</summary>
		private void HandleBroker(ulong sender, IMyFaction faction, bool mayManage, CrewRecord named, long identity, Request q)
		{
			var brokers = !string.IsNullOrEmpty(q.CrewId) ? new List<CrewRecord> { named }
				: SquadOf(faction.FactionId, identity).Where(b => b.Role == CrewRole.Broker).ToList();
			if (brokers.Count == 0 && string.IsNullOrEmpty(q.CrewId))
			{
				var grid = AimedGrid(q.BlockId);
				if (grid != null)
				{
					var grids = new List<IMyCubeGrid>();
					MyAPIGateway.GridGroups.GetGroup(grid, GridLinkTypeEnum.Mechanical, grids);
					var ids = new HashSet<long>(grids.Select(g => g.EntityId));
					ids.Add(grid.EntityId);
					brokers = Brokerage.PostedBrokers(m_roster.All, faction.FactionId, ids);
				}
			}

			if (brokers.Count == 0)
			{
				Reply(sender, "No broker is in your squad or posted where you aim. Take one into your squad from the crew screen (Crew button on any of your blocks), or aim at its post's grid.");
				return;
			}

			var known = ItemNames.Known();
			var replies = new List<string>();
			foreach (var b in brokers)
			{
				string p = b.Role == CrewRole.Broker ? Rules.BrokerProblem(b, faction.FactionId, mayManage)
					: Rules.OrderProblem(b, faction.FactionId, mayManage, Procurement.Orders(b.Role, m_settings.Tier(b.Role, b.Tier).Plans));
				replies.Add(p ?? b.Name + ": " + ApplyBroker(b, q.Name, known));
			}

			Reply(sender, string.Join(" ", replies));
		}

		/// <summary>Changes the crew member's authority or a broker's list as the words say; the reply either way. Crew
		/// who order without being brokers have only the authority.</summary>
		private string ApplyBroker(CrewRecord b, string words, IList<KeyValuePair<string, string>> known)
		{
			string rest;
			string reply;
			if (ChatCommands.TryParseWord(words, ChatCommands.Broker, out rest))
			{
				var a = BrokerAuthority.Parse(b.Authority);
				reply = Brokerage.Apply(a, rest);
				if (reply == null)
					return BrokerHelp;
				b.Authority = a.Encode();
			}
			else if (b.Role != CrewRole.Broker)
			{
				return "Only brokers keep wish and sell lists.";
			}
			else if (ChatCommands.TryParseWord(words, ChatCommands.Want, out rest))
			{
				var wants = TradeLists.ParseWants(b.Wants);
				reply = Brokerage.ApplyWants(wants, rest, known);
				b.Wants = TradeLists.EncodeWants(wants);
			}
			else if (ChatCommands.TryParseWord(words, ChatCommands.Sell, out rest))
			{
				var sells = TradeLists.ParseSells(b.Sells);
				reply = Brokerage.ApplySells(sells, rest, known);
				b.Sells = TradeLists.EncodeSells(sells);
			}
			else
			{
				return BrokerHelp;
			}

			Publish(b);
			return reply;
		}

		/// <summary>
		/// <c>/hh deal yes|no</c>: passed to the plugin for every broker in the sender's squad with a deal waiting. With
		/// none, a faction manager answers the oldest deal a crew member at a base proposed (user, 2026-12-06: any faction
		/// manager), and with no such deal the oldest open raise the sender may answer (Phase 15). A clicked prompt names
		/// its crew member (<paramref name="named"/>) and the proposal (<paramref name="proposal"/>), and the answer goes
		/// to that deal alone while it is still open (a raise's prompt is answered by <see cref="AnswerNamedRaise"/>).
		/// </summary>
		private void HandleDealAnswer(ulong sender, IMyFaction faction, bool mayManage, long identity, bool yes, CrewRecord named, long proposal)
		{
			if (!m_plugin.Handshake.Ready)
			{
				if (named == null && AnswerOldestRaise(sender, faction, mayManage, identity, yes))
					return;
				Reply(sender, "Brokers need the Hired Hands server plugin, which this server doesn't run.");
				return;
			}

			if (named != null)
			{
				AnswerNamedDeal(sender, faction, mayManage, identity, yes, named, proposal);
				return;
			}

			// Only brokers in the squad with a deal waiting take the answer; with none, it may be for a base deal or a raise.
			var brokers = SquadOf(faction.FactionId, identity).Where(b => b.Role == CrewRole.Broker && b.IdentityId != 0 && DealOpen(b.IdentityId)).ToList();
			if (brokers.Count > 0)
			{
				foreach (var b in brokers)
					PassAnswer(b.IdentityId, yes);

				return;
			}

			CrewRecord oldest = null;
			int since = int.MaxValue;
			foreach (var r in m_roster.ForFaction(faction.FactionId))
			{
				int at;
				if (r.IdentityId != 0 && !r.InGroup && mayManage && m_openDeals.TryGetValue(r.IdentityId, out at) && m_tick - at <= DealAnswerTicks && at < since)
				{
					oldest = r;
					since = at;
				}
			}

			if (oldest == null && AnswerOldestRaise(sender, faction, mayManage, identity, yes))
				return;
			if (oldest == null)
			{
				string none = mayManage ? "No broker is in your squad, and nobody at your bases is waiting for an answer."
					: "Nobody in your squad is waiting for an answer; only your faction's leaders answer for the crew at your bases.";
				Reply(sender, none);
				return;
			}

			PassAnswer(oldest.IdentityId, yes);
			Reply(sender, "Passed your " + (yes ? "yes" : "no") + " to " + oldest.Name + ".");
		}

		/// <summary>A clicked prompt's answer: the crew member must be in the sender's squad, or at a base and the sender
		/// one who manages crew; and the deal clicked must still be the one open.</summary>
		private void AnswerNamedDeal(ulong sender, IMyFaction faction, bool mayManage, long identity, bool yes, CrewRecord r, long proposal)
		{
			string p = null;
			if (r.FactionId != faction.FactionId || r.IdentityId == 0)
				p = "That crew member isn't yours.";
			else if (r.InGroup ? r.GroupLeaderIdentityId != identity : !mayManage)
				p = r.InGroup ? r.Name + " answers to the leader of their squad." : "Only your faction's leaders answer for the crew at your bases.";
			else if (!DealOpen(r.IdentityId) || (proposal != 0 && proposal != ProposalOf(r.IdentityId)))
				p = "That deal has closed.";
			if (p != null)
			{
				Reply(sender, p);
				return;
			}

			PassAnswer(r.IdentityId, yes);
		}

		/// <summary>Passes the answer to the crew member's open deal to the plugin, naming the proposal, and closes it here.</summary>
		private void PassAnswer(long identityId, bool yes)
		{
			long number = ProposalOf(identityId);
			m_openDeals.Remove(identityId);
			m_openProposals.Remove(identityId);
			m_plugin.AnswerDeal(identityId, yes, number);
		}

		/// <summary>The number of the crew member's open deal; 0 when unknown.</summary>
		private long ProposalOf(long identityId)
		{
			long number;
			return m_openProposals.TryGetValue(identityId, out number) ? number : 0;
		}

		/// <summary>Whether a deal the crew member proposed is still waiting (proposed in the last 2 minutes, not closed).</summary>
		private bool DealOpen(long identityId)
		{
			int at;
			return m_openDeals.TryGetValue(identityId, out at) && m_tick - at <= DealAnswerTicks;
		}

		/// <summary>A clicked raise prompt's answer: the raise must still be open, and the sender may answer for the crew
		/// member as for its deals.</summary>
		private void AnswerNamedRaise(ulong sender, IMyFaction faction, bool mayManage, long identity, bool yes, CrewRecord r)
		{
			int closes;
			string p = null;
			if (!m_raises.TryGetValue(r.Id, out closes) || m_tick >= closes)
				p = "That raise has closed.";
			else if (r.FactionId != faction.FactionId)
				p = "That crew member isn't yours.";
			else if (r.InGroup ? r.GroupLeaderIdentityId != identity : !mayManage)
				p = r.InGroup ? r.Name + " answers to the leader of their squad." : "Only your faction's leaders answer for the crew at your bases.";
			if (p != null)
			{
				Reply(sender, p);
				return;
			}

			AnswerRaise(sender, r, yes);
		}

		/// <summary><c>/hh deal yes|no</c> with no deal waiting: the answer to the raise asked first that the sender may
		/// answer (its squad's leader, or for crew at a base one who manages crew). False when there is none.</summary>
		private bool AnswerOldestRaise(ulong sender, IMyFaction faction, bool mayManage, long identity, bool yes)
		{
			CrewRecord first = null;
			int closes = int.MaxValue;
			foreach (var kv in m_raises)
			{
				var r = m_roster.Get(kv.Key);
				if (r == null || kv.Value <= m_tick || r.FactionId != faction.FactionId || (r.InGroup ? r.GroupLeaderIdentityId != identity : !mayManage))
					continue;
				if (kv.Value < closes)
				{
					first = r;
					closes = kv.Value;
				}
			}

			if (first == null)
				return false;
			AnswerRaise(sender, first, yes);
			return true;
		}

		/// <summary>Keeps track of the deals crew propose, for answers from a base (<see cref="HandleDealAnswer"/>),
		/// and shows or withdraws their prompts.</summary>
		private void NoteDeal(PluginMessage e)
		{
			bool proposed = e.EventName == Brokerage.ProposeEvent;
			bool closed = e.EventName == Brokerage.DeclinedEvent || e.EventName == Brokerage.BoughtEvent || e.EventName == Brokerage.SoldEvent
				|| e.EventName == Brokerage.ArrangedEvent || e.EventName == Brokerage.ContractTakenEvent || e.EventName == Procurement.OrderedEvent;
			if (!proposed && !closed)
				return;
			long number = 0;
			if (proposed)
			{
				// The radio and the prompt say only the text.
				string text;
				Brokerage.ReadProposal(e.Detail, out number, out text);
				e.Detail = text;
				m_openDeals[e.IdentityId] = m_tick;
				m_openProposals[e.IdentityId] = number;
			}
			else
			{
				number = ProposalOf(e.IdentityId);
				m_openDeals.Remove(e.IdentityId);
				m_openProposals.Remove(e.IdentityId);
			}

			var r = m_roster.FindByIdentity(e.IdentityId);
			if (r == null)
				return;
			if (proposed)
				SendDealPrompt(r, e.Detail, string.Empty, number);
			else
				SendDealClosed(r, string.Empty, number);
		}
	}
}
