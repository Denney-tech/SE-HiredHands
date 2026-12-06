using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>Whom one crew member greeted when, so it greets each player at most every
	/// <see cref="RoutineRules.GreetCooldownSeconds"/>.</summary>
	public class GreetBook
	{
		private readonly Dictionary<long, double> m_greeted = new Dictionary<long, double>();

		public int Count
		{
			get { return m_greeted.Count; }
		}

		public bool CanGreet(long playerIdentity, double now)
		{
			double at;
			return playerIdentity != 0 && (!m_greeted.TryGetValue(playerIdentity, out at) || now - at >= RoutineRules.GreetCooldownSeconds);
		}

		public void Greeted(long playerIdentity, double now)
		{
			m_greeted[playerIdentity] = now;
			if (m_greeted.Count > 64)
			{
				var stale = new List<long>();
				foreach (var kv in m_greeted)
				{
					if (now - kv.Value >= RoutineRules.GreetCooldownSeconds)
						stale.Add(kv.Key);
				}

				foreach (long id in stale)
					m_greeted.Remove(id);
			}
		}
	}
}
