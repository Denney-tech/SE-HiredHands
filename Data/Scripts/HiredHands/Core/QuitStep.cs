namespace HiredHands.Core
{
	/// <summary>One day's end of the quitting check (<see cref="Morale.Quitting"/>).</summary>
	public class QuitStep
	{
		public int LowDays;

		public bool Notice;

		/// <summary>It gives notice today ("giving-notice").</summary>
		public bool GivesNotice;

		/// <summary>It takes back its notice today ("staying").</summary>
		public bool Withdrawn;

		/// <summary>It leaves today ("quitting").</summary>
		public bool Quits;
	}
}
