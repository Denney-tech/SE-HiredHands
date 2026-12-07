using System;
using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.ModAPI;
using VRage.Game.ModAPI;
using VRage.Input;
using VRage.ModAPI;
using VRageMath;

namespace HiredHands.Game.Client
{
	/// <summary>
	/// Squad orders from the player's side (Phase 7): the "/hh" order words and the order keys (Ctrl+Alt+F/H/A/R, and
	/// M/G/E for the field jobs, by default, rebound in the mod's local storage file <see cref="KeyBindings.FileName"/>).
	/// An attack or salvage order names what the player aims at, a mine order the spot, found with a ray from the
	/// camera; the server checks them again.
	/// </summary>
	public class SquadInput
	{
		/// <summary>How far the attack ray reaches: as far as an attack order may (<see cref="SquadRules.AttackMeters"/>).</summary>
		private const double AimMeters = SquadRules.AttackMeters;

		private readonly List<IHitInfo> m_hits = new List<IHitInfo>();
		private readonly Dictionary<SquadOrder, MyKeys> m_keys = new Dictionary<SquadOrder, MyKeys>();
		private KeyBindings m_bindings = new KeyBindings();

		/// <summary>The order keys as read from <see cref="KeyBindings.FileName"/> (or the defaults): Rich HUD's binds
		/// start from them.</summary>
		public KeyBindings Bindings
		{
			get { return m_bindings; }
		}

		/// <summary>True while Rich HUD's binds give the orders instead (<see cref="Hud.HudControls"/>).</summary>
		public bool Suspended { get; set; }

		public string KeysText
		{
			get { return "Squad order keys: " + m_bindings.Describe() + ". Change them in " + KeyBindings.FileName + " in the mod's storage folder (%AppData%\\SpaceEngineers\\Storage)."; }
		}

		/// <summary>Deletes the key file once Rich HUD's binds have taken its keys over (user, 2026-12-06).</summary>
		public static void RetireKeysFile()
		{
			try
			{
				if (MyAPIGateway.Utilities.FileExistsInLocalStorage(KeyBindings.FileName, typeof(SquadInput)))
				{
					MyAPIGateway.Utilities.DeleteFileInLocalStorage(KeyBindings.FileName, typeof(SquadInput));
					Log.Info(KeyBindings.FileName + " carried over to Rich HUD's key binds and removed.");
				}
			}
			catch (Exception e)
			{
				Log.Error("SquadInput.RetireKeysFile", e);
			}
		}

		/// <summary>Reads the key file, writing the defaults the first time so the player has one to edit.</summary>
		public void Load()
		{
			var problems = new List<string>();
			try
			{
				if (MyAPIGateway.Utilities.FileExistsInLocalStorage(KeyBindings.FileName, typeof(SquadInput)))
				{
					using (var reader = MyAPIGateway.Utilities.ReadFileInLocalStorage(KeyBindings.FileName, typeof(SquadInput)))
						m_bindings = KeyBindings.Parse(reader.ReadToEnd(), problems);
				}
				else
				{
					using (var writer = MyAPIGateway.Utilities.WriteFileInLocalStorage(KeyBindings.FileName, typeof(SquadInput)))
						writer.Write(m_bindings.Write());
				}
			}
			catch (Exception e)
			{
				Log.Error("SquadInput.Load", e);
			}

			m_keys.Clear();
			foreach (var order in KeyBindings.Orders)
			{
				MyKeys key;
				var b = m_bindings.Of(order);
				if (b != null && Enum.TryParse(b.Key, true, out key) && key != MyKeys.None)
					m_keys[order] = key;
				else
					problems.Add(KeyBindings.FileName + ": '" + (b != null ? b.Key : string.Empty) + "' isn't a key name; " + order + " has no key.");
			}

			foreach (var p in problems)
				Log.Info(p);
		}

