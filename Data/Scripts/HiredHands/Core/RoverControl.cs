using System;

namespace HiredHands.Core
{
	/// <summary>
	/// A pilot driving a rover with the cockpit's controls, as a player does (Phase 8; user, 2026-11-27): steer straight at
	/// the goal, slow on slopes, in turns and coming in, and brake when something is ahead within stopping distance. There
	/// is no pathfinding for vehicles; <see cref="DriveWatch"/> reports when it can't get through.
	/// </summary>
	public static class RoverControl
	{
		/// <summary>The heading error at which the wheels are at full lock (30°).</summary>
		public const double FullLockRadians = Math.PI / 6;

		/// <summary>Slower than this in a sharp turn (over 45°).</summary>
		public const double TurnMetersPerSecond = 5;

		public const double SharpTurnRadians = Math.PI / 4;

		/// <summary>Uphill steeper than this (20°): half speed.</summary>
		public const double SteepRadians = Math.PI / 9;

		/// <summary>The braking the pilot counts on, m/s².</summary>
		public const double BrakingMetersPerSecond2 = 2;

		/// <summary>A gap kept to whatever is ahead, on top of the stopping distance.</summary>
		public const double ClearanceMeters = 5;

		/// <param name="headingError">The goal's bearing from straight ahead, radians, right positive.</param>
		/// <param name="distance">Metres to the goal.</param>
		/// <param name="speed">Forward speed, m/s.</param>
		/// <param name="limit">The speed limit, m/s.</param>
		/// <param name="arrive">Within this of the goal, stop.</param>
		/// <param name="obstacle">Metres to the nearest thing ahead (<see cref="double.PositiveInfinity"/> for none).</param>
		/// <param name="slope">The climb ahead, radians (downhill negative).</param>
		public static RoverInput Drive(double headingError, double distance, double speed, double limit, double arrive, double obstacle, double slope)
		{
			var input = default(RoverInput);
			if (distance <= arrive)
			{
				input.Brake = true;
				return input;
			}

			input.Steer = Math.Max(-1, Math.Min(1, headingError / FullLockRadians));
			double target = Math.Max(1, limit);
			if (slope > SteepRadians)
				target = Math.Max(TurnMetersPerSecond, target / 2);
			if (Math.Abs(headingError) > SharpTurnRadians)
				target = Math.Min(target, TurnMetersPerSecond);
			target = Math.Min(target, Math.Sqrt(2 * BrakingMetersPerSecond2 * (distance - arrive)) + 1);

			double stopping = (speed * speed / (2 * BrakingMetersPerSecond2)) + ClearanceMeters;
			if (obstacle <= stopping)
			{
				input.Brake = speed > 0.5;
				return input;
			}

			if (speed < target - 0.5)
				input.Throttle = 1;
			else if (speed > target + 4)
				input.Brake = true;
			return input;
		}
	}
}
