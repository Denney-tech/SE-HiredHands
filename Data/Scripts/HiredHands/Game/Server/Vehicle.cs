using System;
using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.ModAPI;
using Sandbox.ModAPI.Interfaces;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;
using FlightMode = Sandbox.ModAPI.Ingame.FlightMode;

namespace HiredHands.Game.Server
{
	/// <summary>
	/// A pilot's vehicle and the controls it is flown with, as a player would (Phase 8; .claude/docs/pilot-research.md):
	/// the AI Flight block with an AI Task block's waypoint mission (switched on with the blocks' own "ActivateBehavior"
	/// switch), a Remote Control's autopilot, or, on wheels, the seat's own controls. An active autopilot outranks a
	/// seated cockpit, so the pilot stays seated while it flies.
	/// </summary>
	public sealed class Vehicle
	{
		private const string ActivateBehavior = "ActivateBehavior";

		private static readonly List<IMyCubeGrid> s_grids = new List<IMyCubeGrid>();

		private static readonly List<IMySlimBlock> s_blocks = new List<IMySlimBlock>();

		private static readonly List<IHitInfo> s_hits = new List<IHitInfo>();

		private Vector3D m_aimed;

		private bool m_aiming;

		private RoverInput m_input;

		private Vehicle()
		{
		}

		/// <summary>The seat or remote control the pilot works it from.</summary>
		public IMyShipController Helm { get; private set; }

		public HelmDriver Driver { get; private set; }

		public IMyCubeGrid Grid
		{
			get { return Helm.CubeGrid; }
		}

		public bool IsRover
		{
			get { return Driver == HelmDriver.Rover; }
		}

		/// <summary>Whether the grid is a station (it can't fly).</summary>
		public bool IsStatic { get; private set; }

		/// <summary>Whether it is moving under our orders (a goal was set since the last stop).</summary>
		public bool Driving { get; private set; }

		/// <summary>Where the vehicle is: its helm.</summary>
		public Vector3D Position
		{
			get { return Helm.GetPosition(); }
		}

		/// <summary>The "up" here: away from the planet, else the helm's own up in space.</summary>
		public Vector3D Up
		{
			get
			{
				float interference;
				var g = MyAPIGateway.Physics.CalculateNaturalGravityAt(Position, out interference);
				return g.LengthSquared() > 0.01 ? -Vector3D.Normalize(g) : Helm.WorldMatrix.Up;
			}
		}

		private IMyRemoteControl Remote { get; set; }

		private IMyFlightMovementBlock Flight { get; set; }

		private IMyBasicMissionBlock Task { get; set; }

		private IMyBasicMissionAutopilot Mission { get; set; }

		/// <summary>The vehicle the helm belongs to, with the driver the pilot picks (<see cref="HelmRules.Driver"/>); null
		/// when the helm isn't a working ship controller.</summary>
		public static Vehicle Of(IMyTerminalBlock helmBlock)
		{
			return Of(helmBlock, null);
		}

