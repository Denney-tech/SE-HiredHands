namespace HiredHands.Core
{
	/// <summary>A deal a crew member proposed and waits on an answer for, as shown on the player's screen
	/// (<see cref="DealPrompts"/>).</summary>
	public class DealPrompt
	{
		public string CrewId = string.Empty;
		public string Name = string.Empty;

		/// <summary>The proposal as the crew member said it.</summary>
		public string Text = string.Empty;

		/// <summary>When the offer lapses, in the client's play seconds.</summary>
		public float Until;
	}
}
