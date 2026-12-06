namespace HiredHands.Core
{
	public enum Decision
	{
		Keep,

		/// <summary>The faction is gone: forget the record (and remove a live body).</summary>
		FactionGone,

		/// <summary>The bot died: death is permanent, remove the record and its identity from the faction.</summary>
		Died,

		/// <summary>A faction leader kicked the crew member through the faction screen: treat it as dismissal.</summary>
		KickedByFaction,

		/// <summary>Reserve or Standby without a roster member: create the bodiless placeholder.</summary>
		CreatePlaceholder,

		/// <summary>The body vanished without dying (the game despawned it); keep the assignment and wait.</summary>
		BodyLostToStandby,

		/// <summary>The body vanished and the post is gone: back to reserve.</summary>
		BodyLostToReserve,

		/// <summary>A recall was asked for: remove the live body and return to reserve.</summary>
		RecallBody,

		/// <summary>The post block or its grid is gone, or no longer the faction's: remove any body, back to reserve.</summary>
		PostGone,

		/// <summary>On standby, post usable, a player is near: spawn the body again.</summary>
		Redeploy,

		/// <summary>The bed block is gone or no longer the faction's: forget the bed (sleep falls back to the floor).</summary>
		BedGone,
		/// <summary>The squad's leader left the faction: stand the member down (back to its post, else reserve).</summary>
		SquadStandDown,
		/// <summary>The leader is gone (logged off, dead, too far): hold where it stands and wait.</summary>
		SquadWait,
		/// <summary>The leader is back: a waiting member follows again.</summary>
		SquadResume,
	}
}
