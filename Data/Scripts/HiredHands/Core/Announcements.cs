using System.Collections.Generic;
using System.Text;

namespace HiredHands.Core
{
	/// <summary>
	/// Radio lines crew speak when they stand down or come back on duty. Lines from one grid in one pass
	/// merge into a single line, so a whole crew going on standby sends one message, not one per crew member.
	/// </summary>
	public class Announcements
	{
		private readonly List<Announcement> m_pending = new List<Announcement>();

		public int Count
		{
			get { return m_pending.Count; }
		}

		/// <summary>The chat author, styled like the game's own NPC lines: "[TAG] Name".</summary>
		public static string Author(string factionTag, string name)
		{
			return "[" + factionTag + "] " + name;
		}

		/// <summary>"A", "A and B", "A, B and C".</summary>
		public static string JoinNames(IList<string> names)
		{
			var sb = new StringBuilder();
			for (int i = 0; i < names.Count; i++)
			{
				if (i > 0)
					sb.Append(i == names.Count - 1 ? " and " : ", ");
				sb.Append(names[i]);
			}

			return sb.ToString();
		}

		/// <summary>The text of one merged announcement, spoken by its first crew member.</summary>
		public static string Text(Announcement a, int redeployRangeMeters)
		{
			string with = a.Names.Count > 1 ? ", with " + JoinNames(a.Names.GetRange(1, a.Names.Count - 1)) : string.Empty;
			if (a.Returning)
				return "Back on duty on " + a.GridName + with + ".";
			return "Standing down on " + a.GridName + with + ". We'll be back on duty when anyone comes within " + redeployRangeMeters + " m.";
		}

		public void Add(long factionId, string factionTag, long gridId, long blockId, string gridName, bool returning, string name)
		{
			foreach (var a in m_pending)
			{
				if (a.FactionId == factionId && a.GridId == gridId && a.Returning == returning)
				{
					a.Names.Add(name);
					return;
				}
			}

			var n = new Announcement
			{
				FactionId = factionId,
				FactionTag = factionTag ?? string.Empty,
				GridId = gridId,
				BlockId = blockId,
				GridName = gridName ?? string.Empty,
				Returning = returning,
			};
			n.Names.Add(name);
			m_pending.Add(n);
		}

		/// <summary>Hands over everything queued and empties the queue.</summary>
		public List<Announcement> Take()
		{
			var all = new List<Announcement>(m_pending);
			m_pending.Clear();
			return all;
		}
	}
}
