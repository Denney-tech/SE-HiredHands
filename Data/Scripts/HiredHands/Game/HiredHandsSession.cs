using System;
using HiredHands.Game.Client;
using HiredHands.Game.Server;
using Sandbox.ModAPI;
using VRage.Game.Components;

namespace HiredHands.Game
{
	/// <summary>
	/// Entry point. The server half (roster, hiring contracts, spawning) runs wherever the session is authoritative;
	/// the client half (Crew button and screen) wherever there is a player. Single player runs both.
	/// </summary>
	[MySessionComponentDescriptor(MyUpdateOrder.AfterSimulation)]
	public class HiredHandsSession : MySessionComponentBase
	{
		public ServerCore Server;
		public ClientCore Client;

		private bool m_failed;

		public static HiredHandsSession Instance { get; private set; }

		public override void LoadData()
		{
			Instance = this;
			MyAPIGateway.Multiplayer.RegisterSecureMessageHandler(Net.Channel, Net.Receive);
			if (MyAPIGateway.Multiplayer.IsServer)
				Server = new ServerCore(ModContext);
			if (!MyAPIGateway.Utilities.IsDedicated)
				Client = new ClientCore();
		}

		public override void BeforeStart()
		{
			try
			{
				if (Server != null)
					Server.Start();
				if (Client != null)
					Client.Start();
			}
			catch (Exception e)
			{
				m_failed = true;
				Log.Error("BeforeStart", e);
			}
		}

		public override void UpdateAfterSimulation()
		{
			if (m_failed)
				return;
			try
			{
				if (Server != null)
					Server.Update();
				if (Client != null)
					Client.Update();
			}
			catch (Exception e)
			{
				// One bad tick must not take the game down; keep running and leave a trace.
				Log.Error("UpdateAfterSimulation", e);
			}
		}

		public override void SaveData()
		{
			try
			{
				if (Server != null)
					Server.Save();
			}
			catch (Exception e)
			{
				Log.Error("SaveData", e);
			}
		}

		protected override void UnloadData()
		{
			try
			{
				MyAPIGateway.Multiplayer.UnregisterSecureMessageHandler(Net.Channel, Net.Receive);
				if (Server != null)
					Server.Unload();
				if (Client != null)
					Client.Unload();
			}
			catch (Exception e)
			{
				Log.Error("UnloadData", e);
			}

			Server = null;
			Client = null;
			Instance = null;
		}
	}
}
