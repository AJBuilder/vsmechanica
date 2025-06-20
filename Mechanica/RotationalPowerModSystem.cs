using Mechanica.Core;
using Mechanica.Packets;
using Mechanica.Systems;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent.Mechanics;

namespace Mechanica
{
    public class RotationalPowerModSystem : ModSystem
    {
        ICoreClientAPI capi;
        ICoreServerAPI sapi;
        IClientNetworkChannel clientChannel;
        IServerNetworkChannel serverChannel;

        public ICoreAPI Api;

        protected SystemsData<RotationalSystem> systems = new SystemsData<RotationalSystem>();

        public MechNetworkRenderer Renderer;

        public RotationalSystem CreateSystem()
        {
            var system = new RotationalSystem();
            systems.AddNewSystem(system);
            return system;
        }

        public void DeleteSystem(RotationalSystem system)
        {
            systems.systemsById.Remove(system.Id);
            serverChannel.BroadcastPacket<DeleteSystem>(new DeleteSystem() { systemId = system.Id });
        }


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
                //(api as ICoreClientAPI).Event.RegisterRenderer(this, EnumRenderStage.Before, "mechanicasystemstick");

                clientChannel =
                    ((ICoreClientAPI)api).Network.RegisterChannel("rotarysystems")
                    .RegisterMessageType(typeof(DeleteSystem))
                    .RegisterMessageType(typeof(ClientSystemRefreshRequest))
                    .SetMessageHandler<DeleteSystem>(OnDeletePacket)
                    .SetMessageHandler<RotarySystemState>(ClientStateUpdateHandler);

            }
            else
            {
                api.World.RegisterGameTickListener(OnServerGameTick, 20);
                serverChannel =
                    ((ICoreServerAPI)api).Network.RegisterChannel("rotarysystems")
                    .RegisterMessageType(typeof(DeleteSystem))
                    .RegisterMessageType(typeof(ClientSystemRefreshRequest))
                    .SetMessageHandler<ClientSystemRefreshRequest>(OnClientRefreshRequestPacket);
            }
        }

        public void ClientStateUpdateHandler(ISystemState state)
        {
            systems?.UpdateState(state);
        }

        public long getTickNumber()
        {
            return systems.tickNumber;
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

            api.Event.ChunkDirty += Event_ChunkDirty;
        }

        protected void OnServerGameTick(float dt)
        {
            systems.tickNumber++;

            foreach (RotationalSystem system in systems.systemsById.Values)
            {
                if (!system.Stable)
                {
                    system.Solve(dt, 5, 2, )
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

        protected void OnClientRefreshRequestPacket(IServerPlayer player, ClientSystemRefreshRequest networkMessage)
        {
            if (systems.systemsById.TryGetValue(networkMessage.systemId, out RotationalSystem sys))
            {
                sys.RefreshClient(player);
            }
        }

        public void BroadcastState(RotarySystemState packet)
        {
            serverChannel.BroadcastPacket(packet);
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


        public MechanicalNetwork ResolveNewDevice(IRotaryDevice device)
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
