namespace HiredHands.Core
{
	/// <summary>A crew member's deal closed (answered, declined, done or lapsed): its prompt goes.</summary>
	public class DealClosed
	{
		public string CrewId = string.Empty;

		/// <summary>Which of its proposals closed (<see cref="DealPrompt.Kind"/>).</summary>
		public string Kind = string.Empty;

		/// <summary>The proposal that closed (<see cref="DealPrompt.Proposal"/>); 0: whichever is shown.</summary>
		public long Proposal;
	}
}
