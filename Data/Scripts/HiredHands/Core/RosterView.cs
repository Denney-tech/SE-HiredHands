using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>Server to client: one faction's roster, seen from one spawn block.</summary>
	public class RosterView
	{
		public long FactionId;
		public string FactionTag = string.Empty;
		public long BlockId;
		public long GridId;
		public string GridName = string.Empty;

		/// <summary>Empty when crew can be assigned at the block, otherwise why not.</summary>
		public string BlockProblem = string.Empty;

		/// <summary>What the block is to crew: a bed, or which roles' post it can be (<see cref="PostRules"/>).</summary>
		public PostKind BlockKind;
		public int FactionCap;
		public int GridCap;

		/// <summary>Whether the requester may assign, recall, dismiss and restyle.</summary>
		public bool CanManage;

		/// <summary>The identity of the player looking (squads are theirs or someone else's).</summary>
		public long ViewerIdentityId;

		/// <summary>The squad size limit (Settings' MaxSquadSize; 0: no squads).</summary>
		public int MaxSquad;

		/// <summary>Squad leaders' and escorted players' names, by identity.</summary>
		public Dictionary<long, string> LeaderNames = new Dictionary<long, string>();

		/// <summary>Each role's per-grid limit, by role number (0: the role isn't posted to grids).</summary>
		public List<int> RoleGridCaps = new List<int>();

		public List<CrewRecord> Records = new List<CrewRecord>();

		/// <summary>Each crew member's tier and role as the world's settings name them ("Veteran Mercenary"), by id.</summary>
		public Dictionary<string, string> Titles = new Dictionary<string, string>();

		/// <summary>The crew besides brokers who order supplies for their base (chefs, quartermasters and the farmer tier
		/// that plans; <see cref="Procurement.Orders(CrewRole, bool)"/>), by record id.</summary>
		public HashSet<string> Orderers = new HashSet<string>();

		/// <summary>The names of the crew's posts and beds, by block id.</summary>
		public Dictionary<long, string> BlockNames = new Dictionary<long, string>();

		/// <summary>Wages (Phase 15): whether they are on; each crew member's daily wage and the days of experience its
		/// next tier needs (0: none above it), by record id; the faction's ledger and memorial, one line each.</summary>
		public bool Wages;

		public Dictionary<string, int> Pay = new Dictionary<string, int>();

		public Dictionary<string, int> NextTierDays = new Dictionary<string, int>();

		public List<string> LedgerLines = new List<string>();

		public List<string> MemorialLines = new List<string>();

		/// <summary>The model health band of each crew member's tier, by record id.</summary>
		public Dictionary<string, HealthBand> Bands = new Dictionary<string, HealthBand>();

		/// <summary>The crew member's band; any health when the server sent none.</summary>
		public HealthBand BandOf(string crewId)
		{
			HealthBand band;
			return crewId != null && Bands.TryGetValue(crewId, out band) ? band : new HealthBand(0, 0);
		}

		/// <summary>How many of the roster are in the viewer's squad.</summary>
		public int SquadSize()
		{
			int n = 0;
			foreach (var r in Records)
			{
				if (r.InSquad && r.LeaderIdentityId == ViewerIdentityId)
					n++;
			}

			return n;
		}

		/// <summary>The viewer's escort leader, or null when they have no escort.</summary>
		public CrewRecord EscortLeader()
		{
			foreach (var r in Records)
			{
				if (r.VipIdentityId == ViewerIdentityId && r.EscortRank == EscortRank.Leader)
					return r;
			}

			return null;
		}

		/// <summary>A squad leader's name; "another player" when the server sent none.</summary>
		public string LeaderName(long identity)
		{
			string name;
			return LeaderNames.TryGetValue(identity, out name) && !string.IsNullOrEmpty(name) ? name : "another player";
		}

		/// <summary>The role's per-grid limit; a role the server didn't send has none beyond the grid's.</summary>
		public int RoleGridCap(CrewRole role)
		{
			int i = (int)role;
			return i >= 0 && i < RoleGridCaps.Count ? RoleGridCaps[i] : int.MaxValue;
		}
	}
}
