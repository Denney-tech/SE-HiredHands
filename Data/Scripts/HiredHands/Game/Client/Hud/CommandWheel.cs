using HiredHands.Core;
using RichHudFramework.UI;
using RichHudFramework.UI.Client;
using VRageMath;

namespace HiredHands.Game.Client.Hud
{
	/// <summary>
	/// The command wheel (user, 2026-12-06): shown while the wheel key is held. The mouse picks a slice by the way it
	/// moves (Rich HUD's gesture input), so the view stays where the player aimed for an attack or mine order; letting
	/// go gives the highlighted order. Slices come from <see cref="WheelMenu"/>.
	/// </summary>
	public class CommandWheel
	{
		private readonly RadialSelectionBox<ScrollBoxEntry<Label>, Label> m_box;

		public CommandWheel(HudParentBase parent)
		{
			m_box = new RadialSelectionBox<ScrollBoxEntry<Label>, Label>(parent)
			{
				Size = new Vector2(420f, 420f),
				UseGestureInput = true,
				CursorSensitivity = 1f,
				MaxEntryCount = WheelMenu.Entries.Count,
				BackgroundColor = new Color(20, 26, 34, 200),
				HighlightColor = new Color(70, 110, 140, 230),
				Visible = false,
			};
			foreach (var e in WheelMenu.Entries)
				m_box.Add(new Label { Text = e.Label, Format = GlyphFormat.Blueish.WithSize(1.1f) });
		}

		public bool IsOpen
		{
			get { return m_box.Visible; }
		}

		public void Open()
		{
			m_box.ClearHighlight();
			m_box.Visible = true;
		}

		/// <summary>Hides the wheel and returns the slice picked, or null when none was.</summary>
		public WheelEntry Close()
		{
			int i = m_box.HighlightIndex;
			m_box.Visible = false;
			m_box.ClearHighlight();
			return i >= 0 && i < WheelMenu.Entries.Count ? WheelMenu.Entries[i] : null;
		}
	}
}
