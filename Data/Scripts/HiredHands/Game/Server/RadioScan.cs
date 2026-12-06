using System;
using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using LaserStatus = Sandbox.ModAPI.Ingame.MyLaserAntennaStatus;

namespace HiredHands.Game.Server
{
	/// <summary>
	/// Reads the world's radio endpoints into <see cref="RadioNode"/>s for <see cref="RadioReach"/>. Mods cannot call
	/// the game's antenna system, so this collects what it would see: antennas, laser antennas, beacons and human
	/// players' suit antennas. Runs only when a crew member speaks, so a full scan is affordable.
	/// </summary>
	public sealed class RadioScan
	{
		private readonly Dictionary<long, long> m_logical = new Dictionary<long, long>();
		private readonly Dictionary<long, long> m_mechanical = new Dictionary<long, long>();
		private readonly List<IMyCubeGrid> m_tmpGrids = new List<IMyCubeGrid>();
		private readonly HashSet<IMyEntity> m_tmpEntities = new HashSet<IMyEntity>();
		private readonly List<IMyPlayer> m_tmpPlayers = new List<IMyPlayer>();

		/// <summary>Every radio endpoint, with relay rights judged for <paramref name="speakerIdentity"/>.</summary>
		public List<RadioNode> Collect(long speakerIdentity)
		{
			m_logical.Clear();
			m_mechanical.Clear();
			var nodes = new List<RadioNode>();
			m_tmpEntities.Clear();
			MyAPIGateway.Entities.GetEntities(m_tmpEntities, e => e is IMyCubeGrid);
			foreach (var e in m_tmpEntities)
			{
				var grid = (IMyCubeGrid)e;
				if (grid.Physics == null || grid.MarkedForClose)
					continue;
				foreach (var a in grid.GetFatBlocks<IMyRadioAntenna>())
					nodes.Add(Block(a, speakerIdentity, a.IsWorking && a.IsBroadcasting, a.Radius, 0));
				foreach (var l in grid.GetFatBlocks<IMyLaserAntenna>())
				{
					long partner = l.IsWorking && l.Status == LaserStatus.Connected && l.Other != null ? l.Other.EntityId : 0;
					nodes.Add(Block(l, speakerIdentity, false, 0, partner));
				}

				foreach (var b in grid.GetFatBlocks<IMyBeacon>())
				{
					var n = Block(b, speakerIdentity, b.IsWorking, b.Radius, 0);
					n.Receives = false;
					nodes.Add(n);
				}
			}

			m_tmpEntities.Clear();
			m_tmpPlayers.Clear();
			MyAPIGateway.Players.GetPlayers(m_tmpPlayers);
			foreach (var p in m_tmpPlayers)
			{
				var ch = p.Character;
				if (p.IsBot || ch == null || ch.IsDead || ch.MarkedForClose)
					continue;
				var builder = ch.GetObjectBuilder() as MyObjectBuilder_Character;
				var at = ch.GetPosition();
				var n = new RadioNode
				{
					Id = ch.EntityId,
					X = at.X,
					Y = at.Y,
					Z = at.Z,
					Broadcasting = builder != null && builder.EnableBroadcasting,
					Radius = RadioReach.SuitRadioMeters,
					Receives = true,
					Relays = true,
					ListenerId = p.IdentityId,
				};
				var seat = ch.Parent as IMyCubeBlock;
				if (seat != null)
				{
					n.GroupId = Logical(seat.CubeGrid);
					n.SeatGridId = seat.CubeGrid.EntityId;
					n.SeatMechGroupId = Mechanical(seat.CubeGrid);
				}

				nodes.Add(n);
			}

			m_tmpPlayers.Clear();
			return nodes;
		}

		/// <summary>A stable key for the grid's logical group (grids joined by rotors, pistons or connectors).</summary>
		public long Logical(IMyCubeGrid grid)
		{
			return GroupKey(grid, GridLinkTypeEnum.Logical, m_logical);
		}

		private long Mechanical(IMyCubeGrid grid)
		{
			return GroupKey(grid, GridLinkTypeEnum.Mechanical, m_mechanical);
		}

		private RadioNode Block(IMyCubeBlock block, long speakerIdentity, bool broadcasting, double radius, long laserPartner)
		{
			var at = block.GetPosition();
			var relation = block.GetUserRelationToOwner(speakerIdentity);
			return new RadioNode
			{
				Id = block.EntityId,
				X = at.X,
				Y = at.Y,
				Z = at.Z,
				Broadcasting = broadcasting,
				Radius = radius,
				Receives = block.IsWorking,
				Relays = relation != MyRelationsBetweenPlayerAndBlock.Neutral && relation != MyRelationsBetweenPlayerAndBlock.Enemies,
				LaserPartnerId = laserPartner,
				GroupId = Logical(block.CubeGrid),
				GridId = block.CubeGrid.EntityId,
				MechGroupId = Mechanical(block.CubeGrid),
			};
		}

		private long GroupKey(IMyCubeGrid grid, GridLinkTypeEnum link, Dictionary<long, long> cache)
		{
			long key;
			if (cache.TryGetValue(grid.EntityId, out key))
				return key;
			key = grid.EntityId;
			m_tmpGrids.Clear();
			var group = grid.GetGridGroup(link);
			if (group != null)
				group.GetGrids(m_tmpGrids);
			foreach (var g in m_tmpGrids)
				key = Math.Min(key, g.EntityId);
			foreach (var g in m_tmpGrids)
				cache[g.EntityId] = key;
			cache[grid.EntityId] = key;
			m_tmpGrids.Clear();
			return key;
		}
	}
}
