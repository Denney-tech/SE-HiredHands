namespace HiredHands.Core
{
	public enum PluginStatus
	{
		/// <summary>Still asking; roles that need the plugin are not offered yet.</summary>
		Waiting,

		/// <summary>The plugin answered with our protocol version.</summary>
		Ready,

		/// <summary>The plugin answered with another protocol version; it is treated as absent.</summary>
		Mismatch,

		/// <summary>No answer within <see cref="PluginHandshake.AbsentAfterTicks"/>; the mod keeps asking, more slowly.</summary>
		Absent,
	}
}
