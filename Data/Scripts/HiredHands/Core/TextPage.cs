using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>Server to client: lines to read at leisure under a title (<c>/hh ledger</c>). The client shows them as
	/// the crew screen's Ledger button does: a Rich HUD window, else chat lines.</summary>
	public class TextPage
	{
		public string Title = string.Empty;
		public List<string> Lines = new List<string>();
	}
}
