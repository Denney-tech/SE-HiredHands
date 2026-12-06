using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// When a low block becomes a quartermaster's job: at once when its conveyor is off, else once it has stayed low
	/// for <see cref="SupplyRules.ConveyorGraceSeconds"/> (the conveyor may still fill it). Shared by all
	/// quartermasters, keyed by block.
	/// </summary>
	public sealed class SupplyWatch
	{
		private readonly Dictionary<long, double> m_lowSince = new Dictionary<long, double>();

		public int Count
		{
			get { return m_lowSince.Count; }
		}

		/// <summary>Records whether the block is low now; true when it needs a quartermaster.</summary>
		public bool Needs(long blockId, bool low, bool usesConveyor, double now)
		{
			if (!low)
			{
				m_lowSince.Remove(blockId);
				return false;
			}

			double since;
			if (!m_lowSince.TryGetValue(blockId, out since))
			{
				since = now;
				m_lowSince[blockId] = now;
			}

			return !usesConveyor || now - since >= SupplyRules.ConveyorGraceSeconds;
		}

		/// <summary>Forgets a block (supplied, or gone).</summary>
		public void Forget(long blockId)
		{
			m_lowSince.Remove(blockId);
		}

		public void Clear()
		{
			m_lowSince.Clear();
		}
	}
}
