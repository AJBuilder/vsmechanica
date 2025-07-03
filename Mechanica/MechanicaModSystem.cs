using HarmonyLib;
using ProtoBuf;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Text;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent.Mechanics;
using static System.Runtime.InteropServices.JavaScript.JSType;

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

    public class MechanicaModSystem : ModSystem
    {

        ICoreAPI Api;
        IClientNetworkChannel clientNwChannel;
        IServerNetworkChannel serverNwChannel;
        MechanicalPowerMod manager;
        Harmony harmony;

        static float defaultInertia = 0.02f;
        static int steps = 3;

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

                float resistance;
                float inertia;
                foreach (IMechanicalPowerNode powerNode in nodes.Values)
                {
                    float r = powerNode.GearedRatio;
                    totalTorque += r * powerNode.GetTorque(tick, speed * r, out resistance);
                    totalResistance += r * resistance;

                    if (powerNode is IMechanicalPowerNodeExtras nodeExtras)
                    {
                        nodeExtras.GetExtras(out inertia);
                    }
                    else
                    {
                        inertia = defaultInertia;
                    }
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
                if (Math.Abs(speed) < 0.00001f) speed = 0f;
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

        public void RebuildNetwork(MechanicalNetwork network, IMechanicalPowerDevice nowRemovedNode = null)
        {
            network.Valid = false;

            if (Api.Side == EnumAppSide.Server) manager.DeleteNetwork(network);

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

        public override void Dispose()
        {
            harmony?.UnpatchAll(Mod.Info.ModID);
        }

    }
    

    [HarmonyPatch(typeof(MechanicalNetwork))]
    class MechanicalNetworkPatches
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
        [HarmonyPatch(nameof(BEBehaviorMPBase.GetBlockInfo))]
        [HarmonyPostfix]
        static void displayNetworkInfo(BEBehaviorMPBase __instance, IPlayer forPlayer, StringBuilder sb)
        {
            var network = __instance.Network;
            var speed = (network?.Speed).GetValueOrDefault();
            var inertia = (__instance.Api.ModLoader.GetModSystem<MechanicaModSystem>().extraNetworkData.GetOrCreateValue(network).networkInertia);
            var torque = (network?.NetworkTorque).GetValueOrDefault();
            var resistance = (network?.NetworkResistance).GetValueOrDefault();

            sb.Append($"Torque: {Math.Round(torque, 3)} Nm\n");
            sb.Append($"Resistance: {Math.Round(resistance, 3)} Nm\n");
            sb.Append($"Speed: {Math.Round(speed * __instance.GearedRatio, 3)} rpm\n");
            sb.Append($"Kinetic Energy: {Math.Round(Math.Pow(speed, 2) * inertia, 3)} J\n");
            sb.Append($"Power: {Math.Round(torque * speed, 3)} W\n");
            sb.Append($"Acceleration: {Math.Round((Math.Abs(torque) - resistance) / inertia * (torque >= 0 ? 1f : -1f), 3 )} rpm/s\n");
        }
    }

    [HarmonyPatch(typeof(MechanicalPowerMod))]
    static class MechanicalPowerMod_Patches
    {
        static MethodInfo broadcastExtras = AccessTools.Method(typeof(MechanicaModSystem), "broadcastExtras");
        static MethodInfo setupExtraNetworking = AccessTools.Method(typeof(MechanicaModSystem), "setupExtraNetworking");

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
    }

}
