namespace HiredHands.Core
{
	/// <summary>A hand tool the game has loaded, as <see cref="ToolChoice.Pick"/> weighs it.</summary>
	public class ToolCandidate
	{
		/// <summary>The tool item's subtype ("Welder2Item").</summary>
		public string Subtype = string.Empty;

		/// <summary>What it does, from its hand item's definition type ("Welder", "AngleGrinder", "HandDrill").</summary>
		public string Kind = string.Empty;

		/// <summary>Its definition's SpeedMultiplier.</summary>
		public double Speed;
	}
}
