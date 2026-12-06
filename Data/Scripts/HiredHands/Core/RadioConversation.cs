using System.Collections.Generic;
using System.Xml.Serialization;

namespace HiredHands.Core
{
	/// <summary>
	/// A short exchange between crew in free time (user, 2026-11-27: conversations in clusters, a pause between
	/// lines). Each <see cref="Parts"/> entry is one speaker, matched like a line set; each line names its part
	/// (1 = the first). "{0}" in a line is the first name of whoever spoke the line before (for the first line, of the
	/// next speaker).
	/// </summary>
	public class RadioConversation
	{
		public const int MaxParts = 4;

		[XmlAttribute]
		public string Name = string.Empty;

		[XmlArrayItem("Part")]
		public List<RadioConversationPart> Parts = new List<RadioConversationPart>();

		[XmlArrayItem("Line")]
		public List<RadioLineEntry> Lines = new List<RadioLineEntry>();
	}
}
