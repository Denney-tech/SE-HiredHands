using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// Who can hear a line spoken from a grid, by the rules the game's own NPC chat uses (MyNpcChatAudience over
	/// MyAntennaSystem.GetAllReachableReceivers, 1.211):
	/// <list type="bullet">
	/// <item>every human within suit-radio range of the speaker hears it;</item>
	/// <item>every broadcaster in the speaker's logical grid group sends it, with no ownership check;</item>
	/// <item>a radio broadcaster reaches the receivers of switched-on broadcasters within its radius, and every
	/// receiver in its own grid group; a laser antenna reaches its connected partner and its own grid group;</item>
	/// <item>a reached receiver passes the line on through its own broadcaster when the speaker may use it;</item>
	/// <item>a reached character hears it; a reached block lets its grid's pilots hear it, or the pilots of its
	/// mechanical group when nobody sits on that grid.</item>
	/// </list>
	/// </summary>
	public static class RadioReach
	{
		/// <summary>The suit-radio range of the game's NPC chat sets and of a character's suit antenna.</summary>
		public const double SuitRadioMeters = 200;

		/// <summary>Returns the identities of the humans who hear a line spoken at the origin.</summary>
		public static HashSet<long> Listeners(double x, double y, double z, long originGroupId, double suitRadius, IList<RadioNode> nodes)
		{
			var heard = new HashSet<long>();
			double suit2 = suitRadius * suitRadius;
			foreach (var n in nodes)
			{
				if (n.IsCharacter && Dist2(n, x, y, z) <= suit2)
					heard.Add(n.ListenerId);
			}

			var byId = new Dictionary<long, RadioNode>();
			var groups = new Dictionary<long, List<RadioNode>>();
			foreach (var n in nodes)
			{
				byId[n.Id] = n;
				if (n.GroupId == 0)
					continue;
				List<RadioNode> members;
				if (!groups.TryGetValue(n.GroupId, out members))
				{
					members = new List<RadioNode>();
					groups[n.GroupId] = members;
				}

				members.Add(n);
			}

			var sent = new HashSet<long>();
			var reached = new HashSet<long>();
			var queue = new Queue<RadioNode>();
			List<RadioNode> origin;
			if (originGroupId != 0 && groups.TryGetValue(originGroupId, out origin))
			{
				foreach (var n in origin)
				{
					if (sent.Add(n.Id))
						queue.Enqueue(n);
				}
			}

			while (queue.Count > 0)
			{
				var b = queue.Dequeue();
				foreach (var r in InRange(b, nodes, byId, groups))
				{
					if (!r.Receives || !reached.Add(r.Id))
						continue;
					Hear(r, nodes, heard);
					if (r.Relays && sent.Add(r.Id))
						queue.Enqueue(r);
				}
			}

			return heard;
		}

		/// <summary>The receivers one broadcaster reaches directly; empty while it is switched off.</summary>
		private static List<RadioNode> InRange(RadioNode b, IList<RadioNode> nodes, Dictionary<long, RadioNode> byId, Dictionary<long, List<RadioNode>> groups)
		{
			var result = new List<RadioNode>();
			bool laserUp = b.LaserPartnerId != 0;
			if (!b.Broadcasting && !laserUp)
				return result;
			if (b.Broadcasting)
			{
				double r2 = b.Radius * b.Radius;
				foreach (var n in nodes)
				{
					if (n.Broadcasting && Dist2(n, b.X, b.Y, b.Z) <= r2)
						result.Add(n);
				}
			}

			RadioNode partner;
			if (laserUp && byId.TryGetValue(b.LaserPartnerId, out partner))
				result.Add(partner);

			List<RadioNode> mates;
			if (b.GroupId != 0 && groups.TryGetValue(b.GroupId, out mates))
				result.AddRange(mates);
			if (b.IsCharacter)
				result.Add(b);
			return result;
		}

		private static void Hear(RadioNode r, IList<RadioNode> nodes, HashSet<long> heard)
		{
			if (r.IsCharacter)
			{
				heard.Add(r.ListenerId);
				return;
			}

			bool anyOnGrid = false;
			foreach (var n in nodes)
			{
				if (n.IsCharacter && n.SeatGridId != 0 && n.SeatGridId == r.GridId)
				{
					heard.Add(n.ListenerId);
					anyOnGrid = true;
				}
			}

			if (anyOnGrid || r.MechGroupId == 0)
				return;
			foreach (var n in nodes)
			{
				if (n.IsCharacter && n.SeatMechGroupId == r.MechGroupId)
					heard.Add(n.ListenerId);
			}
		}

		private static double Dist2(RadioNode n, double x, double y, double z)
		{
			double dx = n.X - x;
			double dy = n.Y - y;
			double dz = n.Z - z;
			return (dx * dx) + (dy * dy) + (dz * dz);
		}
	}
}
