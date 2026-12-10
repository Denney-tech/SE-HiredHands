namespace HiredHands.Core
{
	/// <summary>One decoded message. Only the fields of its kind are filled.</summary>
	public class PluginMessage
	{
		public PluginMessageKind Kind;
		public int ProtocolVersion;
		public string PluginVersion = string.Empty;

		/// <summary>Ack: the plugin's distant-bot range, or 0 from a plugin that doesn't send one.</summary>
		public int BotRemovalRangeMeters;
		public Assignment Assignment;
		public long IdentityId;
		public string EventName = string.Empty;
		public string Detail = string.Empty;

		/// <summary>Events: the gender of the player the event is about (greetings), or empty.</summary>
		public string Listener = string.Empty;

		/// <summary>WeldOrder: the projector, and whether crew may weld its projection. DealAnswer: Ordered is yes.</summary>
		/// <summary>A Vitals message's levels (<see cref="Core.Vitals.Encode"/>).</summary>
		public string Vitals = string.Empty;

		public long ProjectorId;
		public bool Ordered;

		/// <summary>DealAnswer: the number of the proposal answered (<see cref="Brokerage.ProposalDetail"/>; 0: whatever
		/// is pending).</summary>
		public long Proposal;

		/// <summary>AirRequest and Air: the request's number; AirRequest: the point and the seat a body would sit in
		/// there (0: none).</summary>
		public long Request;

		public double X;
		public double Y;
		public double Z;
		public long SeatId;

		/// <summary>Air: the share of breathable air there (0 to 1).</summary>
		public double Air;

		/// <summary>Ack: the plugin answers SpawnModel.</summary>
		public bool PicksModels;

		/// <summary>SpawnModel: the bot definition's subtype.</summary>
		public string BotSubtype = string.Empty;

		/// <summary>SpawnModel: the character definition name to wear (empty: clear).</summary>
		public string Model = string.Empty;
	}
}
