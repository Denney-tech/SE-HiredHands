using System;
using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.ModAPI;
using Sandbox.ModAPI.Contracts;
using VRage.Game;
using VRage.Game.ModAPI;

namespace HiredHands.Game.Server
{
	/// <summary>
	/// Hiring through the vanilla contract screen at NPC economy stations.
	/// <para>Each offer is a custom contract whose collateral is the fee, so the game's own screen shows the price
	/// and refuses a player who cannot pay. When a player accepts, the game takes the collateral; on the next tick
	/// the mod finishes the contract (which refunds the collateral, as finishing always does) and then charges the
	/// fee itself, so the player pays exactly once and sees the contract complete rather than fail.</para>
	/// </summary>
	public class HireOffers
	{
		public const string ContractSubtype = "HiredHands_Hire";

		private readonly ServerCore m_server;
		private readonly List<Offer> m_offers = new List<Offer>();
		private readonly List<PendingHire> m_pending = new List<PendingHire>();
		private readonly Random m_rng = new Random();
		private MyDefinitionId m_contractDef;
		/// <summary>The hook our current one hands other contracts to (restored on unload).</summary>
		private Func<long, long, MyActivationCustomResults> m_previousCanActivate;

		/// <summary>Our installed hook (<see cref="Wrap"/>).</summary>
		private Func<long, long, MyActivationCustomResults> m_canActivate;
		private bool m_started;

		/// <summary>Whether another mod's replacing our hook was logged.</summary>
		private bool m_toldReplaced;

		public HireOffers(ServerCore server)
		{
			m_server = server;
		}

		public IEnumerable<Offer> Offers
		{
			get { return m_offers; }
		}

		public void Load(string storedText)
		{
			m_offers.Clear();
			m_offers.AddRange(Offer.ReadAll(storedText));
		}

		public void Start()
		{
			if (!MyDefinitionId.TryParse("MyObjectBuilder_ContractTypeDefinition/" + ContractSubtype, out m_contractDef))
				return;
			var cs = MyAPIGateway.ContractSystem;
			if (cs == null)
			{
				Log.Info("No contract system in this session (economy off?); hiring offers are disabled.");
				return;
			}

			m_previousCanActivate = cs.CustomCanActivateContract;
			m_canActivate = Wrap(m_previousCanActivate);
			cs.CustomCanActivateContract = m_canActivate;
			cs.CustomActivateContract += OnActivate;
			m_started = true;
		}

		public void Unload()
		{
			if (!m_started)
				return;
			var cs = MyAPIGateway.ContractSystem;
			if (cs == null)
				return;
			cs.CustomActivateContract -= OnActivate;
			if (cs.CustomCanActivateContract == m_canActivate)
				cs.CustomCanActivateContract = m_previousCanActivate;
		}

		/// <summary>
		/// Puts our contract hook back if another mod replaced it (mod compatibility, 2026-12-09): a new hook in front of
		/// theirs, handing it other contracts, so both work. Theirs may hand on to our earlier hook, which keeps its own
		/// predecessor, so every hook installed before stays in the chain. Logged once. Runs every minute.
		/// </summary>
		public void GuardHook()
		{
			var cs = m_started ? MyAPIGateway.ContractSystem : null;
			if (cs == null || cs.CustomCanActivateContract == m_canActivate)
				return;
			m_previousCanActivate = cs.CustomCanActivateContract;
			m_canActivate = Wrap(m_previousCanActivate);
			cs.CustomCanActivateContract = m_canActivate;
			if (!m_toldReplaced)
				Log.Info("Another mod replaced the hire contract hook; Hired Hands put its own back and hands other contracts to theirs.");
			m_toldReplaced = true;
		}

		/// <summary>Hires accepted since the last tick: finish the contract, charge the fee, add the crew member.</summary>
		public void ProcessPending()
		{
			if (m_pending.Count == 0)
				return;
			var batch = new List<PendingHire>(m_pending);
			m_pending.Clear();
			foreach (var p in batch)
				CompleteHire(p);
		}

		/// <summary>Drops offers that are gone or taken, then tops every NPC station up to the configured count.</summary>
		public void TopUp(Settings settings)
		{
			if (!m_started)
				return;
			var cs = MyAPIGateway.ContractSystem;
			int rule = Payroll.FeePercent(settings.Wages, settings.HireFeePercent);
			int withdrawn = 0;
			for (int i = m_offers.Count - 1; i >= 0; i--)
			{
				var state = cs.GetContractState(m_offers[i].ContractId);
				if (state != MyCustomContractStateEnum.Inactive)
				{
					m_offers.RemoveAt(i);
				}
				else if (m_offers[i].FeePercent != rule && cs.RemoveContract(m_offers[i].ContractId))
				{
					// Posted under another fee rule (before wages, or with another HireFeePercent): a new offer replaces it.
					m_offers.RemoveAt(i);
					withdrawn++;
				}
			}

			if (withdrawn > 0)
				Log.Info("Withdrew " + withdrawn + " hiring offers posted under another fee rule.");

			if (settings.OffersPerStation <= 0)
				return;
			int added = 0;
			foreach (var faction in MyAPIGateway.Session.Factions.Factions.Values)
			{
				if (!IsHiringFaction(faction))
					continue;
				foreach (var station in faction.Stations)
				{
					int open = 0;
					foreach (var o in m_offers)
					{
						if (o.StationId == station.Id)
							open++;
					}

					for (; open < settings.OffersPerStation && added < 200; open++)
					{
						if (!PostOffer(settings, faction, station))
							break;
						added++;
					}
				}
			}

			if (added > 0)
				Log.Info("Posted " + added + " hiring offers; " + m_offers.Count + " open.");
		}

