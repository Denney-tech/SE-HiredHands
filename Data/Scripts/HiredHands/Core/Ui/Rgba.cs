namespace HiredHands.Core.Ui
{
	public struct Rgba
	{
		public byte R;
		public byte G;
		public byte B;
		public byte A;

		public Rgba(byte r, byte g, byte b, byte a = 255)
		{
			R = r;
			G = g;
			B = b;
			A = a;
		}

		/// <summary>Plain HSV in [0,1] to RGB, for the colour preview swatch.</summary>
		public static Rgba FromHsv(float h, float s, float v)
		{
			h = ((h % 1f) + 1f) % 1f;
			s = s < 0f ? 0f : (s > 1f ? 1f : s);
			v = v < 0f ? 0f : (v > 1f ? 1f : v);
			float c = v * s;
			float hp = h * 6f;
			float x = c * (1f - System.Math.Abs((hp % 2f) - 1f));
			float r = 0f;
			float g = 0f;
			float b = 0f;
			switch ((int)hp)
			{
				case 0:
					r = c;
					g = x;
					break;
				case 1:
					r = x;
					g = c;
					break;
				case 2:
					g = c;
					b = x;
					break;
				case 3:
					g = x;
					b = c;
					break;
				case 4:
					r = x;
					b = c;
					break;
				default:
					r = c;
					b = x;
					break;
			}

			float m = v - c;
			return new Rgba(ToByte(r + m), ToByte(g + m), ToByte(b + m));
		}

		private static byte ToByte(float f)
		{
			int i = (int)System.Math.Round(f * 255f);
			return (byte)(i < 0 ? 0 : (i > 255 ? 255 : i));
		}
	}
}
