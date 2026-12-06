namespace HiredHands.Core
{
	/// <summary>Counts a vehicle's progress toward its goal: no <see cref="HelmRules.ProgressMeters"/> closer for
	/// <see cref="HelmRules.StuckSeconds"/> means it can't get through, reported once until it moves again.</summary>
	public sealed class DriveWatch
	{
		private double m_best = double.MaxValue;

		private double m_bestAt;

		private bool m_reported;

		/// <summary>A new goal (or the vehicle arrived): count from here.</summary>
		public void Restart(double now, double distance)
		{
			m_best = distance;
			m_bestAt = now;
			m_reported = false;
		}

		/// <summary>True once, when the vehicle has been stuck for <see cref="HelmRules.StuckSeconds"/>.</summary>
		public bool Update(double now, double distance)
		{
			if (distance < m_best - HelmRules.ProgressMeters)
			{
				m_best = distance;
				m_bestAt = now;
				m_reported = false;
				return false;
			}

			if (m_reported || now - m_bestAt < HelmRules.StuckSeconds)
				return false;
			m_reported = true;
			return true;
		}
	}
}
