using System;
using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace HiredHands.Game.Server
{
	/// <summary>
	/// Pilots on the mod's side (Phase 8; user decisions 2026-11-27): a posted pilot flies its helm's ship or drives its
	/// rover to a GPS point on orders (the crew screen, <c>/hh fly</c>), and the flight goes on while it is on standby; a
	/// squad pilot at a helm flies the leader's orders (Follow, Hold, Regroup and Attack move the vehicle; <c>/hh fly</c>
	/// with the leader aboard) and stays aboard until the squad disembarks; an escort's vehicle covers, patrols and rushes
	/// as the leader decides. The vehicle's own blocks do the flying (<see cref="Vehicle"/>); nothing here moves a body.
	/// </summary>
	public partial class ServerCore
	{
		/// <summary>Pilots are looked at this often (ticks); a rover's controls are held every tick in between.</summary>
		private const int HelmInterval = 10;

		/// <summary>The vehicle is looked up again this often (ticks), in case blocks were built or lost.</summary>
		private const int VehicleRefreshTicks = 300;

		private const int VipSampleTicks = 60;

		/// <summary>Ships keep this much above a VIP or player on a planet when following, covering or patrolling.</summary>
		private const double ShipHoverMeters = 30;

		private readonly Dictionary<string, HelmState> m_helms = new Dictionary<string, HelmState>();

		/// <summary>The VIP's last positions (sampled once a second), for "moving".</summary>
		private readonly Dictionary<long, List<Vector3D>> m_vipTrack = new Dictionary<long, List<Vector3D>>();

		/// <summary>Each VIP's threat as the plugin's escort watch sees it (the "escort-threat" event).</summary>
		private readonly Dictionary<long, long> m_escortThreats = new Dictionary<long, long>();

		/// <summary>A point <paramref name="meters"/> from <paramref name="center"/> at <paramref name="angle"/> around the
		/// vehicle's "up", measured from a fixed world direction so every vehicle uses the same ring.</summary>
		private static Vector3D OnRing(Vehicle v, Vector3D center, double angle, double meters)
		{
			var up = v.Up;
			var east = Vector3D.Reject(Vector3D.Forward, up);
			if (east.LengthSquared() < 0.01)
				east = Vector3D.Reject(Vector3D.Right, up);
			east.Normalize();
			var north = Vector3D.Cross(up, east);
			return center + (((east * Math.Cos(angle)) + (north * Math.Sin(angle))) * meters);
		}

		/// <summary>Ships on a planet keep above the people they guard; rovers and ships in space stay level.</summary>
		private static Vector3D Lift(Vehicle v, bool rover)
		{
			if (rover)
				return Vector3D.Zero;
			float interference;
			bool planet = MyAPIGateway.Physics.CalculateNaturalGravityAt(v.Position, out interference).LengthSquared() > 0.01;
			return planet ? v.Up * ShipHoverMeters : Vector3D.Zero;
		}

		private static void Halt(HelmState h)
		{
			if (h.Vehicle != null && h.Vehicle.Driving)
				h.Vehicle.Stop();
		}

		/// <summary>The helm a pilot flies from: a squad pilot's seat, else its post.</summary>
		private static IMyShipController HelmOf(CrewRecord r)
		{
			if (r.InSquad)
			{
				var body = r.CharacterId != 0 ? MyAPIGateway.Entities.GetEntityById(r.CharacterId) as IMyCharacter : null;
				var seat = body != null ? body.Parent as IMyShipController : null;
				return seat != null && seat.CanControlShip ? seat : null;
			}

			return r.PostId != 0 ? MyAPIGateway.Entities.GetEntityById(r.PostId) as IMyShipController : null;
		}

		private static string OtherLeader(CrewRecord r, long identity)
		{
			return r != null && r.InGroup && r.GroupLeaderIdentityId != identity ? IdentityName(r.GroupLeaderIdentityId) : null;
		}

		/// <summary>The plugin's escort watch saw a VIP's threat change (detail: the entity id, 0 for none).</summary>
		private void OnEscortThreat(PluginMessage e)
		{
			var r = m_roster.FindByIdentity(e.IdentityId);
			long id;
			if (r == null || !r.InEscort || !long.TryParse(e.Detail, out id))
				return;
			if (id == 0)
				m_escortThreats.Remove(r.VipIdentityId);
			else
				m_escortThreats[r.VipIdentityId] = id;
		}

		/// <summary>Every tick: every <see cref="HelmInterval"/> ticks each pilot's vehicle gets its goal; between, a rover's
		/// controls stay held.</summary>
		private void HelmTick()
		{
			if (m_tick % HelmInterval != 0)
			{
				foreach (var h in m_helms.Values)
				{
					if (h.Vehicle != null && h.Vehicle.Driving)
						h.Vehicle.Hold();
				}

				return;
			}

			if (m_tick % VipSampleTicks == 0)
				SampleVips();
			var seen = new HashSet<string>();
			foreach (var r in m_roster.All)
			{
				if (r.Role != CrewRole.Pilot || r.State == CrewState.Reserve)
					continue;
				seen.Add(r.Id);
				try
				{
					Pilot(r);
				}
				catch (Exception e)
				{
					Log.Error("Pilot " + r.Name + ": " + e);
				}
			}

			foreach (var id in m_helms.Keys.Where(k => !seen.Contains(k)).ToList())
				Release(id);
		}

		/// <summary>One pilot: its helm, whether it is there, the vehicle's goal, and driving toward it.</summary>
		private void Pilot(CrewRecord r)
		{
			var body = r.State == CrewState.Deployed && r.CharacterId != 0 ? MyAPIGateway.Entities.GetEntityById(r.CharacterId) as IMyCharacter : null;
			var seat = body != null ? body.Parent as IMyShipController : null;
			IMyShipController helm;
			bool there;
			if (r.InSquad)
			{
				helm = seat != null && seat.CanControlShip ? seat : null;
				there = helm != null;
			}
			else
			{
				helm = r.PostId != 0 ? MyAPIGateway.Entities.GetEntityById(r.PostId) as IMyShipController : null;
				there = helm != null && (seat == helm || (helm is IMyRemoteControl && body != null && Vector3D.Distance(body.GetPosition(), helm.GetPosition()) < 5));
			}

			bool needed = helm != null && !helm.MarkedForClose && (r.Flying || r.IsEscortVehicle || r.InSquad);
			if (!needed)
			{
				if (r.Flying && !r.InSquad)
					Abort(r, "the helm is gone");
				Release(r.Id);
				return;
			}

			HelmState h;
			if (!m_helms.TryGetValue(r.Id, out h) || h.HelmId != helm.EntityId || m_tick >= h.RefreshAt)
			{
				var old = h;
				h = old ?? new HelmState();
				if (old != null && old.HelmId != helm.EntityId && old.Vehicle != null && old.Vehicle.Driving)
					old.Vehicle.Stop();
				h.Vehicle = Vehicle.Of(helm, old != null ? old.Vehicle : null);
				h.HelmId = helm.EntityId;
				h.RefreshAt = m_tick + VehicleRefreshTicks;
				m_helms[r.Id] = h;
			}

			var v = h.Vehicle;
			if (v == null || v.IsStatic || v.Driver == HelmDriver.None)
			{
				if (r.Flying)
					Abort(r, v == null || v.IsStatic ? "it's a station" : "there's nothing to fly it with");
				return;
			}

			double now = m_tick / 60.0;
			bool standby = r.State == CrewState.Standby;
			if (!there && !standby)
			{
				// A deployed pilot walking to its helm: a ship flies on, a rover waits; a flight waits so long, then is off.
				if (h.UnseatedSince < 0)
					h.UnseatedSince = now;
				if (v.IsRover && v.Driving)
					v.Stop();
				if (r.Flying && now - h.UnseatedSince > HelmRules.SeatSeconds)
				{
					Abort(r, "not at the helm");
					Halt(h);
				}

				return;
			}

			h.UnseatedSince = -1;
			var tier = m_settings.Tier(r.Role, r.Tier);
			string threatName;
			var threat = ThreatFor(r, out threatName);
			var leader = r.InGroup ? LeaderBody(r.GroupLeaderIdentityId) : null;
			var s = new HelmSituation
			{
				Flying = r.Flying,
				InSquad = r.InSquad,
				LeaderAboard = leader != null && leader.Parent != null && v.Carries(leader.Parent),
				Order = SquadRules.Effective(r.Order, r.ResumeOrder, threat == null),
				EscortVehicle = r.IsEscortVehicle,
				Threat = threat != null,
				VipMoving = r.IsEscortVehicle && VipMoving(r.VipIdentityId),
			};
			var goal = r.Waiting ? VehicleGoal.Stop : HelmRules.Goal(s);
			if (goal != h.Goal)
				GoalChanged(r, h, goal, threatName, now);
			if (goal == VehicleGoal.Stop || (leader == null && goal != VehicleGoal.GoTo && goal != VehicleGoal.Scout))
			{
				Halt(h);
				return;
			}

			bool rover = v.IsRover;
			double arrive = HelmRules.ArriveMeters(rover);
			int speed = goal == VehicleGoal.GoTo ? r.FlySpeed : HelmRules.Speed(0, tier.MaxSpeed);
			Vector3D point;
			string name = r.Name;
			switch (goal)
			{
				case VehicleGoal.GoTo:
					point = new Vector3D(r.FlyX, r.FlyY, r.FlyZ);
					name = r.FlyName;
					break;
				case VehicleGoal.Follow:
				{
					var at = leader.GetPosition();
					var away = v.Position - at;
					double follow = HelmRules.FollowMeters(rover);
					if (v.DistanceTo(at) <= follow + arrive)
					{
						Halt(h);
						h.Watch.Restart(now, 0);
						return;
					}

					point = at + (Vector3D.Normalize(away) * follow) + Lift(v, rover);
					break;
				}

				case VehicleGoal.Cover:
					point = OnRing(v, leader.GetPosition(), HelmRules.RingAngle(r.PatrolIndex, Math.Max(1, r.PatrolCount), 0), HelmRules.CoverMeters(rover)) + Lift(v, rover);
					break;
				case VehicleGoal.Patrol:
					point = OnRing(v, leader.GetPosition(), HelmRules.RingAngle(r.PatrolIndex, Math.Max(1, r.PatrolCount), h.Step), HelmRules.RingMeters(rover)) + Lift(v, rover);
					if (v.DistanceTo(point) <= arrive)
					{
						h.Step = HelmRules.NextStep(h.Step);
						h.Watch.Restart(now, double.MaxValue);
						return;
					}

					break;
				case VehicleGoal.Scout:
				{
					// Explore: a wide ring around the order's point; the plugin's scan reports what the pilot sees.
					double radius = FieldRules.ScoutMeters(CrewRole.Pilot);
					int points = FieldRules.RingPoints(radius);
					var centre = new Vector3D(r.HoldX, r.HoldY, r.HoldZ);
					point = OnRing(v, centre, FieldRules.RingAngle(0, 1, h.Step % points, points), radius) + Lift(v, rover);
					if (v.DistanceTo(point) <= arrive)
					{
						h.Step = (h.Step + 1) % points;
						h.Watch.Restart(now, double.MaxValue);
						return;
					}

					break;
				}

				default:
				{
					var t = threat.GetPosition();
					var up = v.Up;
					var from = Vector3D.Reject(v.Position - t, up);
					var dir = from.LengthSquared() > 1 ? Vector3D.Normalize(from) : Vector3D.CalculatePerpendicularVector(up);
					var side = Vector3D.Cross(dir, up);
					point = t + (dir * HelmRules.RushStandoffMeters) + (side * HelmRules.Zigzag(now - h.RushSince)) + Lift(v, rover);
					break;
				}
			}

			double distance = v.DistanceTo(point);
			if (goal == VehicleGoal.GoTo && distance <= arrive)
			{
				Halt(h);
				SayPilot(r, "flight-arrived", r.FlyName);
				Log.Info(r.Name + " arrived at " + r.FlyName + ".");
				r.Land();
				Publish(r);
				return;
			}

			if ((goal == VehicleGoal.Cover && distance <= arrive) || (goal != VehicleGoal.GoTo && standby && rover))
			{
				Halt(h);
				return;
			}

			if (!v.Driving)
				h.Watch.Restart(now, distance);
			v.Go(point, speed, name, there, arrive);
			if (goal != VehicleGoal.Rush && h.Watch.Update(now, distance))
			{
				SayPilot(r, "flight-stuck", string.Empty);
				Log.Info(r.Name + " can't get through to " + name + ".");
				if (goal == VehicleGoal.GoTo)
				{
					Halt(h);
					r.Land();
					Publish(r);
				}
				else if (goal == VehicleGoal.Patrol)
				{
					h.Step = HelmRules.NextStep(h.Step);
				}
				else if (goal == VehicleGoal.Scout)
				{
					h.Step++;
				}
			}
		}

		/// <summary>The goal changed: start counting progress, and let the pilot say so where it says anything.</summary>
		private void GoalChanged(CrewRecord r, HelmState h, VehicleGoal goal, string threatName, double now)
		{
			h.Goal = goal;
			h.Watch.Restart(now, double.MaxValue);
			if (goal == VehicleGoal.Rush)
				h.RushSince = now;
			switch (goal)
			{
				case VehicleGoal.GoTo:
					SayPilot(r, "flight-start", r.FlyName);
					break;
				case VehicleGoal.Rush:
					SayPilot(r, "vehicle-rush", threatName);
					break;
				case VehicleGoal.Patrol:
					if (m_radioBook.TrySay(r.Id, "vehicle-patrol", now))
						SayPilot(r, "vehicle-patrol", string.Empty);
					break;
				case VehicleGoal.Cover:
					if (m_radioBook.TrySay(r.Id, "vehicle-cover", now))
						SayPilot(r, "vehicle-cover", string.Empty);
					break;
			}
		}

		/// <summary>What the vehicle rushes: the escort's threat (the plugin's escort watch) or the squad's Attack target,
		/// alive; null for none.</summary>
		private IMyEntity ThreatFor(CrewRecord r, out string name)
		{
			name = string.Empty;
			long id = 0;
			if (r.Order == SquadOrder.Attack && r.TargetEntityId != 0)
				id = r.TargetEntityId;
			else if (r.IsEscortVehicle)
				m_escortThreats.TryGetValue(r.VipIdentityId, out id);
			var e = id != 0 ? MyAPIGateway.Entities.GetEntityById(id) : null;
			var ch = e as IMyCharacter;
			if (e == null || e.MarkedForClose || (ch != null && ch.IsDead))
				return null;
			name = e.DisplayName ?? string.Empty;
			return e;
		}

		/// <summary>A pilot no longer needs its vehicle: stop it if we were driving it, and forget it.</summary>
		private void Release(string id)
		{
			HelmState h;
			if (!m_helms.TryGetValue(id, out h))
				return;
			Halt(h);
			m_helms.Remove(id);
		}

		/// <summary>Calls a flight off: the pilot says so and the order is gone.</summary>
		private void Abort(CrewRecord r, string why)
		{
			SayPilot(r, "flight-aborted", string.Empty);
			Log.Info(r.Name + "'s flight to " + r.FlyName + " is off: " + why + ".");
			r.Land();
			Publish(r);
		}

		/// <summary>A pilot's line, from its body or, on standby, from its helm (the flight goes on without the body).</summary>
		private void SayPilot(CrewRecord r, string eventName, string detail)
		{
			if (!RadioLines.IsOn(m_settings, RadioKind.WorkReport))
				return;
			string text = m_radioLines.Line(Speaker(r), eventName, detail, string.Empty, m_rng.NextDouble());
			if (text != null)
				SpeakAs(r, text);
		}

		private void SampleVips()
		{
			var vips = new HashSet<long>(m_roster.All.Where(x => x.IsEscortVehicle).Select(x => x.VipIdentityId));
			foreach (long gone in m_vipTrack.Keys.Where(k => !vips.Contains(k)).ToList())
				m_vipTrack.Remove(gone);
			foreach (long vip in vips)
			{
				var body = LeaderBody(vip);
				List<Vector3D> track;
				if (!m_vipTrack.TryGetValue(vip, out track))
					m_vipTrack[vip] = track = new List<Vector3D>();
				if (body == null)
				{
					track.Clear();
					continue;
				}

				track.Add(body.GetPosition());
				int keep = (int)HelmRules.VipMovingSeconds + 1;
				if (track.Count > keep)
					track.RemoveRange(0, track.Count - keep);
			}
		}

		private bool VipMoving(long vip)
		{
			List<Vector3D> track;
			if (!m_vipTrack.TryGetValue(vip, out track) || track.Count < 2)
				return false;
			var last = track[track.Count - 1];
			return track.Any(p => Vector3D.Distance(p, last) > HelmRules.VipMovingMeters);
		}

		/// <summary>
		/// The pilot a request without a name is for: the requester's squad pilot at a helm of the vehicle they sit aboard,
		/// else the faction pilot posted at a helm of it. Null when they aren't aboard or no pilot is.
		/// </summary>
		private CrewRecord PilotAboard(IMyFaction faction, long identity, out string why)
		{
			why = null;
			var me = LeaderBody(identity);
			var seat = me != null ? me.Parent as IMyCubeBlock : null;
			if (seat == null)
			{
				why = "Sit aboard the vehicle first (any seat), or use the crew screen at its helm.";
				return null;
			}

			CrewRecord posted = null;
			foreach (var r in m_roster.ForFaction(faction.FactionId))
			{
				if (r.Role != CrewRole.Pilot)
					continue;
				var body = r.CharacterId != 0 ? MyAPIGateway.Entities.GetEntityById(r.CharacterId) as IMyCharacter : null;
				var at = body != null ? body.Parent as IMyShipController : null;
				if (r.LeaderIdentityId == identity && at != null && at.CanControlShip && MyAPIGateway.GridGroups.HasConnection(at.CubeGrid, seat.CubeGrid, GridLinkTypeEnum.Mechanical))
					return r;
				var post = r.PostId != 0 ? MyAPIGateway.Entities.GetEntityById(r.PostId) as IMyShipController : null;
				if (posted == null && !r.InGroup && post != null && MyAPIGateway.GridGroups.HasConnection(post.CubeGrid, seat.CubeGrid, GridLinkTypeEnum.Mechanical))
					posted = r;
			}

			if (posted == null)
				why = "No pilot of yours is at a helm of this vehicle. Post one at its cockpit, or bring your squad's pilot aboard.";
			return posted;
		}

		private void HandleFly(ulong sender, IMyFaction faction, bool mayManage, CrewRecord r, long identity, Request q)
		{
			string why = null;
			if (r == null && string.IsNullOrEmpty(q.CrewId))
				r = PilotAboard(faction, identity, out why);
			if (r == null)
			{
				Reply(sender, why ?? "That crew member is no longer on your roster.");
				return;
			}

			var helm = HelmOf(r);
			var v = helm != null ? Vehicle.Of(helm) : null;
			string vehicle = helm != null ? helm.CubeGrid.DisplayName : r.GridName;
			string p = Rules.FlyProblem(r, faction.FactionId, mayManage, identity, OtherLeader(r, identity), vehicle, v != null && v.IsStatic, v != null ? v.Driver : HelmDriver.None);
			if (p == null && r.InSquad && helm == null)
				p = r.Name + " isn't at a helm. Sit aboard a vehicle and they'll take its helm.";
			if (p != null)
			{
				Reply(sender, p);
				return;
			}

			var tier = m_settings.Tier(r.Role, r.Tier);
			r.Flying = true;
			r.FlyX = q.X;
			r.FlyY = q.Y;
			r.FlyZ = q.Z;
			r.FlyName = string.IsNullOrEmpty(q.Name) ? "the marker" : q.Name;
			r.FlySpeed = HelmRules.Speed(q.Speed, tier.MaxSpeed);
			HelmState h;
			if (m_helms.TryGetValue(r.Id, out h))
				h.Goal = VehicleGoal.Stop; // so the new order is announced
			Publish(r);
			int km = (int)Math.Round(Vector3D.Distance(helm.GetPosition(), new Vector3D(q.X, q.Y, q.Z)) / 1000);
			string way = v.IsRover ? " drives " : " flies ";
			string distance = km > 0 ? km + " km" : "under a km";
			string end = r.State == CrewState.Deployed && !r.InSquad ? ", from the helm." : ".";
			Reply(sender, r.Name + way + vehicle + " to " + r.FlyName + " (" + distance + ") at up to " + r.FlySpeed + " m/s" + end);
			Log.Info(r.Name + way + vehicle + " to " + r.FlyName + " at " + r.FlySpeed + " m/s (" + v.Driver + ").");
		}

		private void HandleStopFlight(ulong sender, IMyFaction faction, bool mayManage, CrewRecord r, long identity)
		{
			string why = null;
			if (r == null)
				r = PilotAboard(faction, identity, out why);
			if (r == null)
			{
				Reply(sender, why ?? "That crew member is no longer on your roster.");
				return;
			}

			string p = Rules.StopFlightProblem(r, faction.FactionId, mayManage, identity, OtherLeader(r, identity));
			if (p != null)
			{
				Reply(sender, p);
				return;
			}

			bool was = r.Flying;
			r.Land();
			Publish(r);
			HelmState h;
			if (m_helms.TryGetValue(r.Id, out h))
				Halt(h);
			SayPilot(r, "flight-stopped", string.Empty);
			var helm = HelmOf(r);
			string vehicle = helm != null ? helm.CubeGrid.DisplayName : r.GridName;
			Reply(sender, was ? r.Name + " brings " + vehicle + " to a stop." : r.Name + " had no course set; holding.");
		}

		/// <summary>Everyone of the squad who sits in a seat gets out (user: pilots stay aboard otherwise). With the leader
		/// still seated the rest would board again, so the leader gets out first.</summary>
		private void HandleDisembark(ulong sender, IMyFaction faction, long identity)
		{
			var squad = SquadOf(faction.FactionId, identity);
			if (squad.Count == 0)
			{
				Reply(sender, "You have no squad.");
				return;
			}

			var me = LeaderBody(identity);
			if (me != null && me.Parent is IMyCockpit)
			{
				Reply(sender, "Get out first; your squad gets out with you, and /hh disembark then brings your pilots out too.");
				return;
			}

			var names = new List<string>();
			foreach (var r in squad)
			{
				var body = r.CharacterId != 0 ? MyAPIGateway.Entities.GetEntityById(r.CharacterId) as IMyCharacter : null;
				var seat = body != null ? body.Parent as IMyCockpit : null;
				if (seat == null)
					continue;
				if (r.Flying)
					r.Land();
				Release(r.Id);
				seat.RemovePilot();
				Publish(r);
				names.Add(r.Name);
			}

			Reply(sender, names.Count == 0 ? "Nobody in your squad is aboard anything." : string.Join(", ", names) + (names.Count == 1 ? " gets out." : " get out."));
		}

		private void HandleEscortVehicle(ulong sender, IMyFaction faction, bool mayManage, CrewRecord r, long identity)
		{
			var post = r != null && r.PostId != 0 ? MyAPIGateway.Entities.GetEntityById(r.PostId) as IMyShipController : null;
			var v = post != null ? Vehicle.Of(post) : null;
			var escort = EscortOf(faction.FactionId, identity);
			bool hasLeader = escort.Any(e => e.EscortRank == EscortRank.Leader);
			int vehicles = escort.Count(e => e.IsEscortVehicle);
			string name = post != null ? post.CubeGrid.DisplayName : r != null ? r.GridName : string.Empty;
			bool isStatic = v != null && v.IsStatic;
			var driver = v != null ? v.Driver : HelmDriver.None;
			string p = Rules.EscortVehicleProblem(r, faction.FactionId, mayManage, identity, OtherLeader(r, identity), post != null, hasLeader, vehicles, name, isStatic, driver);
			if (p != null)
			{
				Reply(sender, p);
				return;
			}

			r.Land();
			EscortRules.JoinVehicle(r, identity);
			EscortRules.PlaceVehicles(EscortOf(faction.FactionId, identity).Where(e => e.IsEscortVehicle).ToList());
			PublishEscort(faction.FactionId, identity);
			SayPilot(r, "squad-joined", string.Empty);
			int ring = (int)HelmRules.RingMeters(v.IsRover);
			Reply(sender, r.Name + " brings " + name + " into your escort: covering you while you stay put, patrolling " + ring + " m out while you move.");
			Log.Info(r.Name + " crews " + name + " for " + IdentityName(identity) + "'s escort.");
		}

		private sealed class HelmState
		{
			public readonly DriveWatch Watch = new DriveWatch();
			public Vehicle Vehicle;
			public long HelmId;
			public int RefreshAt;
			public VehicleGoal Goal = VehicleGoal.Stop;
			public int Step;
			public double RushSince;
			public double UnseatedSince = -1;
		}
	}
}
