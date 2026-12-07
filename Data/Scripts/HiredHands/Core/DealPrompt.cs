namespace HiredHands.Core
{
	/// <summary>A deal a crew member proposed and waits on an answer for, as shown on the player's screen
	/// (<see cref="DealPrompts"/>).</summary>
	public class DealPrompt
	{
		public string CrewId = string.Empty;
		public string Name = string.Empty;

		/// <summary>What is proposed: empty for a deal (a trade, an order, a contract), <see cref="DealPrompts.RaiseKind"/>
		/// for a raise (Phase 15). A crew member may have one of each open; an answer names the kind.</summary>
		public string Kind = string.Empty;

		/// <summary>The proposal as the crew member said it.</summary>
		public string Text = string.Empty;

		/// <summary>The proposal's number (<see cref="Brokerage.ProposalDetail"/>; 0 for a raise): the answer names it.</summary>
		public long Proposal;

		/// <summary>When the offer lapses, in the client's play seconds.</summary>
		public float Until;
	}
}
