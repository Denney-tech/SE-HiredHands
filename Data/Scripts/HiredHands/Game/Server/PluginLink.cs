using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.ModAPI;

namespace HiredHands.Game.Server
{
	/// <summary>
	/// The mod's end of <see cref="PluginProtocol"/>: finds the server plugin, publishes assignments to it and collects
	/// the events it reports. The plugin lives in the same server process, so the messages never touch the network.
	/// </summary>
	public class PluginLink
	{
		private readonly PluginHandshake m_handshake = new PluginHandshake();
		private readonly Dictionary<long, Assignment> m_published = new Dictionary<long, Assignment>();
		private readonly List<PluginMessage> m_events = new List<PluginMessage>();
		private readonly HashSet<long> m_weldOrders = new HashSet<long>();
		private readonly HashSet<long> m_crewIdentities = new HashSet<long>();
		private readonly Dictionary<long, string> m_vitals = new Dictionary<long, string>();

		private long m_airRequest;
		private long m_airAnswered;
		private double m_air;
		private bool m_registered;

		public PluginHandshake Handshake
		{
			get { return m_handshake; }
		}

		public void Start()
		{
			MyAPIGateway.Utilities.RegisterMessageHandler(PluginProtocol.ToModChannel, OnMessage);
			m_registered = true;
		}

		public void Unload()
		{
			if (m_registered)
				MyAPIGateway.Utilities.UnregisterMessageHandler(PluginProtocol.ToModChannel, OnMessage);
			m_registered = false;
		}

		public void Update(int tick)
		{
			if (m_handshake.ShouldSendHello(tick))
				MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.Hello());
		}

		/// <summary>Sends an assignment when it differs from what the plugin already has.</summary>
		public void Publish(Assignment a)
		{
			Assignment old;
			if (m_published.TryGetValue(a.IdentityId, out old) && Same(old, a))
				return;
			m_published[a.IdentityId] = a.Clone();
			if (m_handshake.Ready)
				MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.Assign(a));
		}

		/// <summary>Tells the plugin's engineers whether they may weld this projector's projection.</summary>
		public void SetWeldOrder(long projectorId, bool ordered)
		{
			if (ordered ? !m_weldOrders.Add(projectorId) : !m_weldOrders.Remove(projectorId))
				return;
			if (m_handshake.Ready)
				MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.WeldOrder(projectorId, ordered));
		}

		/// <summary>Passes a player's supply request to the plugin's quartermasters.</summary>
		public void RequestSupply(long identityId)
		{
			if (m_handshake.Ready)
				MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.SupplyRequest(identityId));
		}

		/// <summary>Passes the leader's answer to a broker's proposed deal to the plugin (Phase 14).</summary>
		public void AnswerDeal(long brokerIdentityId, bool yes, long proposal)
		{
			if (m_handshake.Ready)
				MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.DealAnswer(brokerIdentityId, yes, proposal));
		}

		/// <summary>The next bot spawned from another mod's bot definition <paramref name="botSubtype"/> wears
		/// <paramref name="model"/> (empty: clear), when the plugin picks models (<see cref="PluginHandshake.PicksModels"/>).</summary>
		public void PickModel(string botSubtype, string model)
		{
			if (m_handshake.PicksModels)
				MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.SpawnModel(botSubtype, model));
		}

		/// <summary>Tells the plugin an identity Hired Hands used for crew (its ownership pass).</summary>
		public void AddCrewIdentity(long identityId)
		{
			if (!m_crewIdentities.Add(identityId))
				return;
			if (m_handshake.Ready)
				MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.CrewIdentity(identityId));
		}

		public void Forget(long identityId)
		{
			if (!m_published.Remove(identityId))
				return;
			if (m_handshake.Ready)
				MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.Forget(identityId));
		}

		/// <summary>Asks the plugin for a body's levels before the mod removes it; the answer comes back during the call
		/// (both run in the server process). Empty when the plugin isn't there or has none.</summary>
		public string RequestVitals(long identityId)
		{
			if (!m_handshake.Ready)
				return string.Empty;
			MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.VitalsRequest(identityId));
			string v;
			return m_vitals.TryGetValue(identityId, out v) ? v : string.Empty;
		}

		/// <summary>Asks the plugin how much air there is to breathe at a point (sitting in <paramref name="seatId"/> if
		/// not 0); the answer comes back during the call. -1 when the plugin isn't there or didn't answer.</summary>
		/// <summary>Whether the plugin measures air (Phase 16): an older plugin answers the handshake with the same
		/// protocol but leaves air requests unanswered, and the answer is synchronous.</summary>
		public bool AnswersAir()
		{
			return RequestAir(VRageMath.Vector3D.Zero, 0) >= 0;
		}

		public double RequestAir(VRageMath.Vector3D at, long seatId)
		{
			if (!m_handshake.Ready)
				return -1;
			long request = ++m_airRequest;
			MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.AirRequest(request, at.X, at.Y, at.Z, seatId));
			return m_airAnswered == request ? m_air : -1;
		}

		/// <summary>Levels reported since the last call, by the body's identity.</summary>
		public Dictionary<long, string> TakeVitals()
		{
			var map = new Dictionary<long, string>(m_vitals);
			m_vitals.Clear();
			return map;
		}

		/// <summary>Events reported since the last call, oldest first.</summary>
		public List<PluginMessage> TakeEvents()
		{
			var list = new List<PluginMessage>(m_events);
			m_events.Clear();
			return list;
		}

		/// <summary>Whether an assignment says nothing new. The levels a body starts with are left out: the plugin uses
		/// them once per body, so a newer report alone needn't be sent.</summary>
		private static bool Same(Assignment a, Assignment b)
		{
			string va = a.Vitals, vb = b.Vitals;
			a.Vitals = b.Vitals = string.Empty;
			bool same = PluginProtocol.Assign(a) == PluginProtocol.Assign(b);
			a.Vitals = va;
			b.Vitals = vb;
			return same;
		}

		private void OnMessage(object payload)
		{
			var message = PluginProtocol.Parse(payload);
			switch (message.Kind)
			{
				case PluginMessageKind.Ack:
					bool becameReady = m_handshake.OnAck(message.ProtocolVersion, message.PluginVersion, message.BotRemovalRangeMeters, message.PicksModels);
					if (becameReady)
					{
						Log.Info("Server plugin found: version " + m_handshake.PluginVersion + ", protocol " + message.ProtocolVersion +
							", bots removed beyond " + m_handshake.BotRemovalRangeMeters + " m" +
								(m_handshake.PicksModels ? ", picks models for other mods' bot definitions." : "."));
						foreach (var a in m_published.Values)
							MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.Assign(a));
						foreach (long projectorId in m_weldOrders)
							MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.WeldOrder(projectorId, true));
						foreach (long identityId in m_crewIdentities)
							MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.CrewIdentity(identityId));
					}
					else if (m_handshake.Status == PluginStatus.Mismatch)
					{
						Log.Info(m_handshake.Problem());
					}

					break;
				case PluginMessageKind.Event:
					m_events.Add(message);
					break;
				case PluginMessageKind.Vitals:
					m_vitals[message.IdentityId] = message.Vitals;
					break;
				case PluginMessageKind.Air:
					m_airAnswered = message.Request;
					m_air = message.Air;
					break;
			}
		}
	}
}
