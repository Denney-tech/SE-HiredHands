namespace HiredHands.Core
{
	/// <summary>What the pilot does with a rover's controls this update: steer (right positive, -1 to 1), throttle (forward
	/// positive, -1 to 1) and the brake.</summary>
	public struct RoverInput
	{
		public double Steer;
		public double Throttle;
		public bool Brake;
	}
}
