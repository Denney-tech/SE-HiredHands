namespace HiredHands.Core
{
	/// <summary>Client to server. Every field but the kind is optional for a given kind.</summary>
	public class Request
	{
		public RequestKind Kind;
		public string CrewId = string.Empty;
		public long BlockId;
		public string Model = string.Empty;
		public bool HasColor;
		public float Hue;
		public float Saturation;
		public float Value;

		/// <summary>On or off, for <see cref="RequestKind.SetWeldOrder"/>.</summary>
		public bool Flag;

		/// <summary>The watch, for <see cref="RequestKind.Assign"/> and <see cref="RequestKind.SetWatch"/> (0-2).</summary>
		public int Watch;

		/// <summary>The order, for <see cref="RequestKind.SquadOrder"/>.</summary>
		public SquadOrder Order;
		/// <summary>The point, its name and the speed (m/s, 0 for the tier's limit), for <see cref="RequestKind.Fly"/>. For a
		/// <see cref="RequestKind.SquadOrder"/> to mine: the aimed point (all 0 for none) and the ore in Name.</summary>
		public double X;
		public double Y;
		public double Z;
		public string Name = string.Empty;
		public int Speed;

		/// <summary>DealAnswer: the number of the proposal answered (<see cref="DealPrompt.Proposal"/>; 0 when typed).</summary>
		public long Proposal;
	}
}
