using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>Who is talking, for matching line sets: the role, the character's gender and its model names (the
	/// character definition's name and subtype; usually the same).</summary>
	public class RadioSpeaker
	{
		public CrewRole Role;

		/// <summary>The first name, for "{0}" in conversations.</summary>
		public string Name = string.Empty;
		public string Gender = string.Empty;
		public List<string> Models = new List<string>();

		/// <summary>Its mood (<see cref="Morale.MoodOf"/>): empty, content or unhappy.</summary>
		public string Mood = string.Empty;
	}
}
