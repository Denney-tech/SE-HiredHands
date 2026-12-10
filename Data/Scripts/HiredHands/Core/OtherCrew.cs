namespace HiredHands.Core
{
	/// <summary>Whose a character is, when it isn't a player's or ours (<see cref="OtherCrewRules"/>).</summary>
	public enum OtherCrew
	{
		/// <summary>A player, one of our crew, or no character at all.</summary>
		None,
		LivingCrews,
		ControllableCrew,
		AiEnabled,

		/// <summary>Any other bot: no Steam id, not ours.</summary>
		Bot,
	}
}
