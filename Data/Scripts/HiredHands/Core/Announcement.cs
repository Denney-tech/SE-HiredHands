using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>One merged radio line: every crew member of one faction standing down (or returning) on one grid.</summary>
	public class Announcement
	{
		public long FactionId;
		public string FactionTag = string.Empty;
		public long GridId;

		/// <summary>The crew block the line is spoken from.</summary>
		public long BlockId;
		public string GridName = string.Empty;
		public bool Returning;
		public List<string> Names = new List<string>();
	}
}
