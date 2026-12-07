using System.Collections.Generic;
using System.Text;

namespace HiredHands.Core
{
	/// <summary>
	/// Remembering the dead (Phase 15; user, 2026-12-06): each faction's crew who were killed, newest first, for the
	/// crew screen's memorial list, and the ones crewmates still mention in banter (<see cref="MentionDays"/>). Saved in
	/// the world's state as "R" lines.
	/// </summary>
	public class Memorial
	{
		public const string Tag = "R";

		/// <summary>Crewmates mention the dead for this many routine days.</summary>
		public const int MentionDays = 5;

		/// <summary>The most names kept per faction.</summary>
		public const int MaxPerFaction = 50;

		/// <summary>The banter event whose lines remember someone ("{0}": the name).</summary>
		public const string RememberEvent = "remember";

		/// <summary>A crewmate's death, said by one who was near ("{0}": the name).</summary>
		public const string LostEvent = "crew-lost";

		private readonly List<Fallen> m_fallen = new List<Fallen>();

		public int Count
		{
			get { return m_fallen.Count; }
		}

		/// <summary>One line of the memorial list.</summary>
		public static string Line(Fallen f, long today)
		{
			long ago = today - f.Day;
			string when = ago <= 0 ? "today" : ago == 1 ? "yesterday" : ago + " days ago";
			return f.Name + ", " + f.Title + (f.Place.Length > 0 ? ", at " + f.Place : string.Empty) + ", " + when;
		}

		public void Add(Fallen f)
		{
			if (f == null || f.FactionId == 0)
				return;
			m_fallen.Insert(0, f);
			int kept = 0;
			for (int i = 0; i < m_fallen.Count; i++)
			{
				if (m_fallen[i].FactionId != f.FactionId)
					continue;
				kept++;
				if (kept > MaxPerFaction)
					m_fallen.RemoveAt(i--);
			}
		}

		/// <summary>Moves every death <paramref name="days"/> earlier: the routine clock moved back that far (a longer
		/// sun rotation), and the dead keep their age in days.</summary>
		public void Rebase(long days)
		{
			if (days <= 0)
				return;
			foreach (var f in m_fallen)
				f.Day -= days;
		}

		/// <summary>A faction's dead, newest first.</summary>
		public List<Fallen> Of(long factionId)
		{
			var list = new List<Fallen>();
			foreach (var f in m_fallen)
			{
				if (f.FactionId == factionId)
					list.Add(f);
			}

			return list;
		}

		/// <summary>The names crewmates still mention on <paramref name="today"/>.</summary>
		public List<string> Mentioned(long factionId, long today)
		{
			var names = new List<string>();
			foreach (var f in m_fallen)
			{
				if (f.FactionId == factionId && today - f.Day < MentionDays && today >= f.Day)
					names.Add(f.Name);
			}

			return names;
		}

		public string WriteAll()
		{
			var sb = new StringBuilder();
			foreach (var f in m_fallen)
				TextCodec.Line(sb).Add(Tag).Add(f.FactionId).Add(f.Name).Add(f.Title).Add(f.Day).Add(f.Place).End();
			return sb.ToString();
		}

		/// <summary>Reads the lines <see cref="WriteAll"/> wrote, ignoring others.</summary>
		public void Load(string text)
		{
			m_fallen.Clear();
			foreach (var row in TextCodec.Parse(text))
			{
				if (row.Length < 3 || row[0] != Tag)
					continue;
				m_fallen.Add(new Fallen
				{
					FactionId = TextCodec.ReadLong(row, 1),
					Name = TextCodec.Field(row, 2),
					Title = TextCodec.Field(row, 3),
					Day = TextCodec.ReadLong(row, 4),
					Place = TextCodec.Field(row, 5),
				});
			}
		}
	}
}
