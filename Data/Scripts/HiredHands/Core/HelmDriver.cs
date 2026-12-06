namespace HiredHands.Core
{
	/// <summary>How a pilot moves its vehicle (Phase 8; .claude/docs/pilot-research.md).</summary>
	public enum HelmDriver
	{
		None = 0,

		/// <summary>The grid's AI Flight block with an AI Task block's waypoint mission, as the game's cargo ships fly.</summary>
		AiBlocks = 1,

		/// <summary>A Remote Control's autopilot.</summary>
		RemoteControl = 2,

		/// <summary>The cockpit's own controls on wheels: the game's autopilot drives thrusters and gyros only.</summary>
		Rover = 3,
	}
}
