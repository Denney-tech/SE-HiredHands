namespace HiredHands.Core
{
	/// <summary>
	/// One radio endpoint as the game's antenna system sees it: an antenna, laser antenna or beacon block, or a
	/// human character's suit antenna. Filled by the game layer; read by <see cref="RadioReach"/>.
	/// </summary>
	public class RadioNode
	{
		public long Id;
		public double X;
		public double Y;
		public double Z;

		/// <summary>The broadcaster is switched on and working, so range queries find it.</summary>
		public bool Broadcasting;

		/// <summary>Broadcast radius in metres; used only while <see cref="Broadcasting"/>.</summary>
		public double Radius;

		/// <summary>The node has a working receiver (beacons have none).</summary>
		public bool Receives;

		/// <summary>The speaker may relay through this node: its owner is not neutral or hostile to the speaker.</summary>
		public bool Relays;

		/// <summary>The connected partner of a laser antenna, otherwise 0.</summary>
		public long LaserPartnerId;

		/// <summary>The logical grid group this node sits in (a seated character's seat grid), or 0 for none.</summary>
		public long GroupId;

		/// <summary>The grid a block node sits on, or 0 for a character.</summary>
		public long GridId;

		/// <summary>The mechanical grid group of <see cref="GridId"/>, or 0.</summary>
		public long MechGroupId;

		/// <summary>For a character: the human player's identity, otherwise 0.</summary>
		public long ListenerId;

		/// <summary>For a seated character: the seat's grid and that grid's mechanical group, otherwise 0.</summary>
		public long SeatGridId;
		public long SeatMechGroupId;

		public bool IsCharacter
		{
			get { return ListenerId != 0; }
		}
	}
}
