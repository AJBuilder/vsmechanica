using HarmonyLib;
using Mechanica.Block;
using Mechanica.BlockEntity;
using Mechanica.Config;
using Mechanica.Content;
using Mechanica.Interfaces;
using ProtoBuf;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;

namespace Mechanica
{

    [ProtoContract(ImplicitFields = ImplicitFields.AllPublic)]
    public class ExtraNetworkData
    {
        public float networkInertia;
    }

    [ProtoContract(ImplicitFields = ImplicitFields.AllPublic)]
    public class MechNetworkWithExtrasPacket
    {
        public MechNetworkPacket baseData;
        public ExtraNetworkData extraData;
    }

    public static class MechanicalPowerNodeExtensions
    {
        public static void GetExtras(this IMechanicalPowerNode node, out float inertia)
        {
            if(node is IMechanicalPowerNodeExtras enode)
            {
                enode.GetExtras(out inertia);
            }
            else
            {
                if(MechanicaCoreModSystem.server_config != null)
                {
                    inertia = MechanicaCoreModSystem.server_config.defaultInertia;
                } else
                {
                    inertia = MechanicaCoreModSystem.client_config.defaultInertia;
                }
            }
        }
    }
    public static class MechanicalNetworkExtensions
    {
        public static void GetExtras(this MechanicalNetwork network, out float inertia)
        {
            var extras = MechanicaCoreModSystem.extraNetworkData.GetOrCreateValue(network);
            inertia = extras.networkInertia;
        }

        public static void SetInertia(this MechanicalNetwork network, float inertia)
        {
            MechanicaCoreModSystem.extraNetworkData.GetOrCreateValue(network).networkInertia = inertia;
        }
    }

    public class MechanicaCoreModSystem : ModSystem
    {

        ICoreAPI Api;
        public IClientNetworkChannel clientNwChannel;
        public IServerNetworkChannel serverNwChannel;
        MechanicalPowerMod manager;
        Harmony harmony;

        public static ServerConfig server_config;
        public static ClientConfig client_config;

        // WIP: Below are the conversion ratios from the arbitrary 0-1 to real units.
        // These numbers were found by first timing and counting the revolutions of an axle to find toRPMRatio.
        // This ended up being about 47f. It looks like the speed is multiplied by 50 when adding to the angle? Let's assume that.
        // For a reference point for power and torque, we can look at the vanilla windmill.
        // The max speed of a vanilla windmill is 0.6.
        // The max torque is based on the speed and torque factor (which ranges from 0-1) so the max torque is also 0.6.
        // Since:
        // p = t * s
        // then the windmills max power is 1.2.
        // To ascribe real units to these numbers we can look at the average max power of a historical medieval windmill being about 5 HP -> 3,728.5 Watts.
        // p * toWattsRatio = t * toNewtonMetersRatio * s * toRadSecRatio
        // 3,728.5 W = 1.2 * toWattsRatio
        // toWattsRatio = 3,728.5 W / 1.2 = 3,107.083 W
        // toWattsRatio = toNewtonMetersRatio * toRadSecRatio
        // toNewtonMetersRatio = toWattsRatio * toRadSecRatio
        // toNewtonMetersRatio = 3,107.083 W / 297.268
        // toNewtonMetersRatio = 10.4521
        public static float toWattsRatio = 3107.083f; // Conversion ratio from 100% power to Watts.
        public static float toNewtonMetersRatio= 10.4521f; // Conversion ratio from 100% torque to Newton Meters.
        public static float toRadSecRatio = 297.268f; // Conversion ratio from 100% speed to rad/sec.

        public static float toKWattsRatio = toWattsRatio / 1000;
        public static float tokNewtonsRatio= toNewtonMetersRatio / 1000; // Conversion ratio from 100% torque to Kilonewtons.
        public static float toRPMRatio = 50f; // Conversion ratio from 100% speed to RPM.

