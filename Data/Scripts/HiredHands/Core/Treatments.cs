using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// Patients a medic has just given a medkit: the medkit works over its duration, so nobody gives another until
	/// then. Shared by all medics, keyed by the patient's identity.
	/// </summary>
	public sealed class Treatments
	{
		private readonly Dictionary<long, double> m_until = new Dictionary<long, double>();

		public void Start(long patientId, double now, double seconds)
		{
			if (patientId != 0)
				m_until[patientId] = now + seconds;
		}

		public bool IsUnderTreatment(long patientId, double now)
		{
			double until;
			if (!m_until.TryGetValue(patientId, out until))
				return false;
			if (now < until)
				return true;
			m_until.Remove(patientId);
			return false;
		}

		public void Clear()
		{
			m_until.Clear();
		}
	}
}
