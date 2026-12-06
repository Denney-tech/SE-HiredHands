using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// How a squad moves with its leader (user, 2026-11-26). Follow: a wedge behind the leader, slots fanning out behind
	/// and to the sides of its facing, so the line of fire ahead stays clear. Hold: fight from the hold point, at most
	/// <see cref="HoldLeashMeters"/> from it. Attack: once the target is down, back to the order before.
	/// </summary>
	public static class SquadRules
	{
		/// <summary>A member farther than this from its slot (or hold point) starts walking to it.</summary>
		public const double FollowStartMeters = 3;

		/// <summary>A walking member stops this close to its slot.</summary>
		public const double FollowArriveMeters = 1.5;

		/// <summary>How far a member may leave its hold point to fight (for cover) before it walks back.</summary>
		public const double HoldLeashMeters = 10;

		public const double HoldStartMeters = 2;

		public const double HoldArriveMeters = 1;

		/// <summary>A slot is re-aimed when it moved this far since the walk was last aimed at it.</summary>
		public const double ReaimMeters = 0.5;

		/// <summary>Crew taken into a squad appear at a faction medical room or survival kit within this of the leader;
		/// deployed crew this close walk over instead (user, 2026-11-27).</summary>
		public const double JoinMeters = 1000;

		/// <summary>A leader farther than this from a member (on foot), logged off or dead leaves it waiting.</summary>
		public const double WaitMeters = 1000;

		/// <summary>Crew stood down walk back to a post this close; farther, they stand by there.</summary>
		public const double WalkBackMeters = 200;

		/// <summary>Away-team jobs (repairs, treatment, supplies) are for targets this close to the leader.</summary>
		public const double JobMeters = 30;

		/// <summary>An attack target must be this close to the leader.</summary>
		public const double AttackMeters = 500;

		/// <summary>
		/// Slot <paramref name="index"/> (0 first) of the wedge, in the leader's frame: metres to its right (negative is
		/// left) and behind it. Members pair off rank by rank, left first: rank 1 at 2.5 m to the side and 4 m behind
		/// (4.7 m away), rank 2 at 5 m and 6 m (7.8 m away), as for the default squad of four.
		/// </summary>
		public static void Slot(int index, out double right, out double back)
		{
			if (index < 0)
				index = 0;
			int rank = (index / 2) + 1;
			double side = index % 2 == 0 ? -1 : 1;
			right = side * 2.5 * rank;
			back = 2 + (2 * rank);
		}

		/// <summary>A member's place in its squad: members ordered by identity, so every member computes the same slots
		/// without talking to the others. -1 when <paramref name="me"/> isn't among them.</summary>
		public static int SlotIndex(long me, IEnumerable<long> members)
		{
			var sorted = new List<long>(members);
			sorted.Sort();
			return sorted.IndexOf(me);
		}

		/// <summary>
		/// Whether to walk to a spot <paramref name="distance"/> away: start beyond <paramref name="start"/>, and once
		/// walking keep on until within <paramref name="arrive"/>, so a member doesn't step back and forth at the edge.
		/// </summary>
		public static bool ShouldWalk(bool walking, double distance, double start, double arrive)
		{
			return walking ? distance > arrive : distance > start;
		}

		/// <summary>
		/// The order a member acts on: an Attack whose target is down goes back to <paramref name="resume"/>, the order
		/// before it (Follow when there was none or it was another Attack). A member in a squad without an order follows.
		/// </summary>
		public static SquadOrder Effective(SquadOrder order, SquadOrder resume, bool targetDown)
		{
			if (order == SquadOrder.Attack && targetDown)
				order = resume == SquadOrder.Attack ? SquadOrder.None : resume;
			return order == SquadOrder.None ? SquadOrder.Follow : order;
		}

		/// <summary>As <see cref="Effective(SquadOrder, SquadOrder, bool)"/>, for a member of <paramref name="role"/>:
		/// support roles don't go on the attack, they keep supporting the squad (the order before it). On a field order a
		/// member without that job (<see cref="FieldJob.Guard"/>) holds at the work point; a medic keeps the order and
		/// treats the squad, staying near the work (user, 2026-11-28: medics keep treating).</summary>
		public static SquadOrder Effective(SquadOrder order, SquadOrder resume, bool targetDown, CrewRole role)
		{
			var effective = Effective(order, resume, targetDown || (order == SquadOrder.Attack && !Fights(role)));
			return FieldRules.Job(role, effective) == FieldJob.Guard && role != CrewRole.Medic ? SquadOrder.Hold : effective;
		}

		/// <summary>Security and Mercenaries fight as the vanilla guards do, chasing what they see; the other roles fight
		/// defensively: they shoot what's in range and never chase or seek out alerts (user, 2026-11-27).</summary>
		public static bool Fights(CrewRole role)
		{
			return role == CrewRole.Security || role == CrewRole.Mercenary;
		}

		public static SquadOrder ReadOrder(int v)
		{
			return v >= (int)SquadOrder.None && v <= (int)SquadOrder.Forage ? (SquadOrder)v : SquadOrder.None;
		}

		/// <summary>Puts a record into <paramref name="leaderIdentityId"/>'s squad, following, not waiting.</summary>
		public static void Join(CrewRecord r, long leaderIdentityId)
		{
			r.LeaderIdentityId = leaderIdentityId;
			r.Order = SquadOrder.Follow;
			r.ResumeOrder = SquadOrder.None;
			r.TargetEntityId = 0;
			r.Waiting = false;
		}

		/// <summary>Takes a record out of its squad.</summary>
		public static void Leave(CrewRecord r)
		{
			r.LeaderIdentityId = 0;
			r.Order = SquadOrder.None;
			r.ResumeOrder = SquadOrder.None;
			r.TargetEntityId = 0;
			r.Waiting = false;
		}

		/// <summary>
		/// Gives a member its leader's order. An Attack remembers the order before it (the one to go back to once the
		/// target is down); Hold holds at <paramref name="hold"/> (where the leader stands). A field order works around
		/// the same point (the aimed point to mine, the leader to scout, the wreck to salvage, which is also the target).
		/// A new order ends waiting.
		/// </summary>
		public static void Give(CrewRecord r, SquadOrder order, long targetId, double holdX, double holdY, double holdZ)
		{
			if (order == SquadOrder.Attack || order == SquadOrder.Salvage)
			{
				r.ResumeOrder = order == SquadOrder.Salvage ? SquadOrder.None : r.Order == SquadOrder.Attack ? r.ResumeOrder : r.Order;
				r.TargetEntityId = targetId;
			}
			else
			{
				r.ResumeOrder = SquadOrder.None;
				r.TargetEntityId = 0;
			}

			if (order == SquadOrder.Hold || FieldRules.IsField(order))
			{
				r.HoldX = holdX;
				r.HoldY = holdY;
				r.HoldZ = holdZ;
			}

			r.Order = order;
			r.Waiting = false;
		}

		/// <summary>
		/// The leader is gone: a member moving with it holds where it stands (its body's position) and waits; true when
		/// that changed anything. A member already holding at the leader's order, or working a field job at its point,
		/// keeps on there and doesn't wait.
		/// </summary>
		public static bool Wait(CrewRecord r, double x, double y, double z)
		{
			var effective = Effective(r.Order, r.ResumeOrder, false);
			if (r.Waiting || effective == SquadOrder.Hold || FieldRules.IsField(effective))
				return false;
			r.Order = SquadOrder.Hold;
			r.ResumeOrder = SquadOrder.None;
			r.TargetEntityId = 0;
			r.HoldX = x;
			r.HoldY = y;
			r.HoldZ = z;
			r.Waiting = true;
			return true;
		}

		/// <summary>The leader is back: a waiting member follows again (an escort member patrols again, which is no
		/// order); true when it was waiting.</summary>
		public static bool Resume(CrewRecord r)
		{
			if (!r.Waiting)
				return false;
			r.Order = r.InEscort ? SquadOrder.None : SquadOrder.Follow;
			r.Waiting = false;
			return true;
		}
	}
}
