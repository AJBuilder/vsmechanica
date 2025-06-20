using HarmonyLib;
using Mechanica.Systems;
using ProtoBuf;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Xml.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;
using Vintagestory.ServerMods.NoObf;

namespace Mechanica
{
    public class MechanicaSystemsMod : ModSystem, IRenderer
    {
        ICoreClientAPI capi;
        ICoreServerAPI sapi;
        IClientNetworkChannel clientChannel;
        IServerNetworkChannel serverChannel;

        public ICoreAPI Api;


        public override bool ShouldLoad(EnumAppSide side)
        {
            return true;
        }

        public override void Start(ICoreAPI api)
        {
            base.Start(api);

            this.Api = api;

            if (api.World is IClientWorldAccessor)
            {
                (api as ICoreClientAPI).Event.RegisterRenderer(this, EnumRenderStage.Before, "mechanicasystemstick");

                clientChannel =
                    ((ICoreClientAPI)api).Network.RegisterChannel("mechanicasystems")
                    .RegisterMessageType(typeof(DeleteSystem))
                    .RegisterMessageType(typeof(ClientSystemDataRequest))
                    .SetMessageHandler<DeleteSystem>(OnDeletePacket)
                ;

            }
            else
            {
                api.World.RegisterGameTickListener(OnServerGameTick, 20);
                serverChannel =
                    ((ICoreServerAPI)api).Network.RegisterChannel("vsmechnetwork")
                    .RegisterMessageType(typeof(DeleteSystem))
                    .RegisterMessageType(typeof(ClientSystemDataRequest))
                    .SetMessageHandler<ClientSystemDataRequest>(OnClientRequestPacket)
                ;
            }
        }

        public long getTickNumber()
        {
            return data.tickNumber;
        }

        public override void StartClientSide(ICoreClientAPI api)
        {
            base.StartClientSide(api);
            this.capi = api;

            api.Event.BlockTexturesLoaded += onLoaded;
            api.Event.LeaveWorld += () =>
            {
                Renderer?.Dispose();
            };
        }

        public override void StartServerSide(ICoreServerAPI api)
        {
            this.sapi = api;
            base.StartServerSide(api);

            api.Event.SaveGameLoaded += Event_SaveGameLoaded;
            api.Event.GameWorldSave += Event_GameWorldSave;
            api.Event.ChunkDirty += Event_ChunkDirty;
        }

        protected void OnServerGameTick(float dt)
        {
            data.tickNumber++;

            List<MechanicalNetwork> clone = data.networksById.Values.ToList();
            foreach (MechanicalNetwork network in clone)
            {
                if (network.fullyLoaded && network.nodes.Count > 0)
                {
                    network.ServerTick(dt, data.tickNumber);
                }
            }
        }


        protected void OnStatePacket<ISystemState>(ISystemState networkMessage)
        {
            bool isNew = !systems.systemsById.ContainsKey(networkMessage.);
            MechanicalNetwork network = GetOrCreateNetwork(networkMessage.networkId);
            network.UpdateFromPacket(networkMessage, isNew);
        }

        protected void OnDeletePacket(DeleteSystem networkMessage)
        {
            systems.systemsById.Remove(networkMessage.systemId);
        }

        protected void OnClientRequestPacket(IServerPlayer player, MechClientRequestPacket networkMessage)
        {
            if (systems.systemsById.TryGetValue(networkMessage.networkId, out ISystem sys))
            {
                sys.SendBlocksUpdateToClient(player);
            }
        }

        public void broadcastNetwork(MechNetworkPacket packet)
        {
            serverNwChannel.BroadcastPacket(packet);
        }

        private void Event_GameWorldSave()
        {
            //sapi.WorldManager.SaveGame.StoreData("mechPowerData", SerializerUtil.Serialize(data));
        }

        private void Event_SaveGameLoaded()
        {
            this.data = new MechPowerData();

            /*byte[] data = sapi.WorldManager.SaveGame.GetData("mechPowerData");
            if (data != null)
            {
                this.data = SerializerUtil.Deserialize<MechPowerData>(data);
            } else {
                this.data = new MechPowerData();
            }

            foreach (var val in this.data.networksById)
            {
                val.Value.Init(this);
            }*/
        }

        private void onLoaded()
        {
            Renderer = new MechNetworkRenderer(capi, this);
        }

        internal void OnNodeRemoved(IMechanicalPowerDevice device)
        {
            if (device.Network != null)
            {
                RebuildNetwork(device.Network, device);
            }
        }