		/// <summary>The vehicle looked at again (its blocks may have changed), carrying on what it was doing under
		/// <paramref name="previous"/> at the same helm: still driving, toward the same waypoint.</summary>
		public static Vehicle Of(IMyTerminalBlock helmBlock, Vehicle previous)
		{
			var helm = helmBlock as IMyShipController;
			if (helm == null || helm.MarkedForClose || helm.CubeGrid == null)
				return null;
			var v = new Vehicle { Helm = helm, IsStatic = helm.CubeGrid.IsStatic };
			bool wheels = false;
			double lift = 0;
			float interference;
			var gravity = MyAPIGateway.Physics.CalculateNaturalGravityAt(helm.GetPosition(), out interference);
			var up = gravity.LengthSquared() > 0.01 ? -Vector3D.Normalize(gravity) : Vector3D.Zero;
			s_grids.Clear();
			MyAPIGateway.GridGroups.GetGroup(helm.CubeGrid, GridLinkTypeEnum.Mechanical, s_grids);

			// The helm's own grid first, so its AI blocks and Remote Control win over a subgrid's (a drone on a rotor).
			s_grids.Remove(helm.CubeGrid);
			s_grids.Insert(0, helm.CubeGrid);
			foreach (var g in s_grids)
			{
				s_blocks.Clear();
				g.GetBlocks(s_blocks, b => b.FatBlock != null);
				foreach (var slim in s_blocks)
				{
					var b = slim.FatBlock;
					if (!b.IsFunctional)
						continue;
					var thrust = b as IMyThrust;
					if (thrust != null && thrust.IsWorking && up != Vector3D.Zero && Vector3D.Dot(thrust.WorldMatrix.Backward, up) > 0.7)
						lift += thrust.MaxEffectiveThrust;
					if (b is IMyMotorSuspension)
						wheels = true;
					var flight = b as IMyFlightMovementBlock;
					if (flight != null && v.Flight == null)
						v.Flight = flight;
					var task = b as IMyBasicMissionBlock;
					IMyBasicMissionAutopilot mission;
					if (task != null && v.Mission == null && task.Components.TryGet(out mission) && mission != null)
					{
						v.Task = task;
						v.Mission = mission;
					}

					var remote = b as IMyRemoteControl;
					if (remote != null && v.Remote == null)
						v.Remote = remote;
				}
			}

			double weight = helm.CalculateShipMass().PhysicalMass * gravity.Length();
			v.Driver = HelmRules.Driver(v.Flight != null && v.Mission != null, v.Remote != null, wheels && helm is IMyCockpit, up != Vector3D.Zero, lift > weight);
			if (previous != null && previous.Helm == helm && previous.Driver == v.Driver)
			{
				v.Driving = previous.Driving;
				v.m_aimed = previous.m_aimed;
				v.m_aiming = previous.m_aiming;
				v.m_input = previous.m_input;
			}

			return v;
		}

		/// <summary>Sends it toward <paramref name="goal"/> at <paramref name="speed"/> m/s. A ship's waypoint is set
		/// again only when the goal moved <see cref="HelmRules.ReaimMeters"/>; a rover steers every update.</summary>
		/// <param name="pilotSeated">A rover moves only with its pilot in the seat; ships fly on without one.</param>
		public void Go(Vector3D goal, int speed, string name, bool pilotSeated, double arrive)
		{
			Driving = true;
			switch (Driver)
			{
				case HelmDriver.AiBlocks:
					if (m_aiming && Vector3D.Distance(m_aimed, goal) < HelmRules.ReaimMeters)
						return;
					Mission.ClearWaypoints();
					Mission.SetMode(FlightMode.OneWay);
					Mission.AddWaypoint(MyAPIGateway.Session.GPS.Create(name, string.Empty, goal, false, true));
					Mission.IsSelected = true;
					// Switched on as a player would (ships are often saved with their AI blocks off).
					Task.Enabled = true;
					Flight.Enabled = true;
					Flight.SpeedLimit = speed;
					Flight.CollisionAvoidance = true;
					Task.SetValueBool(ActivateBehavior, true);
					Flight.SetValueBool(ActivateBehavior, true);
					break;
				case HelmDriver.RemoteControl:
					if (m_aiming && Remote.IsAutoPilotEnabled && Vector3D.Distance(m_aimed, goal) < HelmRules.ReaimMeters)
						return;
					Remote.ClearWaypoints();
					Remote.AddWaypoint(goal, name);
					Remote.FlightMode = FlightMode.OneWay;
					Remote.SpeedLimit = speed;
					Remote.SetCollisionAvoidance(true);
					Remote.SetDockingMode(false);
					Remote.SetAutoPilotEnabled(true);
					break;
				case HelmDriver.Rover:
					m_input = pilotSeated ? Steer(goal, speed, arrive) : new RoverInput { Brake = true };
					Apply();
					return;
			}

			m_aimed = goal;
			m_aiming = true;
		}

