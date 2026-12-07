using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>What one payday paid (<see cref="Payroll.Pay"/>).</summary>
	public class PayResult
	{
		/// <summary>Credits taken from the faction's account.</summary>
		public long Paid;

		/// <summary>The crew (record ids) who are owed nothing after it.</summary>
		public HashSet<string> PaidInFull = new HashSet<string>();
	}
}