        public void RebuildNetwork(MechanicalNetwork network, IMechanicalPowerDevice nowRemovedNode = null)
        {
            network.Valid = false;

            if (Api.Side == EnumAppSide.Server) DeleteNetwork(network);

            if (network.nodes.Values.Count == 0)
            {
                // This case shouldn't happen, but it does occasionally, should get debugged eventually, until then, it makes no sense to spam the log files with this
                //if (Api.Side == EnumAppSide.Server) Api.Logger.Notification("Mech. Network with id " + network.networkId + " had zero nodes?");
                return;
            }

            var nnodes = network.nodes.Values.ToArray();

            foreach (var nnode in nnodes)
            {
                nnode.LeaveNetwork();
            }

            foreach (var nnode in nnodes)
            {
                if (!(nnode is IMechanicalPowerDevice)) continue;
                IMechanicalPowerDevice newnode = Api.World.BlockAccessor.GetBlockEntity((nnode as IMechanicalPowerDevice).Position)?.GetBehavior<BEBehaviorMPBase>() as IMechanicalPowerDevice;
                if (newnode == null) continue;
                BlockFacing oldTurnDir = newnode.GetPropagationDirection();

                if (newnode.OutFacingForNetworkDiscovery != null && (nowRemovedNode == null || newnode.Position != nowRemovedNode.Position))
                {
                    MechanicalNetwork newnetwork = newnode.CreateJoinAndDiscoverNetwork(newnode.OutFacingForNetworkDiscovery);
                    bool reversed = newnode.GetPropagationDirection() == oldTurnDir.Opposite;
                    newnetwork.Speed = reversed ? -network.Speed : network.Speed;
                    newnetwork.AngleRad = network.AngleRad;
                    newnetwork.TotalAvailableTorque = reversed ? -network.TotalAvailableTorque : network.TotalAvailableTorque;
                    newnetwork.NetworkResistance = network.NetworkResistance;
                    if (Api.Side == EnumAppSide.Server) newnetwork.broadcastData();
                }
            }
        }

        public void RemoveDeviceForRender(IMechanicalPowerRenderable device)
        {
            Renderer?.RemoveDevice(device);
        }

        public void AddDeviceForRender(IMechanicalPowerRenderable device)
        {
            Renderer?.AddDevice(device);
        }

        public override void Dispose()
        {
            base.Dispose();
            Renderer?.Dispose();
        }

        public MechanicalNetwork GetOrCreateNetwork(long networkId)
        {
            MechanicalNetwork mw;

            if (!data.networksById.TryGetValue(networkId, out mw))
            {
                data.networksById[networkId] = mw = new MechanicalNetwork(this, networkId);
            }

            testFullyLoaded(mw);

            return mw;
        }

        public void testFullyLoaded(MechanicalNetwork mw)
        {
            if (Api.Side != EnumAppSide.Server || mw.fullyLoaded) return;

            mw.fullyLoaded = mw.testFullyLoaded(Api);
            allNetworksFullyLoaded &= mw.fullyLoaded;
        }


        bool allNetworksFullyLoaded = true;
        List<MechanicalNetwork> nowFullyLoaded = new List<MechanicalNetwork>();

        public double RenderOrder => 0;
        public int RenderRange => 9999;

        private void Event_ChunkDirty(Vec3i chunkCoord, IWorldChunk chunk, EnumChunkDirtyReason reason)
        {
            if (allNetworksFullyLoaded || reason == EnumChunkDirtyReason.MarkedDirty) return;

            allNetworksFullyLoaded = true;
            nowFullyLoaded.Clear();

            foreach (var network in data.networksById.Values)
            {
                if (network.fullyLoaded) continue;
                allNetworksFullyLoaded = false;

                if (network.inChunks.ContainsKey(chunkCoord))
                {
                    testFullyLoaded(network);
                    if (network.fullyLoaded)
                    {
                        nowFullyLoaded.Add(network);
                    }
                }
            }

            for (int i = 0; i < nowFullyLoaded.Count; i++)
            {
                RebuildNetwork(nowFullyLoaded[i]);
            }
        }


        public MechanicalNetwork CreateNetwork(IMechanicalPowerDevice powerProducerNode)
        {
            MechanicalNetwork nw = new MechanicalNetwork(this, data.nextNetworkId);
            nw.fullyLoaded = true;

            data.networksById[data.nextNetworkId] = nw;
            data.nextNetworkId++;

            return nw;
        }

        public void DeleteNetwork(MechanicalNetwork network)
        {
            data.networksById.Remove(network.networkId);
            serverNwChannel.BroadcastPacket<NetworkRemovedPacket>(new NetworkRemovedPacket() { networkId = network.networkId });
        }

        public void SendNetworkBlocksUpdateRequestToServer(long networkId)
        {
            clientNwChannel.SendPacket<MechClientRequestPacket>(new MechClientRequestPacket() { networkId = networkId });
        }

        public void OnRenderFrame(float deltaTime, EnumRenderStage stage)
        {
            if (capi.IsGamePaused) return;

            foreach (MechanicalNetwork network in data.networksById.Values)
            {
                network.ClientTick(deltaTime);
            }
        }


    }

}
