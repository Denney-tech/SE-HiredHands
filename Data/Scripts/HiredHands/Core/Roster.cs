using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>Every hired crew member in the world, keyed by its stable id.</summary>
	public class Roster
	{
		private readonly Dictionary<string, CrewRecord> m_records = new Dictionary<string, CrewRecord>();

		public int Count
		{
			get { return m_records.Count; }
		}

		public IEnumerable<CrewRecord> All
		{
			get { return m_records.Values; }
		}

		public void Add(CrewRecord record)
		{
			m_records[record.Id] = record;
		}

		public bool Remove(string id)
		{
			return m_records.Remove(id);
		}

		public CrewRecord Get(string id)
		{
			CrewRecord record;
			return id != null && m_records.TryGetValue(id, out record) ? record : null;
		}

		public void Clear()
		{
			m_records.Clear();
		}

		public List<CrewRecord> ForFaction(long factionId)
		{
			var list = new List<CrewRecord>();
			foreach (var r in m_records.Values)
			{
				if (r.FactionId == factionId)
					list.Add(r);
			}

			list.Sort(CompareByName);
			return list;
		}

		public int CountForFaction(long factionId)
		{
			int n = 0;
			foreach (var r in m_records.Values)
			{
				if (r.FactionId == factionId)
					n++;
			}

			return n;
		}

		/// <summary>Crew assigned to a grid, deployed or on standby.</summary>
		public int CountAssignedToGrid(long gridId)
		{
			int n = 0;
			foreach (var r in m_records.Values)
			{
				if (r.IsAssigned && r.GridId == gridId)
					n++;
			}

			return n;
		}

		/// <summary>How many of the faction's crew have this role.</summary>
		public int CountRole(long factionId, CrewRole role)
		{
			int n = 0;
			foreach (var r in m_records.Values)
			{
				if (r.FactionId == factionId && r.Role == role)
					n++;
			}

			return n;
		}

		/// <summary>How many crew of this role are assigned to the grid (deployed or on standby there).</summary>
		public int CountRoleOnGrid(long gridId, CrewRole role)
		{
			int n = 0;
			foreach (var r in m_records.Values)
			{
				if (r.IsAssigned && r.GridId == gridId && r.Role == role)
					n++;
			}

			return n;
		}

		public CrewRecord FindByIdentity(long identityId)
		{
			if (identityId == 0)
				return null;
			foreach (var r in m_records.Values)
			{
				if (r.IdentityId == identityId)
					return r;
			}

			return null;
		}

		public CrewRecord FindByCharacter(long characterId)
		{
			if (characterId == 0)
				return null;
			foreach (var r in m_records.Values)
			{
				if (r.CharacterId == characterId)
					return r;
			}

			return null;
		}

		public bool NameTaken(long factionId, string name)
		{
			foreach (var r in m_records.Values)
			{
				if (r.FactionId == factionId && string.Equals(r.Name, name, System.StringComparison.OrdinalIgnoreCase))
					return true;
			}

			return false;
		}

		private static int CompareByName(CrewRecord a, CrewRecord b)
		{
			return string.Compare(a.Name, b.Name, System.StringComparison.OrdinalIgnoreCase);
		}
	}
}
