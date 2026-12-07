using System;
using System.Collections.Generic;
using HiredHands.Core;
using RichHudFramework.UI;
using RichHudFramework.UI.Client;
using VRageMath;

namespace HiredHands.Game.Client.Hud
{
	/// <summary>
	/// The quick menu shown when the player presses Use on a crew member (user, 2026-12-06): its name and title and a
	/// button per <see cref="QuickMenu"/> entry, beside the crosshair. A click picks one; Escape, walking away or
	/// looking elsewhere for long closes it.
	/// </summary>
	public class QuickMenuBox
	{
		private readonly TexturedBox m_back;
		private readonly HudChain m_chain;
		private readonly Label m_title;
		private readonly List<LabelBoxButton> m_buttons = new List<LabelBoxButton>();
		private readonly Action<QuickAction, CrewContact> m_picked;
		private CrewContact m_contact;

		public QuickMenuBox(HudParentBase parent, Action<QuickAction, CrewContact> picked)
		{
			m_picked = picked;
			m_back = new TexturedBox(parent)
			{
				Color = new Color(20, 26, 34, 220),
				Offset = new Vector2(180f, 0f),
				Visible = false,
			};
			m_chain = new HudChain(true, m_back)
			{
				SizingMode = HudChainSizingModes.FitMembersOffAxis | HudChainSizingModes.FitChainBoth,
				Spacing = 4f,
				Padding = new Vector2(12f, 12f),
			};
			m_title = new Label { Format = GlyphFormat.White.WithSize(1.05f), AutoResize = true };
			m_chain.Add(m_title);
		}

		public bool IsOpen
		{
			get { return m_back.Visible; }
		}

		/// <summary>The crew member the menu is for, while open.</summary>
		public CrewContact Contact
		{
			get { return IsOpen ? m_contact : null; }
		}

		public void Open(CrewContact c)
		{
			m_contact = c;
			m_title.Text = c.Name + ", " + c.Title;
			foreach (var b in m_buttons)
				m_chain.Remove(x => x.Element == b);
			m_buttons.Clear();
			foreach (var a in QuickMenu.Entries(c))
			{
				var action = a;
				var b = new LabelBoxButton { Text = QuickMenu.Label(a), Format = GlyphFormat.Blueish, Height = 30f, Color = new Color(42, 54, 66, 230), HighlightColor = new Color(70, 110, 140, 240) };
				b.MouseInput.LeftClicked += (sender, args) => Pick(action);
				m_buttons.Add(b);
				m_chain.Add(b);
			}

			m_back.Size = m_chain.Size;
			m_back.Visible = true;
		}

		public void Close()
		{
			m_back.Visible = false;
			m_contact = null;
		}

		/// <summary>Every frame while open: keeps the background around the list.</summary>
		public void Update()
		{
			if (IsOpen)
				m_back.Size = m_chain.Size;
		}

		private void Pick(QuickAction a)
		{
			var c = m_contact;
			Close();
			if (c != null && m_picked != null)
				m_picked(a, c);
		}
	}
}
