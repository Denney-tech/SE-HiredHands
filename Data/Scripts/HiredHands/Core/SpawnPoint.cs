namespace HiredHands.Core
{
	/// <summary>Where a crew member's body appears.</summary>
	public enum SpawnPoint
	{
		None = 0,

		/// <summary>Beside its assigned bed or cryo pod.</summary>
		Bed = 1,

		/// <summary>At the respawn point of the grid's medical room or survival kit nearest its post.</summary>
		Medical = 2,

		/// <summary>On a free floor spot beside its post block.</summary>
		Post = 3,
	}
}
