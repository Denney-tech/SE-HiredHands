namespace HiredHands.Core
{
	/// <summary>The kinds of radio line, each with its own switch in Settings.xml.</summary>
	public enum RadioKind
	{
		/// <summary>Not said on the radio (moves, poses, internal reports).</summary>
		None = 0,

		/// <summary>A faction player walked up ("greeted"); ChatGreetings.</summary>
		Greeting = 1,

		/// <summary>Idle talk in free time; ChatBanter.</summary>
		Banter = 2,

		/// <summary>What a crew member did or lacks for its job; ChatWorkReports.</summary>
		WorkReport = 3,
	}
}
