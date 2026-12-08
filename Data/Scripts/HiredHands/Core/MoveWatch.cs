namespace HiredHands.Core
{
	/// <summary>
	/// The no-cheating rule for movement, per crew member: crew walk, and are teleported only when stuck or left behind
	/// (plan, user decision 2026-11-21). The plugin samples each bot about twice a second and teleports it only on a
	/// decision from here, then calls <see cref="Teleported"/>.
	/// </summary>
	public sealed class MoveWatch
	{
		public const double StuckSeconds = 20;

		/// <summary>Getting this much closer to the goal counts as progress.</summary>
		public const double ProgressMeters = 0.5;

		/// <summary>Within this of the goal the bot has arrived (the game seats a bot up to 2.5 m from a seat).</summary>
		public const double ArrivedMeters = 2.5;

		public const double LeftBehindMeters = 100;

		/// <summary>No second teleport within this time, whatever the samples say.</summary>
		public const double CooldownSeconds = 30;

		private long m_goalKey;

		private double m_best = double.MaxValue;

		private double m_bestAt;

		private double m_lastTeleport = double.NegativeInfinity;

		public MoveDecision Update(double now, MoveSample s)
		{
			bool cooling = now - m_lastTeleport < CooldownSeconds;
			if (!s.Seated && s.HasHome && s.HomeDistance > LeftBehindMeters)
				return cooling ? MoveDecision.None : MoveDecision.LeftBehind;

			if (s.Seated || !s.HasGoal || s.GoalDistance <= ArrivedMeters || s.GoalKey != m_goalKey)
			{
				Restart(now, s);
				return MoveDecision.None;
			}

			if (s.GoalDistance < m_best - ProgressMeters)
			{
				m_best = s.GoalDistance;
				m_bestAt = now;
				return MoveDecision.None;
			}

			return now - m_bestAt >= StuckSeconds && !cooling ? MoveDecision.Stuck : MoveDecision.None;
		}

		/// <summary>A wait that isn't being stuck (at a door for its airlock's cycle, say): progress counts from now,
		/// with no teleport cooldown.</summary>
		public void Paused(double now)
		{
			m_best = double.MaxValue;
			m_bestAt = now;
		}

		public void Teleported(double now)
		{
			m_lastTeleport = now;
			m_best = double.MaxValue;
			m_bestAt = now;
		}

		private void Restart(double now, MoveSample s)
		{
			m_goalKey = s.GoalKey;
			m_best = s.HasGoal ? s.GoalDistance : double.MaxValue;
			m_bestAt = now;
		}
	}
}
