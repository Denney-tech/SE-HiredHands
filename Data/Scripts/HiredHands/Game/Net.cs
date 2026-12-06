using System.Text;
using Sandbox.ModAPI;

namespace HiredHands.Game
{
	/// <summary>
	/// The mod's one message channel. Every payload is MessageCodec text in UTF-8. On a host that is also a client
	/// (single player, listen server) messages to itself are delivered directly instead of over the network.
	/// </summary>
	public static class Net
	{
		public const ushort Channel = 28761;

		public static void SendToServer(string text)
		{
			var session = HiredHandsSession.Instance;
			if (session == null)
				return;
			if (MyAPIGateway.Multiplayer.IsServer)
			{
				if (session.Server != null)
					session.Server.OnMessage(text, MyAPIGateway.Multiplayer.MyId);
				return;
			}

			MyAPIGateway.Multiplayer.SendMessageToServer(Channel, Encoding.UTF8.GetBytes(text), true);
		}

		public static void SendToClient(ulong steamId, string text)
		{
			var session = HiredHandsSession.Instance;
			if (session == null || steamId == 0)
				return;
			if (steamId == MyAPIGateway.Multiplayer.MyId)
			{
				if (session.Client != null)
					session.Client.OnMessage(text);
				return;
			}

			MyAPIGateway.Multiplayer.SendMessageTo(Channel, Encoding.UTF8.GetBytes(text), steamId, true);
		}

		/// <summary>Handler registered with RegisterSecureMessageHandler.</summary>
		public static void Receive(ushort channel, byte[] data, ulong sender, bool fromServer)
		{
			var session = HiredHandsSession.Instance;
			if (session == null || data == null)
				return;
			string text = Encoding.UTF8.GetString(data);
			if (fromServer)
			{
				if (session.Client != null)
					session.Client.OnMessage(text);
			}
			else if (session.Server != null)
			{
				session.Server.OnMessage(text, sender);
			}
		}
	}
}
