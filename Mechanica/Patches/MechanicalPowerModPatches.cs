using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent.Mechanics;

namespace Mechanica.Patches
{


    [HarmonyPatch(typeof(MechanicalPowerMod))]
    static class MechanicalPowerModPatches
    {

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
        static IEnumerable<CodeInstruction> broadcastNetworTranspilerk(IEnumerable<CodeInstruction> instructions)
        {
            return new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0),              // this
                new CodeInstruction(OpCodes.Ldfld, apiField),     // this.Api

                new CodeInstruction(OpCodes.Ldarg_0),              // this
                new CodeInstruction(OpCodes.Ldfld, dataField),     // this.data

                new CodeInstruction(OpCodes.Ldarg_1),              // packet

                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(MechanicalPowerModPatches), nameof(MechanicalPowerModPatches.broadcastNetwork))),

                new CodeInstruction(OpCodes.Ret),
            };
        }

        public static void broadcastNetwork(ICoreAPI api, MechPowerData data, MechNetworkPacket packet)
        {
            var network = data.networksById[packet.networkId];
            api.ModLoader.GetModSystem<MechanicaCoreModSystem>().serverNwChannel.BroadcastPacket(new MechNetworkWithExtrasPacket
            {
                baseData = packet,
                extraData = MechanicaCoreModSystem.extraNetworkData.GetOrCreateValue(network),
            });
        }

        [HarmonyPatch(nameof(MechanicalPowerMod.RebuildNetwork))]
        [HarmonyTranspiler]
        static IEnumerable<CodeInstruction> RebuildNetworkTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            return new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0),              // this
                new CodeInstruction(OpCodes.Ldarg_1),              // network
                new CodeInstruction(OpCodes.Ldarg_2),              // nowRemovedNode

                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(MechanicalPowerModPatches), nameof(MechanicalPowerModPatches.RebuildNetwork))),

                new CodeInstruction(OpCodes.Ret)
            };
        }

        public static void RebuildNetwork(MechanicalPowerMod manager, MechanicalNetwork network, IMechanicalPowerDevice nowRemovedNode)
        {
            var api = manager.Api;
            network.Valid = false;

            // It looks like rebuilding is different between client/server.
            // The client will see the removed block still and use it for discovery.
            // How does this even work in the first place???
            if (api.Side == EnumAppSide.Client) return;

            if (network.nodes.Values.Count == 0)
            {
                // This case shouldn't happen, but it does occasionally, should get debugged eventually, until then, it makes no sense to spam the log files with this
                //if (Api.Side == EnumAppSide.Server) Api.Logger.Notification("Mech. Network with id " + network.networkId + " had zero nodes?");
                return;
            }

            var wasMoving = Math.Abs(network.Speed) > -0;

            var nnodes = network.nodes.Values.ToArray();
            var newNetworks = new List<MechanicalNetwork>();

            //foreach (var nnode in nnodes)
            //{
            //    nnode.LeaveNetwork();
            //}

            foreach (var nnode in nnodes)
            {
                //nnode.LeaveNetwork();
                if (!(nnode is IMechanicalPowerDevice)) continue;
                IMechanicalPowerDevice newnode = api.World.BlockAccessor.GetBlockEntity((nnode as IMechanicalPowerDevice).Position)?.GetBehavior<BEBehaviorMPBase>() as IMechanicalPowerDevice;
                if (newnode == null) continue;

                // Start discovery from this node.
                if ((nowRemovedNode == null || newnode.Position != nowRemovedNode.Position) && (newnode.Network == null || !newnode.Network.Valid))
                {
                    //nnode.LeaveNetwork();
                    BlockFacing oldTurnDir = newnode.GetPropagationDirection();
                    float oldGearRatio = newnode.GearedRatio;
                    bool wasReversed = newnode.isRotationReversed();
                    var discoveryDir = newnode.OutFacingForNetworkDiscovery;
                    MechanicalNetwork newNetwork = null;
                    if (discoveryDir != null)
                    {
                        newNetwork = newnode.CreateJoinAndDiscoverNetwork(discoveryDir);
                    }
                    else
                    {
                        if (wasMoving)
                        {
                            foreach (var face in BlockFacing.ALLFACES)
                            {
                                IMechanicalPowerBlock block = newnode.Block as IMechanicalPowerBlock;
                                if (block.HasMechPowerConnectorAt(api.World, newnode.Position, face))
                                {
                                    newNetwork = newnode.CreateJoinAndDiscoverNetwork(face);
                                }
                            }
                        }
                    }

                    if(newNetwork != null)
                    {
                        //bool reversed = (newnode.GetPropagationDirection() == oldTurnDir.Opposite) ^ wasReversed;
                        //bool reversed = (newnode.GetPropagationDirection() == oldTurnDir.Opposite) ^ wasReversed ^ newNetwork.DirectionHasReversed;
                        bool reversed = newNetwork.DirectionHasReversed;// ^ wasReversed;
                        newNetwork.DirectionHasReversed = false;
                        newNetwork.Speed = (reversed ? -network.Speed : network.Speed) * oldGearRatio;
                        newNetwork.AngleRad = network.AngleRad;
                        newNetwork.TotalAvailableTorque = reversed ? -network.TotalAvailableTorque : network.TotalAvailableTorque;
                        newNetwork.NetworkResistance = network.NetworkResistance;
                        network.GetExtras(out float inertia);
                        newNetwork.SetInertia(inertia);
                        newNetworks.Add(newNetwork);
                    }
                }
            }

            // We do this last just in case any networks merge or change?
            // This was necessary at one point when figuring out the above. Not sure about now.
            foreach(var n in newNetworks)
            {
                n.broadcastData();
            }
            manager.DeleteNetwork(network);
        }


    }

}
