using System.Collections.Generic;
using System.Text;

namespace HiredHands.Core
{
	/// <summary>
	/// Every identity Hired Hands has used for crew: placeholders and each deployment's bot identity. Welding can make
	/// a crew identity a block's owner and author (BuiltBy); the plugin's ownership pass gives such blocks to the grid's
	/// players (user, 2026-11-26), and touches only these identities, never other NPCs' blocks.
	/// </summary>
	public sealed class CrewIdentities
	{
		private const string Tag = "crew-identity";

		private readonly HashSet<long> m_ids = new HashSet<long>();

		public int Count
		{
			get { return m_ids.Count; }
		}

		public IEnumerable<long> All
		{
			get { return m_ids; }
		}

		/// <summary>True when the identity is new to the list.</summary>
		public bool Add(long identityId)
		{
			return identityId != 0 && m_ids.Add(identityId);
		}

		public bool Contains(long identityId)
		{
			return m_ids.Contains(identityId);
		}

		public string WriteAll()
		{
			var sb = new StringBuilder();
			foreach (long id in m_ids)
				TextCodec.Line(sb).Add(Tag).Add(id).End();
			return sb.ToString();
		}

		/// <summary>Reads what <see cref="WriteAll"/> wrote, ignoring other lines.</summary>
		public void ReadAll(string text)
		{
			m_ids.Clear();
			foreach (var row in TextCodec.Parse(text))
			{
				if (TextCodec.Field(row, 0) == Tag)
					Add(TextCodec.ReadLong(row, 1));
			}
		}
	}
}
