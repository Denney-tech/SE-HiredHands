using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>When each crew member last said each report, so the same one goes out at most every
	/// <see cref="RadioLines.WorkCooldownSeconds"/>.</summary>
	public class RadioBook
	{
		private readonly Dictionary<string, double> m_said = new Dictionary<string, double>();

		public int Count
		{
			get { return m_said.Count; }
		}

		/// <summary>True, and noted, when <paramref name="crewId"/> may say <paramref name="eventName"/> now.</summary>
		public bool TrySay(string crewId, string eventName, double now)
		{
			string key = crewId + "\n" + eventName;
			double at;
			if (m_said.TryGetValue(key, out at) && now - at < RadioLines.WorkCooldownSeconds)
				return false;
			m_said[key] = now;
			if (m_said.Count > 256)
				Prune(now);
			return true;
		}

		private void Prune(double now)
		{
			var stale = new List<string>();
			foreach (var kv in m_said)
			{
				if (now - kv.Value >= RadioLines.WorkCooldownSeconds)
					stale.Add(kv.Key);
			}

			foreach (string k in stale)
				m_said.Remove(k);
		}
	}
}
