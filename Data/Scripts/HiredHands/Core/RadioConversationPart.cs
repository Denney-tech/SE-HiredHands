using System.Collections.Generic;
using System.Xml.Serialization;

namespace HiredHands.Core
{
	/// <summary>Who may speak one part of a conversation: any of the models, genders and roles listed (an empty list
	/// matches everyone), as in a <see cref="RadioLineSet"/>.</summary>
	public class RadioConversationPart
	{
		[XmlArrayItem("Model")]
		public List<string> Models = new List<string>();

		[XmlArrayItem("Gender")]
		public List<string> Genders = new List<string>();

		[XmlArrayItem("Role")]
		public List<string> Roles = new List<string>();
	}
}