		private static bool IsHiringFaction(IMyFaction faction)
		{
			return faction != null && faction.Stations.Count > 0 && faction.IsEveryoneNpc() &&
				   faction.FactionType != MyFactionTypes.Pirate && faction.FactionType != MyFactionTypes.PlayerMade;
		}

		/// <summary>Posts one offer of a role and tier picked by their weights (<see cref="OfferPicker"/>); false when
		/// nothing may be offered or the game refused.</summary>
		private bool PostOffer(Settings settings, IMyFaction faction, IMyFactionStation station)
		{
			CrewRole role;
			int tierIndex;
			if (!OfferPicker.TryPick(settings, m_server.PluginReady, m_rng.NextDouble(), m_rng.NextDouble(), out role, out tierIndex))
				return false;
			var tier = settings.Tier(role, tierIndex);
			var offer = new Offer
			{
				StationId = station.Id,
				StationName = faction.Name,
				Name = NameGenerator.NextUnique(m_rng, OfferNameTaken),
				Price = Payroll.HireFee(settings.RollPrice(tier.Price, m_rng), settings.Wages, settings.HireFeePercent),
				Role = role,
				Tier = tierIndex,
				TierName = tier.Name,
				FeePercent = Payroll.FeePercent(settings.Wages, settings.HireFeePercent),
			};
			var contract = new MyContractCustom(m_contractDef, 0, 0, offer.Price, 0, offer.Title(), offer.Description(), 0, 0, null);
			var result = MyAPIGateway.ContractSystem.AddContract(contract, station.Id);
			if (!result.Success)
			{
				Log.Info("Could not post a hiring offer at a station of " + faction.Tag + ".");
				return false;
			}

			offer.ContractId = result.ContractId;
			m_offers.Add(offer);
			return true;
		}

		private bool OfferNameTaken(string name)
		{
			foreach (var o in m_offers)
			{
				if (o.Name == name)
					return true;
			}

			return false;
		}

		private Offer FindOffer(long contractId)
		{
			foreach (var o in m_offers)
			{
				if (o.ContractId == contractId)
					return o;
			}

			return null;
		}

		private bool IsOurs(long contractId)
		{
			if (FindOffer(contractId) != null)
				return true;
			var def = MyAPIGateway.ContractSystem.GetContractDefinitionId(contractId);
			return def.HasValue && def.Value.SubtypeName == ContractSubtype;
		}

		/// <summary>A hook that decides our contracts and hands others to <paramref name="previous"/>, fixed for good. Its
		/// own flag ends a chain that comes back to this same hook instead of looping.</summary>
		private Func<long, long, MyActivationCustomResults> Wrap(Func<long, long, MyActivationCustomResults> previous)
		{
			bool inside = false;
			return (contractId, identityId) =>
			{
				if (inside)
					return MyActivationCustomResults.Success; // a chain back to this hook: the contract isn't ours
				inside = true;
				try
				{
					return CanActivate(contractId, identityId, previous);
				}
				finally
				{
					inside = false;
				}
			};
		}

		private MyActivationCustomResults CanActivate(long contractId, long identityId, Func<long, long, MyActivationCustomResults> previous)
		{
			try
			{
				if (!IsOurs(contractId))
					return previous != null ? previous(contractId, identityId) : MyActivationCustomResults.Success;
				string problem = m_server.HireProblem(identityId, FindOffer(contractId));
				if (problem == null)
					return MyActivationCustomResults.Success;
				ServerCore.NotifyIdentity(identityId, problem);
				return MyActivationCustomResults.Fail_General;
			}
			catch (Exception e)
			{
				Log.Error("CanActivate", e);
				return MyActivationCustomResults.Error_General;
			}
		}

		private void OnActivate(long contractId, long identityId)
		{
			try
			{
				var offer = FindOffer(contractId);
				if (offer == null)
				{
					if (!IsOurs(contractId))
						return;

					// An offer the mod lost track of (state file deleted): honour it at its collateral.
					var c = MyAPIGateway.ContractSystem.GetContractById(contractId);
					offer = new Offer { ContractId = contractId, Name = NameGenerator.Next(m_rng), Price = c != null ? c.Collateral : 0 };
				}

				m_offers.Remove(offer);
				m_pending.Add(new PendingHire { ContractId = contractId, IdentityId = identityId, Offer = offer });
			}
			catch (Exception e)
			{
				Log.Error("OnActivate", e);
			}
		}

		private void CompleteHire(PendingHire p)
		{
			var cs = MyAPIGateway.ContractSystem;

			// Finishing refunds the collateral. If the game will not finish it, the collateral it kept is the fee.
			bool finished = cs.TryFinishCustomContract(p.ContractId);
			if (!finished)
				Log.Info("Hiring contract " + p.ContractId + " did not finish; its collateral stands as the fee.");

			string problem = m_server.HireProblem(p.IdentityId, p.Offer);
			if (problem != null)
			{
				ServerCore.NotifyIdentity(p.IdentityId, problem + (finished ? " Your collateral was returned." : string.Empty));
				return;
			}

			if (finished && p.Offer.Price > 0)
			{
				long balance = 0;
				var player = MyAPIGateway.Players.TryGetIdentityId(p.IdentityId);
				if (player == null || !player.TryGetBalanceInfo(out balance) || balance < p.Offer.Price)
				{
					ServerCore.NotifyIdentity(p.IdentityId, "You could not pay " + p.Offer.Name + "'s fee; nobody was hired.");
					return;
				}

				MyAPIGateway.Players.RequestChangeBalance(p.IdentityId, -p.Offer.Price);
			}

			m_server.AddHire(p.IdentityId, p.Offer);
		}

		private sealed class PendingHire
		{
			public long ContractId;
			public long IdentityId;
			public Offer Offer;
		}
	}
}