		/// <summary>Called every frame: an order key pressed (and nothing else open) gives that order.</summary>
		public void Update()
		{
			if (Suspended || m_keys.Count == 0 || MyAPIGateway.Session == null || MyAPIGateway.Session.Player == null)
				return;
			var input = MyAPIGateway.Input;
			if (input == null || MyAPIGateway.Gui.ChatEntryVisible || MyAPIGateway.Gui.IsCursorVisible)
				return;
			foreach (var kv in m_keys)
			{
				if (!input.IsNewKeyPressed(kv.Value))
					continue;
				var b = m_bindings.Of(kv.Key);
				if (b.Ctrl != input.IsAnyCtrlKeyPressed() || b.Alt != input.IsAnyAltKeyPressed() || b.Shift != input.IsAnyShiftKeyPressed())
					continue;
				Give(kv.Key);
				return;
			}
		}

		/// <summary>Sends an order; an attack or salvage names what the player aims at (0 when nothing, and the server
		/// says so), a mine order the aimed spot (by key: whatever ore is there).</summary>
		public void Give(SquadOrder order)
		{
			Give(order, string.Empty);
		}

		/// <param name="ore">The ore a mine order asks for, as the player typed it; empty for what is aimed at.</param>
		public void Give(SquadOrder order, string ore)
		{
			var q = new Request { Kind = RequestKind.SquadOrder, Order = order, Name = ore ?? string.Empty };
			if (order == SquadOrder.Attack || order == SquadOrder.Salvage || order == SquadOrder.Mine)
				q.BlockId = AimedAt(); // a mine order aimed at a grid sets its posted miners' ore
			Vector3D spot;
			if ((order == SquadOrder.Mine || order == SquadOrder.Forage) && TryAimedSpot(out spot))
			{
				q.Flag = true;
				q.X = spot.X;
				q.Y = spot.Y;
				q.Z = spot.Z;
			}

			ClientCore.Send(q);
		}

		/// <summary>Whether the entity is the player or what the player is in (their seat's ship).</summary>
		/// <summary>The character, block (with a body of its own) or grid at the centre of the view, or 0.</summary>
		public long AimedAt()
		{
			var camera = MyAPIGateway.Session.Camera;
			if (camera == null)
				return 0;
			var from = camera.WorldMatrix.Translation;
			var direction = camera.WorldMatrix.Forward;
			var me = MyAPIGateway.Session.Player.Character;
			m_hits.Clear();
			MyAPIGateway.Physics.CastRay(from, from + (direction * AimMeters), m_hits);
			foreach (var hit in m_hits)
			{
				var e = hit.HitEntity;
				if (e == null || IsOwn(e, me))
					continue;
				var grid = e as IMyCubeGrid;
				if (grid == null)
					return e is IMyCharacter ? e.EntityId : e.GetTopMostParent().EntityId;
				var cell = grid.WorldToGridInteger(hit.Position + (direction * 0.05));
				var slim = grid.GetCubeBlock(cell);
				return slim != null && slim.FatBlock != null ? slim.FatBlock.EntityId : grid.EntityId;
			}

			return 0;
		}

		private static bool IsOwn(IMyEntity e, IMyEntity me)
		{
			return me != null && (e == me || e.GetTopMostParent() == me.GetTopMostParent());
		}

		/// <summary>Where the centre of the view meets the ground (or anything but the player), within reach.</summary>
		private bool TryAimedSpot(out Vector3D spot)
		{
			spot = Vector3D.Zero;
			var camera = MyAPIGateway.Session.Camera;
			if (camera == null)
				return false;
			var from = camera.WorldMatrix.Translation;
			var me = MyAPIGateway.Session.Player.Character;
			m_hits.Clear();
			MyAPIGateway.Physics.CastRay(from, from + (camera.WorldMatrix.Forward * AimMeters), m_hits);
			foreach (var hit in m_hits)
			{
				if (hit.HitEntity == null || IsOwn(hit.HitEntity, me))
					continue;
				spot = hit.Position;
				return true;
			}

			return false;
		}
	}
}
