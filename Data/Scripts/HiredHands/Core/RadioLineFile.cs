using System.Collections.Generic;
using System.Xml.Serialization;

namespace HiredHands.Core
{
	/// <summary>
	/// One RadioLines.xml: line sets for crew radio. The server reads <see cref="RadioLines.ModFilePath"/> from every
	/// loaded mod (this one ships the built-in lines there) and <see cref="RadioLines.WorldFile"/> from the world's
	/// storage, through the game's XML serializer. The README documents the format for mod authors.
	/// </summary>
	public class RadioLineFile
	{
		[XmlArrayItem("Set")]
		public List<RadioLineSet> Sets = new List<RadioLineSet>();

		[XmlArrayItem("Conversation")]
		public List<RadioConversation> Conversations = new List<RadioConversation>();
	}
}