        public static ConditionalWeakTable<MechanicalNetwork, ExtraNetworkData> extraNetworkData;


        public override void Start(ICoreAPI api)
        {
            base.Start(api);
            this.Api = api;
            extraNetworkData = new ConditionalWeakTable<MechanicalNetwork, ExtraNetworkData>();
            manager = api.ModLoader.GetModSystem<MechanicalPowerMod>();
            if (!Harmony.HasAnyPatches(Mod.Info.ModID))
            {
                harmony = new Harmony(Mod.Info.ModID);
                harmony.PatchAll(); // Applies all harmony patches
            }

            if (api.Side is EnumAppSide.Client)
            {
                clientNwChannel =
                    ((ICoreClientAPI)api).Network.RegisterChannel("vsmechnetworkextras")
                    .RegisterMessageType(typeof(MechNetworkWithExtrasPacket))
                    .SetMessageHandler<MechNetworkWithExtrasPacket>(OnExtrasPacket)
                ;
            }
            else
            {
                serverNwChannel =
                    ((ICoreServerAPI)api).Network.RegisterChannel("vsmechnetworkextras")
                    .RegisterMessageType(typeof(MechNetworkWithExtrasPacket))
                ;
            }

            api.RegisterBlockEntityBehaviorClass("MPFlywheel", typeof(BEBehaviorFlywheel));
            api.RegisterBlockEntityBehaviorClass("MPAxleWithAttachments", typeof(BEBehaviorMPAxleWithAttachments));
            api.RegisterBlockClass("BlockFlywheel", typeof(BlockFlywheel));
            api.RegisterBlockClass("BlockOneWayClutch", typeof(BlockOneWayClutch));
            api.RegisterBlockEntityClass("BEOneWayClutch", typeof(BEOneWayClutch));

            TryToLoadConfig(api);
        }

        public void OnExtrasPacket(MechNetworkWithExtrasPacket packet)
        {
            MechanicalNetwork network = manager.GetOrCreateNetwork(packet.baseData.networkId);
            var isNew = !extraNetworkData.TryGetValue(network, out ExtraNetworkData extra);
            if(extra == null)
            {
                extra = extraNetworkData.GetOrCreateValue(network);
            }
            extra.networkInertia = packet.extraData.networkInertia;
            network.UpdateFromPacket(packet.baseData, isNew);
        }

        public override bool ShouldLoad(EnumAppSide side)
        {
            return true;
        }

        public override void Dispose()
        {
            harmony?.UnpatchAll(Mod.Info.ModID);
        }

        private void TryToLoadConfig(ICoreAPI api)
        {
            if (api.Side == EnumAppSide.Server)
            {
                try
                {
                    server_config = api.LoadModConfig<ServerConfig>("mechanica_server_config.json");
                    if (server_config == null)
                    {
                        server_config = new ServerConfig();
                    }
                    //Save a copy of the mod config.
                    api.StoreModConfig<ServerConfig>(server_config, "mechanica_server_config.json");
                }
                catch (Exception e)
                {
                    //Couldn't load the mod config... Create a new one with default settings, but don't save it.
                    Mod.Logger.Error("Could not load config! Loading default settings instead.");
                    Mod.Logger.Error(e);
                    server_config = new ServerConfig();
                }
            } else
            {
                try
                {
                    client_config = api.LoadModConfig<ClientConfig>("mechanica_client_config.json");
                    if (client_config == null)
                    {
                        client_config = new ClientConfig();
                    }
                    //Save a copy of the mod config.
                    api.StoreModConfig<ClientConfig>(client_config, "mechanica_client_config.json");
                }
                catch (Exception e)
                {
                    //Couldn't load the mod config... Create a new one with default settings, but don't save it.
                    Mod.Logger.Error("Could not load config! Loading default settings instead.");
                    Mod.Logger.Error(e);
                    client_config = new ClientConfig();
                }

            }
        }
    }
}