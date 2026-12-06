namespace HiredHands.Core.Ui
{
	/// <summary>One thing the game layer paints: a solid box or a line of text.</summary>
	public struct DrawItem
	{
		public DrawKind Kind;
		public Rect Rect;
		public Rgba Color;
		public string Text;
		public TextAlign Align;
		public float Scale;

		/// <summary>Clip children to this rectangle (lists); Clip.W == 0 means none.</summary>
		public Rect Clip;
	}
}
