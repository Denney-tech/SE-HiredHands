namespace HiredHands.Core
{
	public enum RequestKind
	{
		None = 0,

		/// <summary>Send me my faction's roster, in the context of this spawn block.</summary>
		RosterQuery = 1,
		Assign = 2,
		Recall = 3,
		Dismiss = 4,
		SetAppearance = 5,

		/// <summary>Tick or untick "Crew: weld projection" on the projector <c>BlockId</c> (<c>Flag</c>).</summary>
		SetWeldOrder = 6,

		/// <summary>Send me the projectors my faction has ordered welded (for the checkboxes).</summary>
		WeldOrderQuery = 7,

		/// <summary>Ask my faction's quartermasters for supplies (<c>/hh supply</c>).</summary>
		SupplyRequest = 8,

		/// <summary>Make the block <c>BlockId</c> (a bed or cryo pod) crew member <c>CrewId</c>'s bed.</summary>
		AssignBed = 9,

		/// <summary>Take crew member <c>CrewId</c>'s bed away.</summary>
		ClearBed = 10,

		/// <summary>Put crew member <c>CrewId</c> on watch <c>Watch</c> (0-2).</summary>
		SetWatch = 11,

		/// <summary>Send me the "Crew: Name (post)" lines for my faction's blocks.</summary>
		PostsQuery = 12,

		/// <summary>Take crew member <c>CrewId</c> into my squad: I lead it.</summary>
		JoinSquad = 13,

		/// <summary>Stand crew member <c>CrewId</c> down from my squad (empty: the whole squad): back to its post.</summary>
		StandDown = 14,

		/// <summary>Give my squad the order <c>Order</c>: Attack takes the target entity <c>BlockId</c>, Hold holds
		/// where I stand.</summary>
		SquadOrder = 15,

		/// <summary>Tell me who is in my squad and what they're doing (<c>/hh squad</c>).</summary>
		SquadStatus = 16,

		/// <summary>Crew member <c>CrewId</c> leads an escort for me (Phase 7b): it recruits its own members.</summary>
		Escort = 17,

		/// <summary>Stand my whole escort down (<c>/hh standdown escort</c>).</summary>
		StandDownEscort = 18,

		/// <summary>Fly or drive to the point <c>X</c>, <c>Y</c>, <c>Z</c> (named <c>Name</c>) at <c>Speed</c> m/s (0: the
		/// tier's limit), Phase 8. <c>CrewId</c> names the pilot (the pilot panel); empty means the pilot of the vehicle I
		/// sit aboard (<c>/hh fly</c>).</summary>
		Fly = 19,

		/// <summary>Call off the flight of pilot <c>CrewId</c> (empty: the pilot of the vehicle I sit aboard).</summary>
		StopFlight = 20,

		/// <summary>My squad gets out of its vehicles, pilots too (<c>/hh disembark</c>).</summary>
		Disembark = 21,

		/// <summary>Posted pilot <c>CrewId</c> crews its vehicle in my escort.</summary>
		EscortVehicle = 22,

		/// <summary>Miner <c>CrewId</c> digs ore <c>Name</c> (a MinedOre name; empty: none set) near its post (field jobs).</summary>
		SetOre = 23,

		/// <summary>Chef <c>CrewId</c> cooks meal <c>Name</c> (<see cref="Cooking.MealName"/>; empty: the menu). With no
		/// <c>CrewId</c>, every chef of mine posted on the grid group of <c>BlockId</c> (<c>/hh cook</c>, aimed).</summary>
		SetMeal = 24,

		/// <summary>Farmer <c>CrewId</c> plants crop <c>Name</c> (a produce name; empty: balanced). With no
		/// <c>CrewId</c>, every farmer of mine posted on the grid group of <c>BlockId</c> (<c>/hh plant</c>, aimed).</summary>
		SetCrop = 25,

		/// <summary>A broker's authority or lists (Phase 14): <c>Name</c> is the chat command without "/hh " ("broker
		/// buying auto", "want iron ingot", "sell ice keep 100"). <c>CrewId</c> names the broker (the crew screen); empty
		/// means every broker in my squad.</summary>
		Broker = 26,

		/// <summary>The leader's answer to the deals my squad's brokers proposed (<c>/hh deal yes|no</c>): <c>Flag</c>
		/// is yes. With <c>CrewId</c>, the answer to that crew member's deal alone (a clicked prompt), or with <c>Name</c>
		/// "raise" to its raise alone (Phase 15); <c>Proposal</c> names the deal answered, and a stale answer is refused.</summary>
		DealAnswer = 27,

		/// <summary>I pressed Use on the character <c>BlockId</c>: if it is my faction's crew member, send me a
		/// <see cref="CrewContact"/> for the quick menu.</summary>
		Interact = 28,

		/// <summary><c>/hh ledger</c> (Phase 15): my faction's crew ledger, today and yesterday.</summary>
		Ledger = 29,
	}
}
