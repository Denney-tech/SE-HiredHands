using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// Players who asked for supplies (<c>/hh supply</c>): a quartermaster tops them up whatever they have. A request
	/// lasts until served or <see cref="ExpirySeconds"/>.
	/// </summary>
	public sealed class SupplyRequests
	{
		public const double ExpirySeconds = 300;

		private readonly Dictionary<long, double> m_askedAt = new Dictionary<long, double>();

		public int Count
		{
			get { return m_askedAt.Count; }
		}

		public void Ask(long identityId, double now)
		{
			if (identityId != 0)
				m_askedAt[identityId] = now;
		}

		public bool IsAsked(long identityId, double now)
		{
			double at;
			if (!m_askedAt.TryGetValue(identityId, out at))
				return false;
			if (now - at <= ExpirySeconds)
				return true;
			m_askedAt.Remove(identityId);
			return false;
		}

		public void Served(long identityId)
		{
			m_askedAt.Remove(identityId);
		}

		public void Clear()
		{
			m_askedAt.Clear();
		}
	}
}
