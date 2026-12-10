namespace HiredHands.Core
{
	/// <summary>
	/// What the server plugin needs to know about one deployed crew member: who it is, what it does and what it should
	/// be doing right now. The mod owns this and republishes it whenever it changes; the plugin's bot actions only read
	/// it. Posts and beds are recorded here by block entity id, not by block ownership: no vanilla bed, desk or couch
	/// can have an owner (they have no Computer component), user decision 2026-11-22.
	/// </summary>
	public class Assignment
	{
		/// <summary>The bot's current identity. It changes with every deployment, so the plugin keys on it.</summary>
		public long IdentityId;

		/// <summary>The roster record's stable id, for events the plugin reports back.</summary>
		public string CrewId = string.Empty;

		public CrewRole Role;

		/// <summary>Index into the role's tier list in Settings.xml.</summary>
		public int Tier;

		/// <summary>The grid the crew member is posted to; 0 while it is in a squad.</summary>
		public long GridId;

		/// <summary>What the routine says to do now (Duty, Meal, Lounge, Sleep); empty means Duty.</summary>
		public string Activity = string.Empty;

		/// <summary>The squad leader's identity; 0 when the crew member is posted to a grid.</summary>
		public long LeaderIdentityId;

		public SquadOrder Order;

		/// <summary>World position to hold, used by <see cref="SquadOrder.Hold"/>.</summary>
		public double HoldX;

		public double HoldY;

		public double HoldZ;

		/// <summary>Entity the leader ordered attacked, used by <see cref="SquadOrder.Attack"/>: a character, a block
		/// with an entity of its own, or a grid (its block nearest the member).</summary>
		public long TargetEntityId;

		/// <summary>The order before an Attack, which the member goes back to once the target is down
		/// (<see cref="SquadRules.Effective"/>); appended protocol field.</summary>
		public SquadOrder ResumeOrder;

		/// <summary>The block the crew member works at (any terminal block, a seat included); 0 for none.</summary>
		public long PostId;

		/// <summary>The crew member's bed (a cryo chamber block, which every vanilla bed is); 0 for none.</summary>
		public long BedId;

		/// <summary>The tier's values from Settings.xml, so the plugin needs no settings of its own (appended fields): the
		/// role's tool (an engineer's welder item), what it carries (a medic's medkits, a quartermaster's jobs per
		/// trip), a pilot's speed limit, and the share of health below which crew count as injured. 0 or empty: the
		/// plugin's own default.</summary>
		public string Tool = string.Empty;

		public int Carry;

		public int MaxSpeed;

		public int InjuredPercent;

		/// <summary>Escorts (Phase 7b; appended fields): the player escorted, the member's rank, its patrol and its place
		/// in that patrol of <see cref="PatrolCount"/>.</summary>
		public long VipIdentityId;

		public EscortRank EscortRank;

		public EscortPatrol Patrol;

		public int PatrolIndex;

		public int PatrolCount;

		/// <summary>A pilot that must be at its helm (post) whatever the routine says: it has a flight order, or crews its
		/// vehicle for an escort (Phase 8; appended field).</summary>
		public bool AtHelm;

		/// <summary>Field jobs (appended fields): the ore to dig (empty: what is at the work point), the area's radius in
		/// metres around the work point (a squad's hold point, a posted miner's post grid), the grid whose cargo takes
		/// the haul (the leader's vehicle, a posted miner's grid; 0: the nearest faction cargo in the area), and the
		/// tier's second tool (an engineer's grinder).</summary>
		public string Ore = string.Empty;

		public int WorkRadius;

		public long HaulGridId;

		public string FieldTool = string.Empty;

		/// <summary>Survival (Phase 11; appended fields): the thresholds of Settings' Survival, the personal kit of
		/// Settings' Kit, and the levels the body starts with (empty: its definition's own; applied once per body).</summary>
		public SurvivalSettings Survival = new SurvivalSettings();

		public KitSettings Kit = new KitSettings();

		public string Vitals = string.Empty;

		/// <summary>A chef's work (Phase 12; appended fields): its own meal (empty: the menu), the stock per crew member
		/// fed, its cooking speed at a kitchen (percent of a Food Processor's), and whether it plans the menu.</summary>
		public string Meal = string.Empty;

		public int MealsPerCrew;

		public int CookSpeedPercent = 100;

		public bool Plans;

		/// <summary>A farmer's work (Phase 13; appended fields): its own crop (empty: balanced), how many plots it tends,
		/// how fast they grow (percent of the game's pace) and the produce it adds per harvest. <see cref="Plans"/>: it
		/// plans crops and makes seeds.</summary>
		public string Crop = string.Empty;

		public int Plots;

		public int GrowthPercent = 100;

		public int BonusYield;

		/// <summary>A farmer's hunting and gathering: a multiple of what a player gets from a bush or a kill.</summary>
		public int ForageMultiplier = 1;

		/// <summary>A broker's work (Phase 14; appended fields): its authority (<see cref="BrokerAuthority.Encode"/>), wish
		/// and sell lists (<see cref="TradeLists"/>), haggling and contract bonus percent, and how many visited stations it
		/// compares prices with (-1: all). <see cref="Plans"/>: it arranges private deals.</summary>
		public string Authority = string.Empty;

		public string Wants = string.Empty;

		public string Sells = string.Empty;

		public int HagglePercent;

		public int ContractBonusPercent;

		public int StationsCompared;

		/// <summary>Remote orders (<see cref="Settings.DeliveryFeePercent"/> and the rest), for anyone who orders.</summary>
		public int DeliveryFeePercent = Procurement.FeePercent;

		public int DeliveryFeePerKm = Procurement.FeePerKm;

		public int DeliveryBaseSeconds = Procurement.BaseSeconds;

		public int DeliveryKmPerMinute = Procurement.KmPerMinute;

		/// <summary>Wages (Phase 15; appended fields): whether they are on (crew then order their own kit, and brokers stop
		/// ordering it), the credits the crew member holds, and the next tier's gear it is buying (item ids,
		/// ";"-separated; empty: none now).</summary>
		public bool Wages;

		public long Balance;

		public string Upgrade = string.Empty;

		/// <summary>The number of the last "bought-own" receipt the mod has taken off <see cref="Balance"/> (not saved: the
		/// plugin's receipts start again with the session). Charges with higher numbers are still to come off.</summary>
		public long Settled;

		/// <summary>The treats' subtypes, ","-separated (appended field; empty: <see cref="Morale.DefaultTreats"/>).</summary>
		public string Treats = string.Empty;

		/// <summary>Settings.xml KitchenBlocks, ","-separated (appended field; <see cref="RoutineRules.IsKitchen(string, string)"/>).</summary>
		public string KitchenBlocks = string.Empty;

		public bool InEscort
		{
			get { return VipIdentityId != 0; }
		}

		/// <summary>In a player's squad or escorting a player.</summary>
		public bool InGroup
		{
			get { return InSquad || InEscort; }
		}

		/// <summary>The player it goes with: its squad leader, or the VIP it escorts; 0 for neither.</summary>
		public long GroupLeaderIdentityId
		{
			get { return InSquad ? LeaderIdentityId : VipIdentityId; }
		}

		public bool InSquad
		{
			get { return LeaderIdentityId != 0; }
		}

		public Assignment Clone()
		{
			return (Assignment)MemberwiseClone();
		}
	}
}