		/// <summary>Stops where it is: autopilot off with the dampeners on, or the rover's handbrake.</summary>
		public void Stop()
		{
			Driving = false;
			m_aiming = false;
			switch (Driver)
			{
				case HelmDriver.AiBlocks:
					Flight.SetValueBool(ActivateBehavior, false);
					Task.SetValueBool(ActivateBehavior, false);
					break;
				case HelmDriver.RemoteControl:
					Remote.SetAutoPilotEnabled(false);
					Remote.ClearWaypoints();
					break;
				case HelmDriver.Rover:
					m_input = new RoverInput { Brake = true };
					Apply();
					break;
			}

			if (Helm.CanControlShip)
				Helm.DampenersOverride = true;
		}

		/// <summary>A rover's controls go to its seat every tick, as a player holds the keys.</summary>
		public void Hold()
		{
			if (Driver == HelmDriver.Rover)
				Apply();
		}

		/// <summary>How far it is to <paramref name="point"/>: along the ground for a rover (its helm may ride metres
		/// above the wheels; <see cref="Steer"/> measures the same way), straight for a ship.</summary>
		public double DistanceTo(Vector3D point)
		{
			return IsRover ? Vector3D.Reject(point - Position, Up).Length() : Vector3D.Distance(Position, point);
		}

		/// <summary>Whether <paramref name="entity"/> rides on this vehicle (its grid group).</summary>
		public bool Carries(IMyEntity entity)
		{
			var block = entity as IMyCubeBlock;
			var grid = block != null ? block.CubeGrid : entity as IMyCubeGrid;
			return grid != null && MyAPIGateway.GridGroups.HasConnection(grid, Grid, GridLinkTypeEnum.Mechanical);
		}

		private void Apply()
		{
			Helm.HandBrake = m_input.Brake;
			Helm.MoveAndRotate(new Vector3((float)m_input.Steer, 0f, (float)-m_input.Throttle), Vector2.Zero, 0f);
		}

		/// <summary>The pilot's hands on a rover's controls (<see cref="RoverControl"/>): bearing, speed, slope and a look
		/// ahead along the helm's forward for anything that isn't this vehicle.</summary>
		private RoverInput Steer(Vector3D goal, int speed, double arrive)
		{
			var m = Helm.WorldMatrix;
			var up = Up;
			var forward = Vector3D.Reject(m.Forward, up);
			if (forward.LengthSquared() < 1e-6)
				return new RoverInput { Brake = true };
			forward.Normalize();
			var right = Vector3D.Cross(forward, up);
			var to = Vector3D.Reject(goal - Position, up);
			double distance = to.Length();
			double error = Math.Atan2(Vector3D.Dot(to, right), Vector3D.Dot(to, forward));
			var velocity = Grid.Physics != null ? (Vector3D)Grid.Physics.LinearVelocity : Vector3D.Zero;
			double forwardSpeed = Vector3D.Dot(velocity, forward);
			double slope = Math.Asin(Math.Max(-1, Math.Min(1, Vector3D.Dot(Vector3D.Normalize(m.Forward), up))));
			return RoverControl.Drive(error, distance, forwardSpeed, speed, arrive, Ahead(m.Forward, forwardSpeed), slope);
		}

		/// <summary>Metres to the first thing ahead within stopping distance plus a margin, ignoring this vehicle.</summary>
		private double Ahead(Vector3D direction, double speed)
		{
			double range = (speed * speed / (2 * RoverControl.BrakingMetersPerSecond2)) + RoverControl.ClearanceMeters + 10;
			var from = Position + (Up * 1.0);
			var to = from + (Vector3D.Normalize(direction) * range);
			s_hits.Clear();
			MyAPIGateway.Physics.CastRay(from, to, s_hits);
			foreach (var hit in s_hits)
			{
				var e = hit.HitEntity != null ? hit.HitEntity.GetTopMostParent() : null;
				if (e != null && Carries(e))
					continue;
				return hit.Fraction * range;
			}

			return double.PositiveInfinity;
		}
	}
}
