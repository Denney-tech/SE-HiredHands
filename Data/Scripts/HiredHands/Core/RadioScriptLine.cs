namespace HiredHands.Core
{
	/// <summary>One line of a cast conversation: who says it (an index into the speakers given) and the text.</summary>
	public class RadioScriptLine
	{
		public int Speaker;
		public string Text = string.Empty;
	}
}
