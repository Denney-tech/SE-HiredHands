using System.Xml.Serialization;

namespace HiredHands.Core
{
	/// <summary>
	/// One line: what it answers (<see cref="Event"/>: "greeted", "banter" or a work report) and its text. "{0}" in the
	/// text is the report's detail; a line with it is used only when there is one. <see cref="Listener"/> limits a
	/// greeting to players of that gender ("Sir" / "Ma'am"). <see cref="Mood"/> limits a line to crew in that mood
	/// (<see cref="Morale.Content"/> or <see cref="Morale.Unhappy"/>; Phase 15). An empty text says nothing, which lets a
	/// Replace set silence an event.
	/// </summary>
	public class RadioLineEntry
	{
		[XmlAttribute]
		public string Event = string.Empty;

		[XmlAttribute]
		public string Listener = string.Empty;

		[XmlAttribute]
		public string Mood = string.Empty;

		[XmlAttribute]
		public string Text = string.Empty;

		/// <summary>In a <see cref="RadioConversation"/>: which part speaks the line (1 = the first).</summary>
		[XmlAttribute]
		public int Part;
	}
}
