namespace HiredHands.Core
{
	/// <summary>
	/// Where a crew member appears (user, 2026-11-27): the first deployment after hiring at a medical room or survival
	/// kit; later ones at its assigned bed or cryo pod, else a medical room; with neither, beside its post.
	/// </summary>
	public static class SpawnRules
	{
		public static SpawnPoint Choose(bool firstDeployment, bool bedUsable, bool medicalUsable, bool postSpotFound)
		{
			if (!firstDeployment && bedUsable)
				return SpawnPoint.Bed;
			if (medicalUsable)
				return SpawnPoint.Medical;
			return postSpotFound ? SpawnPoint.Post : SpawnPoint.None;
		}
	}
}
