namespace HiredHands.Core.Ui
{
	/// <summary>Axis-aligned rectangle in the screen's normalized coordinates (origin top left).</summary>
	public struct Rect
	{
		public float X;
		public float Y;
		public float W;
		public float H;

		public Rect(float x, float y, float w, float h)
		{
			X = x;
			Y = y;
			W = w;
			H = h;
		}

		public float Right
		{
			get { return X + W; }
		}

		public float Bottom
		{
			get { return Y + H; }
		}

		public float CenterX
		{
			get { return X + (W / 2f); }
		}

		public float CenterY
		{
			get { return Y + (H / 2f); }
		}

		public bool Contains(float x, float y)
		{
			return x >= X && x < Right && y >= Y && y < Bottom;
		}

		public Rect Inset(float dx, float dy)
		{
			return new Rect(X + dx, Y + dy, W - (2f * dx), H - (2f * dy));
		}
	}
}
