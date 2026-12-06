using System;

namespace HiredHands.Core
{
	/// <summary>
	/// Pilots (Phase 8; user decisions 2026-11-27). Ships stay player-owned; a posted pilot flies its helm's ship or drives
	/// its rover on orders, a squad pilot does the leader's (staying aboard unless the squad disembarks), and an escort's
	/// vehicle holds a position covering the VIP while the VIP stays put, patrols a wider ring than the foot patrol while
	/// the VIP moves, and rushes threats zigzagging.
	/// </summary>
	public static class HelmRules
	{
		/// <summary>An escort vehicle's patrol ring around the VIP (user): rovers and ships.</summary>
		public const double RoverRingMeters = 100;

		public const double ShipRingMeters = 200;

		/// <summary>Points on the ring the patrol drives between, spaced evenly.</summary>
		public const int RingPoints = 8;

		/// <summary>A rushing vehicle stops this far from the threat; its turrets do the fighting.</summary>
		public const double RushStandoffMeters = 50;

		/// <summary>The zigzag's swing either side of the course, and the time from one side to the other.</summary>
		public const double ZigzagMeters = 15;

		public const double ZigzagSeconds = 3;

		/// <summary>A following vehicle keeps about this far from its player.</summary>
		public const double FollowRoverMeters = 25;

		public const double FollowShipMeters = 60;

		/// <summary>Within this of its goal a vehicle has arrived.</summary>
		public const double ArriveRoverMeters = 8;

		public const double ArriveShipMeters = 25;

		/// <summary>A ship's waypoint is set again when its goal moved this far.</summary>
		public const double ReaimMeters = 10;

		/// <summary>No metre of progress toward the goal for this long: "can't get through" (user).</summary>
		public const double StuckSeconds = 15;

		public const double ProgressMeters = 1;

		/// <summary>The VIP counts as moving after this much travel within <see cref="VipMovingSeconds"/>.</summary>
		public const double VipMovingMeters = 10;

		public const double VipMovingSeconds = 10;

		/// <summary>A flight waits this long for a deployed pilot to sit at its helm, then is called off.</summary>
		public const double SeatSeconds = 120;

		/// <summary>The drivers in the order the pilot picks them: wheels on the ground in natural gravity without enough
		/// lift to hover drive as a rover; otherwise the AI Flight + Task pair, else a Remote Control (plan; my call).</summary>
		public static HelmDriver Driver(bool hasAiPair, bool hasRemote, bool hasWheels, bool naturalGravity, bool canHover)
		{
			bool rover = hasWheels && naturalGravity;
			if (rover && !canHover)
				return HelmDriver.Rover;
			if (hasAiPair)
				return HelmDriver.AiBlocks;
			if (hasRemote)
				return HelmDriver.RemoteControl;
			return rover ? HelmDriver.Rover : HelmDriver.None;
		}

		/// <summary>The speed to fly at: what was asked, never above the tier's limit (Cadet, Navigator, Ace); 0 asks for
		/// the limit itself.</summary>
		public static int Speed(int requested, int tierMax)
		{
			if (tierMax <= 0)
				return Math.Max(1, requested);
			return requested <= 0 ? tierMax : Math.Min(requested, tierMax);
		}

		/// <summary>The vehicle's goal: an escort's is the leader's call, a squad pilot's the squad order (or the flight
		/// order while the leader rides along), a posted pilot's its flight order.</summary>
		public static VehicleGoal Goal(HelmSituation s)
		{
			if (s.EscortVehicle)
				return s.Threat ? VehicleGoal.Rush : s.VipMoving ? VehicleGoal.Patrol : VehicleGoal.Cover;
			if (s.InSquad && !s.LeaderAboard)
			{
				switch (s.Order)
				{
					case SquadOrder.Hold:
					case SquadOrder.Mine:
					case SquadOrder.Salvage:
					case SquadOrder.Forage:
						return VehicleGoal.Stop; // field jobs: the vehicle stays, its cargo takes the haul
					case SquadOrder.Explore:
						return VehicleGoal.Scout;
					case SquadOrder.Attack:
						return s.Threat ? VehicleGoal.Rush : VehicleGoal.Follow;
					default:
						return VehicleGoal.Follow;
				}
			}

			return s.Flying ? VehicleGoal.GoTo : VehicleGoal.Stop;
		}

		public static double RingMeters(bool rover)
		{
			return rover ? RoverRingMeters : ShipRingMeters;
		}

		public static double ArriveMeters(bool rover)
		{
			return rover ? ArriveRoverMeters : ArriveShipMeters;
		}

		public static double FollowMeters(bool rover)
		{
			return rover ? FollowRoverMeters : FollowShipMeters;
		}

		/// <summary>
		/// The angle (radians, around the VIP) of ring point <paramref name="step"/> for vehicle <paramref name="place"/>
		/// of <paramref name="count"/>: vehicles start evenly spaced and drive the ring in the same direction.
		/// </summary>
		public static double RingAngle(int place, int count, int step)
		{
			double spacing = count > 0 ? (double)Math.Max(0, place) / count : 0;
			return 2 * Math.PI * (((double)step / RingPoints) + spacing);
		}

		/// <summary>Where a vehicle covering a VIP who stays put waits: half its ring out, at its place's angle.</summary>
		public static double CoverMeters(bool rover)
		{
			return RingMeters(rover) / 2;
		}

		/// <summary>The zigzag's sideways offset (metres, right positive) <paramref name="seconds"/> into a rush.</summary>
		public static double Zigzag(double seconds)
		{
			return ZigzagMeters * Math.Sin(Math.PI * seconds / ZigzagSeconds);
		}

		/// <summary>The next ring point once the vehicle reached <paramref name="step"/>.</summary>
		public static int NextStep(int step)
		{
			return (step + 1) % RingPoints;
		}
	}
}
