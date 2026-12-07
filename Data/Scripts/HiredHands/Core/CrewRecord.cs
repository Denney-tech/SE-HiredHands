namespace HiredHands.Core
{
	/// <summary>Where a crew member is in its life. Death removes the record, so there is no Dead state.</summary>
	public enum CrewState
	{
		/// <summary>On the faction roster as a bodiless member, assigned to no grid.</summary>
		Reserve = 0,

		/// <summary>Assigned to a grid and present there as a live bot in the grid's squad.</summary>
		Deployed = 1,

		/// <summary>Assigned to a grid but without a body (the game removed it, or the world loaded without it).
		/// On the roster as a bodiless member until a faction member comes near and it redeploys.</summary>
		Standby = 2,
	}

	/// <summary>
	/// One hired crew member, as the server keeps it. The id and name never change; the identity does, because a
	/// bot can join a grid's squad only when it spawns, so every deployment is a new body with a new identity,
	/// and the bodiless roster member in between is a third one.
	/// </summary>
	public class CrewRecord
	{
		public string Id = string.Empty;
		public string Name = string.Empty;
		public long FactionId;
		public CrewState State;

		/// <summary>The faction member that stands for this crew member now: the bodiless placeholder in Reserve
		/// and Standby, the bot's own identity when Deployed. 0 while none has been created yet.</summary>
		public long IdentityId;

		/// <summary>The bot's character entity while Deployed, else 0.</summary>
		public long CharacterId;

		/// <summary>Assignment, kept through Standby. 0 in Reserve.</summary>
		public long GridId;
		public long SpawnBlockId;
		public string GridName = string.Empty;

		/// <summary>Character definition name to wear, rolled at hire from the tier's Models (the owner may change
		/// it); empty: one is rolled at the next spawn, else the bot definition's own models.</summary>
		public string Model = string.Empty;

		/// <summary>The vanilla skin set the crew member wears, rolled once from the tier's Skins and kept;
		/// <see cref="Looks.NoSkin"/> for none, empty when not rolled yet (records saved before skins).</summary>
		public string Skin = string.Empty;

		/// <summary>Suit colour as plain HSV in [0,1]; only used when <see cref="HasColor"/>, otherwise the bot
		/// wears its faction's colour.</summary>
		public bool HasColor;
		public float Hue;
		public float Saturation;
		public float Value;

		public int Price;
		public string HiredFrom = string.Empty;

		/// <summary>Session play time in whole seconds when hired.</summary>
		public long HiredAtSeconds;

		public CrewRole Role;

		/// <summary>Index into the role's tiers in Settings.xml.</summary>
		public int Tier;

		/// <summary>Which of the three watches the routine puts it on (0-2; the player picks it, user 2026-11-26).</summary>
		public int Watch;

		/// <summary>The block it works at and the bed it sleeps in (block entity ids; 0 for none). Recorded here, not
		/// by block ownership (user decision 2026-11-22).</summary>
		public long PostId;
		public long BedId;

		/// <summary>The squad leader's identity while in a squad, else 0; then the squad order and its details.</summary>
		public long LeaderIdentityId;
		public SquadOrder Order;
		public SquadOrder ResumeOrder;
		public double HoldX;
		public double HoldY;
		public double HoldZ;
		public long TargetEntityId;

		/// <summary>Holding where it stood because its leader is gone (logged off, dead or over
		/// <see cref="SquadRules.WaitMeters"/> away): it follows again when the leader is back (user, 2026-11-27).</summary>
		public bool Waiting;

		/// <summary>Whether it has had a body since it was hired: the first deployment is at a medical room, later
		/// ones at its bed when it has one (<see cref="SpawnRules"/>).</summary>
		public bool HasDeployed;

		/// <summary>The player this crew member escorts (Phase 7b), or 0. Set on the leader, its members and leaderless
		/// members alike.</summary>
		public long VipIdentityId;

		public EscortRank EscortRank;

		/// <summary>A member's leader, by record id: crew identities change on every deployment.</summary>
		public string EscortLeaderId = string.Empty;

		/// <summary>The patrol the leader put it in, and its place among that patrol's members (spacing the perimeter).</summary>
		public EscortPatrol Patrol;

		public int PatrolIndex;

		public int PatrolCount;

		/// <summary>A pilot's flight order (Phase 8): flying or driving its vehicle to the point, at the speed (m/s), named
		/// for the radio (a GPS marker's name). Kept through standby: the flight goes on without the pilot's body (user,
		/// 2026-11-27).</summary>
		public bool Flying;

		public double FlyX;

		public double FlyY;

		public double FlyZ;

		public string FlyName = string.Empty;

		public int FlySpeed;

		/// <summary>The ore a Miner digs at its post (a MinedOre name; empty: whatever is nearest), set on the crew screen
		/// or by <c>/hh mine &lt;ore&gt;</c> (record field 45).</summary>
		public string Ore = string.Empty;

		/// <summary>The ore the squad's Mine order asked for; empty: what the leader aimed at (record field 46).</summary>
		public string FieldOre = string.Empty;

		/// <summary>The body's levels when last reported (<see cref="Core.Vitals.Encode"/>; Phase 11): kept through
		/// standby, so the next body starts where this one left off. Empty: a new hire.</summary>
		public string Vitals = string.Empty;

		/// <summary>The meal a Chef cooks (<see cref="Cooking.MealName"/>; empty: the menu), set on the crew screen or by
		/// <c>/hh cook &lt;meal&gt;</c> (record field 48; Phase 12).</summary>
		public string Meal = string.Empty;

		/// <summary>The crop a Farmer plants (<see cref="Farming"/>; a produce name; empty: balanced), set on the crew
		/// screen or by <c>/hh plant &lt;crop&gt;</c> (record field 49; Phase 13).</summary>
		public string Crop = string.Empty;

		/// <summary>A Broker's authority (<see cref="BrokerAuthority.Encode"/>; empty: all off), its wish list and its
		/// sell list (<see cref="TradeLists"/>), set by <c>/hh broker</c>, <c>/hh want</c> and <c>/hh sell</c> (record
		/// fields 50-52; Phase 14).</summary>
		public string Authority = string.Empty;

		public string Wants = string.Empty;

		public string Sells = string.Empty;

		/// <summary>Wages (Phase 15; record fields 53-60): the credits it holds, the wages the faction owes it, its morale
		/// (<see cref="Core.Morale"/>, 0-100), the days in a row it ended unhappy enough to quit, whether it has given
		/// notice, its experience in tenths of a day (<see cref="Promotion"/>), the next tier's gear it has bought (item
		/// ids, ";"-separated) and the day before which it won't ask for a raise again.</summary>
		public long Balance;

		public long Owed;

		public int Morale = Core.Morale.Start;

		public int LowDays;

		public bool Notice;

		public int Experience;

		public string Gear = string.Empty;

		public long RaiseAfterDay;

		public bool InSquad
		{
			get { return LeaderIdentityId != 0; }
		}

		public bool InEscort
		{
			get { return VipIdentityId != 0; }
		}

		/// <summary>In a player's squad or escorting a player: out with them, not at a post.</summary>
		public bool InGroup
		{
			get { return InSquad || InEscort; }
		}

		/// <summary>The player it goes with: its squad leader, or the VIP it escorts; 0 for neither.</summary>
		public long GroupLeaderIdentityId
		{
			get { return InSquad ? LeaderIdentityId : VipIdentityId; }
		}

		/// <summary>A posted pilot crewing its vehicle for an escort: in the escort, still at its post (its helm).</summary>
		public bool IsEscortVehicle
		{
			get { return EscortRank == EscortRank.Vehicle; }
		}

		public bool IsAssigned
		{
			get { return State != CrewState.Reserve; }
		}

		/// <summary>Takes the flight order away.</summary>
		public void Land()
		{
			Flying = false;
			FlyName = string.Empty;
			FlySpeed = 0;
		}

		public CrewRecord Clone()
		{
			return (CrewRecord)MemberwiseClone();
		}
	}
}
