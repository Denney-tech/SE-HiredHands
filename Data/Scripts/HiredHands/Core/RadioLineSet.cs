using System.Collections.Generic;
using System.Xml.Serialization;

namespace HiredHands.Core
{
	/// <summary>
	/// Lines for the crew members it matches: any of <see cref="Models"/> (character definition names or subtypes),
	/// any of <see cref="Genders"/> (the character definition's Gender: Male, Female, or whatever a mod sets) and any of
	/// <see cref="Roles"/>. An empty list matches everyone. A <see cref="Replace"/> set takes over the events it has
	/// lines for: other sets' lines for those events aren't used for the crew it matches (user, 2026-11-27).
	/// </summary>
	public class RadioLineSet
	{
		/// <summary>Shown in the server log only.</summary>
		[XmlAttribute]
		public string Name = string.Empty;

		[XmlAttribute]
		public bool Replace;

		[XmlArrayItem("Model")]
		public List<string> Models = new List<string>();

		[XmlArrayItem("Gender")]
		public List<string> Genders = new List<string>();

		[XmlArrayItem("Role")]
		public List<string> Roles = new List<string>();

		[XmlArrayItem("Line")]
		public List<RadioLineEntry> Lines = new List<RadioLineEntry>();
	}
}
