using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Threading.Tasks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.Client.NoObf;
using Vintagestory.GameContent.Mechanics;
using static System.Runtime.InteropServices.JavaScript.JSType;

namespace Mechanica.Patches
{


    [HarmonyPatch(typeof(MechanicalPowerMod))]
    static class MechanicalPowerModPatches
    {

        static FieldInfo apiField = AccessTools.Field(typeof(MechanicalPowerMod), "Api");
        static FieldInfo dataField = AccessTools.Field(typeof(MechanicalPowerMod), "data");
        static FieldInfo capiField = AccessTools.Field(typeof(MechanicalPowerMod), "capi");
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
        static IEnumerable<CodeInstruction> broadcastNetworTranspiler(IEnumerable<CodeInstruction> instructions)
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

            // It looks like rebuilding is different between client/server.
            // The client will see the removed block still and use it for discovery.
            // I'm not sure this worked in the first place???
            if (api.Side == EnumAppSide.Client) return;

            network.Valid = false;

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
                // But only if it isn't the nowRemovedNode and doesn't have a valid network.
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
                            {
                                if (newnode is BEBehaviorMPAngledGears angledGear)
                                {
                                    // For some reason GetMechPowerExits for the angled gear does not include it's input path unless newly placed.
                                    // As far as I can see, this breaks the contract of the function.
                                    angledGear.newlyPlaced = true;
                                }
                            }
                            // For each face, discover if it has a connector.
                            foreach (var face in BlockFacing.ALLFACES)
                            {
                                IMechanicalPowerBlock block = newnode.Block as IMechanicalPowerBlock;
                                if (block.HasMechPowerConnectorAt(api.World, newnode.Position, face))
                                {
                                    // Will not create a new network if already apart of one.
                                    newNetwork = newnode.CreateJoinAndDiscoverNetwork(face);
                                }
                            }
                            {
                                if (newnode is BEBehaviorMPAngledGears angledGear)
                                {
                                    angledGear.newlyPlaced = false;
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
                        if(!newNetworks.Any(n => n.networkId == newNetwork.networkId))
                        {
                            // We shouldn't have to check for this, yet for some reason duplicates
                            // keep getting added to this list.
                            newNetworks.Add(newNetwork);
                        }
                    }
                }
            }

            // We do this last just in case any networks merge or change?
            // This was necessary at one point when figuring out the above. Not sure about now.
            foreach (var n in newNetworks)
            {
                if(n.nodes.Count > 0)
                {
                    n.broadcastData();
                } else
                {
                    manager.DeleteNetwork(n);
                }
            }
            manager.DeleteNetwork(network);
        }



        [HarmonyPatch(typeof(MechanicalPowerMod), "OnNetworkRemovePacket")]
        [HarmonyTranspiler]
        static IEnumerable<CodeInstruction> OnNetworkRemovePacketTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            return new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0),              // this
                new CodeInstruction(OpCodes.Ldarg_1),              // networkMessage
        
                new CodeInstruction(OpCodes.Ldarg_0),              // this
                new CodeInstruction(OpCodes.Ldfld, dataField),     // this.data
        
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(MechanicalPowerModPatches), nameof(MechanicalPowerModPatches.OnNetworkRemovePacket))),
        
                new CodeInstruction(OpCodes.Ret)
            };
        }
        
        public static void OnNetworkRemovePacket(MechanicalPowerMod manager, NetworkRemovedPacket networkMessage, MechPowerData data)
        {
            if(data.networksById.TryGetValue(networkMessage.networkId, out var network))
            {
                manager.Api.ModLoader.GetModSystem<MechanicaCoreModSystem>().clientNetworksToDelete.Add(network);
            }
        }



        [HarmonyPatch(nameof(MechanicalPowerMod.OnRenderFrame))]
        [HarmonyTranspiler]
        static IEnumerable<CodeInstruction> OnRenderFrameTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            return new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0),              // this
                new CodeInstruction(OpCodes.Ldarg_1),              // deltatime
        
                new CodeInstruction(OpCodes.Ldarg_0),              // this
                new CodeInstruction(OpCodes.Ldfld, dataField),     // this.data
        
                new CodeInstruction(OpCodes.Ldarg_0),              // this
                new CodeInstruction(OpCodes.Ldfld, capiField),     // this.capi
        
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(MechanicalPowerModPatches), nameof(MechanicalPowerModPatches.OnRenderFrame))),

                new CodeInstruction(OpCodes.Ret)
            };
        }
        public static void OnRenderFrame(MechanicalPowerMod manager, float deltaTime, MechPowerData data, ClientCoreAPI capi)
        {
            if (capi.IsGamePaused) return;

            var toDelete = capi.ModLoader.GetModSystem<MechanicaCoreModSystem>().clientNetworksToDelete;

            foreach (MechanicalNetwork network in data.networksById.Values)
            {
                if (network.nodes.Count == 0 && toDelete.Contains(network))
                {
                    toDelete.Remove(network);
                    data.networksById.Remove(network.networkId);
                }
                else
                {
                    network.ClientTick(deltaTime);
                }
            }
        }

    }

}
