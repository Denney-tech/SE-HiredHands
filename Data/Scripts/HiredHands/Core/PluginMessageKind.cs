namespace HiredHands.Core
{
	public enum PluginMessageKind
	{
		Unknown = 0,

		/// <summary>Mod to plugin: are you there, and which protocol do you speak?</summary>
		Hello,

		/// <summary>Plugin to mod: the answer to Hello.</summary>
		Ack,

		/// <summary>Mod to plugin: add or replace one crew member's assignment.</summary>
		Assign,

		/// <summary>Mod to plugin: drop one crew member's assignment.</summary>
		Forget,

		/// <summary>Plugin to mod: something a crew member did that the mod reports or acts on.</summary>
		Event,

		/// <summary>Mod to plugin: crew may, or may no longer, weld one projector's projection.</summary>
		WeldOrder,

		/// <summary>Mod to plugin: an identity Hired Hands used for crew.</summary>
		CrewIdentity,

		/// <summary>Mod to plugin: a player asked their faction's quartermasters for supplies.</summary>
		SupplyRequest,
		/// <summary>Mod to plugin: report this crew member's levels now (before a despawn).</summary>
		VitalsRequest,
		/// <summary>Plugin to mod: a crew member's levels (<see cref="Vitals"/>), every 30 s and when asked.</summary>
		Vitals,

		/// <summary>Mod to plugin: the leader's answer to a broker's proposed deal (<see cref="PluginMessage.Ordered"/>:
		/// yes).</summary>
		DealAnswer,

		/// <summary>Mod to plugin: how much air is there to breathe at a point (before a helmetless crew member spawns
		/// there, or is posted)? Answered at once.</summary>
		AirRequest,

		/// <summary>Plugin to mod: the answer to an AirRequest (<see cref="PluginMessage.Air"/>).</summary>
		Air,

		/// <summary>Mod to plugin: the next bot sampled from a bot definition wears this model (or clear the pick).</summary>
		SpawnModel,
	}
}
