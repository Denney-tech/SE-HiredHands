namespace HiredHands.Core
{
	/// <summary>
	/// The mod's side of the plugin handshake as a pure state machine, so the harness covers it. The game layer calls
	/// <see cref="ShouldSendHello"/> every tick and feeds answers to <see cref="OnAck"/>. A plugin that loads late (or a
	/// session the plugin only noticed after the mod started) is picked up by the slower retries.
	/// </summary>
	public class PluginHandshake
	{
		public const int RetryTicks = 60;
		public const int SlowRetryTicks = 600;
		public const int AbsentAfterTicks = 1800;

		private int m_nextHello;

		private int m_pluginRemovalRange;
		private bool m_picksModels;

		public PluginHandshake()
		{
			PluginVersion = string.Empty;
		}

		public PluginStatus Status { get; private set; }
		public int AnsweredProtocol { get; private set; }
		public string PluginVersion { get; private set; }

		/// <summary>The range at which the game removes bots far from players: the plugin's when it is ready and said
		/// so, otherwise the game's own.</summary>
		public int BotRemovalRangeMeters
		{
			get { return Ready && m_pluginRemovalRange > 0 ? BotRemoval.Clamp(m_pluginRemovalRange) : BotRemoval.GameRangeMeters; }
		}

		/// <summary>Whether the plugin picks the model for bots of another mod's definition (its SpawnModel answer).</summary>
		public bool PicksModels
		{
			get { return Ready && m_picksModels; }
		}

		public bool Ready
		{
			get { return Status == PluginStatus.Ready; }
		}

		/// <summary>True when a Hello is due at <paramref name="tick"/>. Moves Waiting to Absent after the grace time.</summary>
		public bool ShouldSendHello(int tick)
		{
			if (Status == PluginStatus.Ready || Status == PluginStatus.Mismatch)
				return false;
			if (Status == PluginStatus.Waiting && tick >= AbsentAfterTicks)
				Status = PluginStatus.Absent;
			if (tick < m_nextHello)
				return false;
			m_nextHello = tick + (Status == PluginStatus.Absent ? SlowRetryTicks : RetryTicks);
			return true;
		}

		/// <summary>Records an answer. True when this answer made the plugin usable, so the caller republishes everything.</summary>
		public bool OnAck(int protocolVersion, string pluginVersion, int botRemovalRangeMeters = 0, bool picksModels = false)
		{
			bool wasReady = Ready;
			m_pluginRemovalRange = botRemovalRangeMeters;
			m_picksModels = picksModels;
			AnsweredProtocol = protocolVersion;
			PluginVersion = pluginVersion ?? string.Empty;
			Status = protocolVersion == PluginProtocol.Version ? PluginStatus.Ready : PluginStatus.Mismatch;
			return Ready && !wasReady;
		}

		/// <summary>Why roles needing the plugin can't be hired or assigned, or null when they can.</summary>
		public string Problem()
		{
			switch (Status)
			{
				case PluginStatus.Ready:
					return null;
				case PluginStatus.Mismatch:
					return "The server's Hired Hands plugin (protocol " + AnsweredProtocol + ") does not match this mod (protocol " +
						   PluginProtocol.Version + "). Update both.";
				default:
					return "This role needs the Hired Hands plugin on the server.";
			}
		}
	}
}
