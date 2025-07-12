using HarmonyLib;
using ProtoBuf;
using System;
using System.Collections.Generic;
using System.Linq;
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
                inertia = MechanicaModSystem.defaultInertia;
            }
        }
    }
    public static class MechanicalNetworkExtensions
    {
        public static void GetExtras(this MechanicalNetwork network, ICoreAPI api, out float inertia)
        {
            var extras = api.ModLoader.GetModSystem<MechanicaModSystem>().extraNetworkData.GetOrCreateValue(network);
            inertia = extras.networkInertia;
        }
    }

    public class MechanicaModSystem : ModSystem
    {

        ICoreAPI Api;
        IClientNetworkChannel clientNwChannel;
        IServerNetworkChannel serverNwChannel;
        MechanicalPowerMod manager;
        Harmony harmony;

        public static float defaultInertia = 0.02f;
        static int steps = 10;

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

        public ConditionalWeakTable<MechanicalNetwork, ExtraNetworkData> extraNetworkData;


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
            api.RegisterBlockClass("BlockFlywheel", typeof(BlockFlywheel));
        }

        public void OnExtrasPacket(MechNetworkWithExtrasPacket packet)
        {
            MechanicalNetwork network = manager.GetOrCreateNetwork(packet.baseData.networkId);
            var isNew = !extraNetworkData.TryGetValue(network, out ExtraNetworkData extra);
            extraNetworkData.GetOrCreateValue(network).networkInertia = packet.extraData.networkInertia;
            network.UpdateFromPacket(packet.baseData, isNew);
        }

        public override bool ShouldLoad(EnumAppSide side)
        {
            return true;
        }

        public static void updateNetwork(MechanicalNetwork network, MechanicalPowerMod power_mod, Dictionary<BlockPos, IMechanicalPowerNode> nodes, long tick)
        {
            float stepSize = 1f / steps;
            float totalTorque = 0f;
            float totalResistance = 0f;
            float totalInertia = 0f;
            float speed = network.Speed;
            for (int i = 0; i < steps; i++)
            {
                // 1. Ensure no speed discontinuities if whole network direction suddenly reverses (e.g. because a block was added or removed)
                if (network.DirectionHasReversed)
                {
                    speed = -speed;
                    network.DirectionHasReversed = false;
                    //TurnDir = TurnDir == EnumRotDirection.Clockwise ? EnumRotDirection.Counterclockwise : EnumRotDirection.Clockwise;
                }

                /* 2. Determine total available torque and total resistance of the network */
                totalTorque = 0f;
                totalResistance = 0f;
                totalInertia = 0f;

                float torque;
                float resistance;
                float inertia;
                //bool hasStartingNode = false;
                foreach (IMechanicalPowerNode powerNode in nodes.Values)
                {
                    float r = powerNode.GearedRatio;
                    torque = powerNode.GetTorque(tick, speed * r, out resistance);
                    //if (torque != 0f) hasStartingNode = true; TODO: Check for OutFacingForNetworkDiscovery
                    totalTorque += r * torque;
                    totalResistance += r * resistance;

                    powerNode.GetExtras(out inertia);
                    totalInertia += r * inertia;

                }

                /* 3. Unconsumed torque changes the network speed */
                // Definition: Negative speed (produced by negative torque) signifies anti-clockwise rotation.  There can be negative torque depending on all the torque providers on the network and their senses.

                // Positive free torque => acceleration in the positive direction
                // Negative free torque => acceleration in the negative direction

                var nextStep = totalTorque / totalInertia * stepSize;

                // Resistance is a reactive force to speed.
                // Therefore:
                // - It's direction is opposite the speed direction
                // - It can't be more in magnitude than the speed. (Resistance should not cause it to change direction)
                var stepDueToResistance = totalResistance / totalInertia * stepSize;
                nextStep += Math.Min(Math.Abs(speed), stepDueToResistance) * (speed > 0 ? -1f : 1f);

                speed += nextStep;
                //if (Math.Abs(speed) < 0.00001f)
                //{
                //    if(!hasPower)
                //    {
                //        power_mod.DeleteNetwork(network);
                //        // If there is no power, and the speed is zero, delete the network.
                //        foreach (IMechanicalPowerNode powerNode in nodes.Values)
                //        {
                //            powerNode.LeaveNetwork();
                //        }
                //    }
                //    speed = 0f;
                //}
                
            }
            
            network.Speed = speed;
            network.TurnDir = speed >= 0 ? EnumRotDirection.Clockwise : EnumRotDirection.Counterclockwise;
            network.NetworkTorque = totalTorque;
            network.TotalAvailableTorque= totalTorque;
            network.NetworkResistance = totalResistance;
            power_mod.Api.ModLoader.GetModSystem<MechanicaModSystem>().extraNetworkData.GetOrCreateValue(network).networkInertia = totalInertia;
        }


        public static void broadcastExtras(ICoreAPI api, MechPowerData data, MechNetworkPacket packet)
        {
            var network = data.networksById[packet.networkId];
            api.ModLoader.GetModSystem<MechanicaModSystem>().serverNwChannel.BroadcastPacket(new MechNetworkWithExtrasPacket
            {
                baseData = packet,
                extraData = api.ModLoader.GetModSystem<MechanicaModSystem>().extraNetworkData.GetOrCreateValue(network),
            });
        }

        public static void rebuildNetworkIncludingOrphanedDevices(MechanicalPowerMod manager, MechanicalNetwork network, IMechanicalPowerDevice nowRemovedNode)
        {
            var api = manager.Api;
            network.Valid = false;

            if (api.Side == EnumAppSide.Server) manager.DeleteNetwork(network);

            if (network.nodes.Values.Count == 0)
            {
                // This case shouldn't happen, but it does occasionally, should get debugged eventually, until then, it makes no sense to spam the log files with this
                //if (Api.Side == EnumAppSide.Server) Api.Logger.Notification("Mech. Network with id " + network.networkId + " had zero nodes?");
                return;
            }

            /// Experiment with just discovering after the removed node
            /// Has potential, just need to call the getPowerExits of the base class.
            //nowRemovedNode.LeaveNetwork();
            //
            //BlockFacing propDir = nowRemovedNode.GetPropagationDirection();
            ////IMechanicalPowerDevice nextDevice = api.World.BlockAccessor.GetBlockEntity(nowRemovedNode.Position.AddCopy(propDir))?.GetBehavior<BEBehaviorMPBase>() as IMechanicalPowerDevice;
            //
            //var newNetwork = manager.CreateNetwork(null); // Doesn't seem like the passed node does anything. If that changes this will break obviously.
            //newNetwork.Speed = network.Speed;
            //newNetwork.AngleRad = network.AngleRad;
            //newNetwork.TotalAvailableTorque = network.TotalAvailableTorque;
            //newNetwork.NetworkResistance = network.NetworkResistance;
            //nowRemovedNode.JoinAndSpreadNetworkToNeighbours(api, newNetwork, new MechPowerPath(propDir, nowRemovedNode.GearedRatio), out _);
            //nowRemovedNode.LeaveNetwork();
            //if (api.Side == EnumAppSide.Server)
            //{
            //    network.broadcastData();
            //    newNetwork.broadcastData();
            //}

            var wasMoving = Math.Abs(network.Speed) > -0;
            
            var nnodes = network.nodes.Values.ToArray();
            
            foreach (var nnode in nnodes)
            {
                nnode.LeaveNetwork();
            }
            
            foreach (var nnode in nnodes)
            {
                if (!(nnode is IMechanicalPowerDevice)) continue;
                IMechanicalPowerDevice newnode = api.World.BlockAccessor.GetBlockEntity((nnode as IMechanicalPowerDevice).Position)?.GetBehavior<BEBehaviorMPBase>() as IMechanicalPowerDevice;
                if (newnode == null) continue;
                if ((nowRemovedNode == null || newnode.Position != nowRemovedNode.Position) && newnode.Network == null)
                {
                    BlockFacing oldTurnDir = newnode.GetPropagationDirection();
                    var discoveryDir = newnode.OutFacingForNetworkDiscovery;
                    if (discoveryDir == null && wasMoving) discoveryDir = newnode.GetPropagationDirection();
                    if (discoveryDir != null)
                    {
                        MechanicalNetwork newnetwork = newnode.CreateJoinAndDiscoverNetwork(oldTurnDir);
                        bool reversed = newnode.GetPropagationDirection() == oldTurnDir.Opposite;
                        newnetwork.Speed = reversed ? -network.Speed : network.Speed;
                        newnetwork.AngleRad = network.AngleRad;
                        newnetwork.TotalAvailableTorque = reversed ? -network.TotalAvailableTorque : network.TotalAvailableTorque;
                        newnetwork.NetworkResistance = network.NetworkResistance;
                        if (api.Side == EnumAppSide.Server) newnetwork.broadcastData();
                    }
                }
            
                //if(nowRemovedNode == null || newnode.Position != nowRemovedNode.Position){
                //    var discoveryDir = newnode.OutFacingForNetworkDiscovery;
                //    if (wasMoving && discoveryDir == null)
                //    {
                //        // If this isn't a power producing node, check if it is on the edge and could be a starting node.
                //        var inputTurnDir = newnode.GetPropagationDirectionInput();
                //        if (inputTurnDir != null)
                //        {
                //            // We don't consider the device being removed as a device, since it's about to be deleted.
                //            IMechanicalPowerDevice potentialInput = api.World.BlockAccessor.GetBlockEntity(newnode.Position.AddCopy(inputTurnDir.Opposite))?.GetBehavior<BEBehaviorMPBase>() as IMechanicalPowerDevice;
                //            if (potentialInput == nowRemovedNode || potentialInput == null)
                //            {
                //                discoveryDir = oldTurnDir;
                //            }
                //        }
                //    }
                //
                //    if (discoveryDir != null)
                //    {
                //        MechanicalNetwork newnetwork = newnode.CreateJoinAndDiscoverNetwork(discoveryDir);
                //        bool reversed = newnode.GetPropagationDirection() == oldTurnDir.Opposite;
                //        newnetwork.Speed = reversed ? -network.Speed : network.Speed;
                //        newnetwork.AngleRad = network.AngleRad;
                //        newnetwork.TotalAvailableTorque = reversed ? -network.TotalAvailableTorque : network.TotalAvailableTorque;
                //        newnetwork.NetworkResistance = network.NetworkResistance;
                //        if (api.Side == EnumAppSide.Server) newnetwork.broadcastData();
                //    }
                //}
            }
        }

        public static void joinNetwork(BEBehaviorMPBase device, ref MechanicalNetwork deviceNetwork, MechanicalNetwork network)
        {
            var api = device.Api;

            var speed1 = 0f;
            if (deviceNetwork != null && deviceNetwork != network)
            {
                // Let's consider the joining of two networks as a perfectly inelastic collision.
                // They both have starting momentum, but after colliding "stick together" and share the same momentum.
                // finalSpeed = (inertia1*speed1 + inertia2*speed2) / (inertia1 + inertia2)
                speed1 = deviceNetwork.Speed * device.GearedRatio;
                device.LeaveNetwork();
            }

            if (deviceNetwork == null)
            {
                deviceNetwork = network;
                network?.Join(device);
            }

            if (network == null) device.NetworkId = 0;
            else
            {
                device.NetworkId = network.networkId;
                device.GetExtras(out float inertia1);
                network.GetExtras(api, out float inertia2);
                network.Speed = (inertia1 * speed1 + inertia2 * network.Speed) / (inertia1 + inertia2);
            }

            device.Blockentity.MarkDirty();
        }
        public override void Dispose()
        {
            harmony?.UnpatchAll(Mod.Info.ModID);
        }

    }

    [HarmonyPatch(typeof(MechNetworkRenderer))]
    class MechNetworkRenderer_Patches
    {
        static void AddDevice(ICoreClientAPI capi, List<MechBlockRenderer> renderers, Dictionary<int, int> renderersByShape, IMechanicalPowerRenderable device)
        {
            if (device.Shape == null) return;

            int index = -1;
            string rendererCode = "generic";
            if (device.Block.Attributes?["mechanicalPower"]?["renderer"].Exists == true)
            {
                rendererCode = device.Block.Attributes?["mechanicalPower"]?["renderer"].AsString("generic");
            }

            int hashCode = device.Shape.GetHashCode() + rendererCode.GetHashCode() + device.Block.Textures.GetHashCode();

            if (!renderersByShape.TryGetValue(hashCode, out index))
            {
                object obj = Activator.CreateInstance(MechNetworkRenderer.RendererByCode[rendererCode], capi, capi.ModLoader.GetModSystem<MechanicalPowerMod>(), device.Block, device.Shape);
                renderers.Add((MechBlockRenderer)obj);
                renderersByShape[hashCode] = index = renderers.Count - 1;
            }

            renderers[index].AddDevice(device);
        }

        [HarmonyPatch(nameof(MechNetworkRenderer.AddDevice))]
        [HarmonyTranspiler]
        static IEnumerable<CodeInstruction> AddDeviceTranspiler(IEnumerable<CodeInstruction> instructions, ILGenerator il)
        {
            return new[]
            {
                // Load instance fields
                new CodeInstruction(OpCodes.Ldarg_0), // this for field access
                new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(MechNetworkRenderer), "capi")), // this.capi

                new CodeInstruction(OpCodes.Ldarg_0), // this for field access
                new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(MechNetworkRenderer), "MechBlockRenderer")), // this.MechBlockRenderer

                new CodeInstruction(OpCodes.Ldarg_0), // this for field access
                new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(MechNetworkRenderer), "MechBlockRendererByShape")), // this.MechBlockRendererByShape

                
                new CodeInstruction(OpCodes.Ldarg_1), // device

                // Now call your method
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(MechNetworkRenderer_Patches), nameof(MechNetworkRenderer_Patches.AddDevice)))
            };
        }
    }

    [HarmonyPatch(typeof(MechanicalNetwork))]
    class MechanicalNetwork_Patches
    {
        [HarmonyPatch(nameof(MechanicalNetwork.updateNetwork))]
        [HarmonyTranspiler]
        static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, ILGenerator il)
        {
            var methodInfo = AccessTools.Method(typeof(MechanicaModSystem), nameof(MechanicaModSystem.updateNetwork));

            return new[]
            {
                // Push 'this' for instance fields
                new CodeInstruction(OpCodes.Ldarg_0), // this

                // Load instance fields
                new CodeInstruction(OpCodes.Ldarg_0), // this for field access
                new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(MechanicalNetwork), "mechanicalPowerMod")),

                new CodeInstruction(OpCodes.Ldarg_0), // this for field access
                new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(MechanicalNetwork), "nodes")),

                // Load tick (Ldarg_1, since this is the first parameter after `this`)
                new CodeInstruction(OpCodes.Ldarg_1),


                // Now call your method
                new CodeInstruction(OpCodes.Call, methodInfo)
            };
        }
    }

    [HarmonyPatch(typeof(BEBehaviorMPBase))]
    class BEBehaviorMPBase_Patches
    {
        //[HarmonyPatch(nameof(BEBehaviorMPBase.GetBlockInfo))]
        //[HarmonyPostfix]
        static void displayNetworkInfo(BEBehaviorMPBase __instance, IPlayer forPlayer, StringBuilder sb)
        {
            var network = __instance.Network;
            var speed = 0f;
            var inertia = 0f;
            var torque = 0f;
            var resistance = 0f;
            if (network != null)
            {
                speed = (network?.Speed).GetValueOrDefault();
                inertia = (__instance.Api.ModLoader.GetModSystem<MechanicaModSystem>().extraNetworkData.GetOrCreateValue(network).networkInertia);
                torque = (network?.NetworkTorque).GetValueOrDefault();
                resistance = (network?.NetworkResistance).GetValueOrDefault();

                sb.AppendLine("——— Powertrain ———");
                //sb.AppendLine($"Torque: {Math.Round(torque * MechanicaModSystem.tokNewtonsRatio, 3)} kNm");
                //sb.AppendLine($"Resistance: {Math.Round(resistance * MechanicaModSystem.tokNewtonsRatio, 3)} kNm");
                sb.AppendLine($"Power: {Math.Round(torque * speed * MechanicaModSystem.toKWattsRatio, 3)} kW");
                sb.AppendLine($"Kinetic Energy: {Math.Round(Math.Pow(speed * MechanicaModSystem.toRadSecRatio, 2) * inertia / 2, 3)} J");
                //sb.AppendLine($"Acceleration: {Math.Round((Math.Abs(torque) - resistance) / inertia * (torque >= 0 ? 1f : -1f), 3 )} rpm/s\n");
                sb.AppendLine();
            }

            speed = speed * __instance.GearedRatio;
            __instance.GetExtras(out inertia);
            torque = __instance.GetTorque(0, speed, out resistance);
            sb.AppendLine("——— Device ———");
            sb.AppendLine($"Speed: {Math.Round(speed * MechanicaModSystem.toRPMRatio, 3)} rpm");
            sb.AppendLine($"Power: {Math.Round((torque - resistance) * speed * MechanicaModSystem.toKWattsRatio, 3)} kW");
            sb.AppendLine($"Kinetic Energy: {Math.Round(Math.Pow(speed * MechanicaModSystem.toRadSecRatio, 2) * inertia / 2, 3)} J");
            //sb.AppendLine($"Resistance: {Math.Round(resistance * MechanicaModSystem.tokNewtonsRatio, 3)} kNm");

        }

        static MethodInfo joinNetwork = AccessTools.Method(typeof(MechanicaModSystem), "joinNetwork");
        static FieldInfo networkField = AccessTools.Field(typeof(BEBehaviorMPBase), "network");

        [HarmonyPatch(nameof(BEBehaviorMPBase.JoinNetwork))]
        [HarmonyTranspiler]
        static IEnumerable<CodeInstruction> JoinNetwork(IEnumerable<CodeInstruction> instructions)
        {
            return new[]
            {
                // Load arguments for broadcastExtras
                new CodeInstruction(OpCodes.Ldarg_0),              // this

                new CodeInstruction(OpCodes.Ldarg_0),              // this
                new CodeInstruction(OpCodes.Ldflda, networkField),  // this.network

                new CodeInstruction(OpCodes.Ldarg_1),              // network

                new CodeInstruction(OpCodes.Call, joinNetwork),

                new CodeInstruction(OpCodes.Ret)
            };
        }
    }

    [HarmonyPatch(typeof(MechanicalPowerMod))]
    static class MechanicalPowerMod_Patches
    {
        static MethodInfo broadcastExtras = AccessTools.Method(typeof(MechanicaModSystem), "broadcastExtras");
        static MethodInfo setupExtraNetworking = AccessTools.Method(typeof(MechanicaModSystem), "setupExtraNetworking");
        static MethodInfo rebuildNetworkIncludingOrphanedDevices = AccessTools.Method(typeof(MechanicaModSystem), "rebuildNetworkIncludingOrphanedDevices");

        static FieldInfo apiField = AccessTools.Field(typeof(MechanicalPowerMod), "Api");
        static FieldInfo dataField = AccessTools.Field(typeof(MechanicalPowerMod), "data");
        static FieldInfo clientNwField = AccessTools.Field(typeof(MechanicalPowerMod), "clientNwChannel");
        static FieldInfo serverNwField = AccessTools.Field(typeof(MechanicalPowerMod), "serverNwChannel");



        //[HarmonyPatch(nameof(MechanicalPowerMod.Start))]
        //[HarmonyTranspiler]
        //static IEnumerable<CodeInstruction> Start(IEnumerable<CodeInstruction> instructions)
        //{
        //    var codes = new List<CodeInstruction>(instructions);
        //
        //    int lastRetIndex = codes.FindLastIndex(code => code.opcode == OpCodes.Ret);
        //
        //    if (lastRetIndex == -1)
        //    {
        //        throw new Exception("Could not find a ret instruction in Start");
        //    }
        //    // Load `this` for instance fields
        //    codes.InsertRange(lastRetIndex, new[]
        //    {
        //        new CodeInstruction(OpCodes.Ldarg_0),              // this
        //        new CodeInstruction(OpCodes.Ldfld, apiField),      // this.Api
        //        new CodeInstruction(OpCodes.Ldarg_0),              // this
        //        new CodeInstruction(OpCodes.Ldfld, clientNwField), // this.clientNwChannel
        //        new CodeInstruction(OpCodes.Ldarg_0),              // this
        //        new CodeInstruction(OpCodes.Ldfld, serverNwField), // this.serverNwChannel
        //        new CodeInstruction(OpCodes.Call, setupExtraNetworking)
        //    });
        //
        //    return codes;
        //}

        [HarmonyPatch(nameof(MechanicalPowerMod.broadcastNetwork))]
        [HarmonyTranspiler]
        static IEnumerable<CodeInstruction> broadcastNetwork(IEnumerable<CodeInstruction> instructions)
        {
            return new[]
            {
                // Load arguments for broadcastExtras
                new CodeInstruction(OpCodes.Ldarg_0),              // this
                new CodeInstruction(OpCodes.Ldfld, apiField),     // this.Api

                new CodeInstruction(OpCodes.Ldarg_0),              // this
                new CodeInstruction(OpCodes.Ldfld, dataField),     // this.data

                new CodeInstruction(OpCodes.Ldarg_1),              // packet

                new CodeInstruction(OpCodes.Call, broadcastExtras),

                new CodeInstruction(OpCodes.Ret)
            };
        }

        [HarmonyPatch(nameof(MechanicalPowerMod.RebuildNetwork))]
        [HarmonyTranspiler]
        static IEnumerable<CodeInstruction> RebuildNetwork(IEnumerable<CodeInstruction> instructions)
        {
            return new[]
            {
                // Load arguments for broadcastExtras
                new CodeInstruction(OpCodes.Ldarg_0),              // this
                new CodeInstruction(OpCodes.Ldarg_1),              // network
                new CodeInstruction(OpCodes.Ldarg_2),              // nowRemovedNode

                new CodeInstruction(OpCodes.Call, rebuildNetworkIncludingOrphanedDevices),

                new CodeInstruction(OpCodes.Ret)
            };
        }

    }
    
    [HarmonyPatch(typeof(BEBehaviorWindmillRotor))]
    static class BEBehaviorWindmillRotor_Patches
    {
        //[HarmonyPatch(nameof(BEBehaviorWindmillRotor.GetBlockInfo))]
        //[HarmonyTranspiler]
        static IEnumerable<CodeInstruction> GetBlockInfoTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            return new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0), // this

                // Load instance fields
                new CodeInstruction(OpCodes.Ldarg_0), // this for field access
                new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(BEBehaviorWindmillRotor), "windSpeed")), // this.capi

                new CodeInstruction(OpCodes.Ldarg_1), // forPlayer
                new CodeInstruction(OpCodes.Ldarg_2), // sb

                // Now call your method
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(BEBehaviorWindmillRotor_Patches), nameof(BEBehaviorWindmillRotor_Patches.GetBlockInfo)))
            };
        }

        static void GetBlockInfo(BEBehaviorWindmillRotor rotor, double windSpeed, IPlayer forPlayer, StringBuilder sb)
        {
            // Call base class method manually via reflection
            // This is slow, but this method isn't getting called alot.
            MethodInfo baseMethod = typeof(BEBehaviorMPBase).GetMethod("GetBlockInfo",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

            baseMethod.Invoke(rotor, new object[] { forPlayer, sb });
            sb.AppendLine(string.Format(Lang.Get("Wind speed: {0}%", (int)(100 * windSpeed))));
        }
    }
}