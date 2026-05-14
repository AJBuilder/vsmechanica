using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Diagnostics;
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
    [HarmonyPatch(typeof(BEBehaviorMPBase))]
    class BEBehaviorMPBasePatches
    {
        //[HarmonyPatch(nameof(BEBehaviorMPBase.GetBlockInfo))]
        //[HarmonyPostfix]
        static void GetBlockInfoPostfix(BEBehaviorMPBase __instance, IPlayer forPlayer, StringBuilder sb)
        {
            var network = __instance.Network;
            var speed = 0f;
            var inertia = 0f;
            var torque = 0f;
            var resistance = 0f;
            if (network != null)
            {
                speed = (network?.Speed).GetValueOrDefault();
                inertia = MechanicaCoreModSystem.extraNetworkData.GetOrCreateValue(network).networkInertia;
                torque = (network?.NetworkTorque).GetValueOrDefault();
                resistance = (network?.NetworkResistance).GetValueOrDefault();

                sb.AppendLine("——— Powertrain ———");
                //sb.AppendLine($"Torque: {Math.Round(torque * MechanicaModSystem.tokNewtonsRatio, 3)} kNm");
                //sb.AppendLine($"Resistance: {Math.Round(resistance * MechanicaModSystem.tokNewtonsRatio, 3)} kNm");
                sb.AppendLine($"Power: {Math.Round(torque * speed * MechanicaCoreModSystem.toKWattsRatio, 3)} kW");
                sb.AppendLine($"Kinetic Energy: {Math.Round(Math.Pow(speed * MechanicaCoreModSystem.toRadSecRatio, 2) * inertia / 2, 3)} J");
                //sb.AppendLine($"Acceleration: {Math.Round((Math.Abs(torque) - resistance) / inertia * (torque >= 0 ? 1f : -1f), 3 )} rpm/s\n");
                sb.AppendLine();
            }

            speed = speed * __instance.GearedRatio;
            __instance.GetExtras(out inertia);
            torque = __instance.GetTorque(0, speed, out resistance);
            sb.AppendLine("——— Device ———");
            sb.AppendLine($"Speed: {Math.Round(speed * MechanicaCoreModSystem.toRPMRatio, 3)} rpm");
            sb.AppendLine($"Power: {Math.Round((torque - resistance) * speed * MechanicaCoreModSystem.toKWattsRatio, 3)} kW");
            sb.AppendLine($"Kinetic Energy: {Math.Round(Math.Pow(speed * MechanicaCoreModSystem.toRadSecRatio, 2) * inertia / 2, 3)} J");
            //sb.AppendLine($"Resistance: {Math.Round(resistance * MechanicaModSystem.tokNewtonsRatio, 3)} kNm");

        }

        [HarmonyPatch(nameof(BEBehaviorMPBase.JoinNetwork))]
        [HarmonyTranspiler]
        static IEnumerable<CodeInstruction> JoinNetworkTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            return new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0),              // this

                new CodeInstruction(OpCodes.Ldarg_0),              // this
                new CodeInstruction(OpCodes.Ldflda, AccessTools.Field(typeof(BEBehaviorMPBase), "network")),  // this.network

                new CodeInstruction(OpCodes.Ldarg_1),              // network

                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(BEBehaviorMPBasePatches), "JoinNetwork")),

                new CodeInstruction(OpCodes.Ret)
            };
        }
        public static void JoinNetwork(BEBehaviorMPBase device, ref MechanicalNetwork deviceNetwork, MechanicalNetwork network)
        {
            var api = device.Api;

            if (deviceNetwork == network) return; // No op if we would be joining the same network.

            // Let's consider the joining of two networks as a perfectly inelastic collision.
            // They both have starting momentum, but after colliding "stick together" and share the same momentum.
            // finalSpeed = (inertia1*speed1 + inertia2*speed2) / (inertia1 + inertia2)

            var deviceSpeed = 0f;
            device.GetExtras(out float deviceInertia);

            // Handle leaving of old network
            if (deviceNetwork != null)
            {
                // Cache speed for later
                deviceSpeed = deviceNetwork.Speed * device.GearedRatio * (device.isRotationReversed() ? 1f : -1f);

                // Update old networks inertia
                deviceNetwork.GetExtras(out var oldNetworkInertia);
                deviceNetwork.SetInertia(oldNetworkInertia - deviceInertia);
                device.LeaveNetwork();
            }

            // Make the switch
            deviceNetwork = network;
            if (network == null) device.NetworkId = 0;
            else
            {
                // Handle joining of new network
                var networkSpeed = network.Speed;
                device.NetworkId = network.networkId;

                network.GetExtras(out float networkInertia);
                var newSpeed = (deviceInertia * deviceSpeed + networkInertia * networkSpeed) / (deviceInertia + networkInertia);
                if (!float.IsNaN(newSpeed))
                {
                    network.Speed = newSpeed;
                    // We also need to update the network inertias in case there
                    // are multiple joins before the next network update.
                    // i.e. when two networks are combined.
                    network.SetInertia(networkInertia + deviceInertia);
                }
                network.Join(device);
            }

            device.Blockentity.MarkDirty();
        }


        [HarmonyPatch(nameof(BEBehaviorMPBase.FromTreeAttributes))]
        [HarmonyTranspiler]
        static IEnumerable<CodeInstruction> FromTreeAttributesTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            return new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0),              // this
        
                new CodeInstruction(OpCodes.Ldarg_0),                                                                // this
                new CodeInstruction(OpCodes.Ldflda, AccessTools.Field(typeof(BEBehaviorMPBase), "propagationDir")),  // ref this.propagationDir
        
                new CodeInstruction(OpCodes.Ldarg_0),              // this
                new CodeInstruction(OpCodes.Ldflda, AccessTools.Field(typeof(BEBehaviorMPBase), "gearedRatio")),  // ref this.gearedRatio

                new CodeInstruction(OpCodes.Ldarg_0),              // this
                new CodeInstruction(OpCodes.Ldflda, AccessTools.Field(typeof(BEBehaviorMPBase), "network")),  // ref this.network

                new CodeInstruction(OpCodes.Ldarg_0),              // this
                new CodeInstruction(OpCodes.Ldflda, AccessTools.Field(typeof(BEBehaviorMPBase), "manager")),  // ref this.manager

                new CodeInstruction(OpCodes.Ldarg_1),              // tree
                new CodeInstruction(OpCodes.Ldarg_2),              // worldAccessForResolve

        
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(BEBehaviorMPBasePatches), nameof(BEBehaviorMPBasePatches.FromTreeAttributes))),
        
                new CodeInstruction(OpCodes.Ret)
            };
        }
        public static void FromTreeAttributes(BEBehaviorMPBase device, ref BlockFacing propagationDir, ref float gearedRatio, ref MechanicalNetwork network, ref MechanicalPowerMod manager, ITreeAttribute tree, IWorldAccessor worldAccessForResolve)
        {
            // Don't need to do this for now since it it's an empty function.
            //base.FromTreeAttributes(tree, worldAccessForResolve);

            long nowNetworkId = tree.GetLong("networkid");
            if (worldAccessForResolve.Side == EnumAppSide.Client)
            {
                propagationDir = BlockFacing.ALLFACES[tree.GetInt("turnDirFromFacing")];
                gearedRatio = tree.GetFloat("g");

                if (device.NetworkId != nowNetworkId)   //don't ever change network settings from tree on server side - networkId is not data to be saved  (otherwise would mess up networks on chunk loading, if BE tree loaded after a BE has already had network assigned on the server by propagation from a neighbour)
                {
                    device.NetworkId = 0;
                    if (worldAccessForResolve.Side == EnumAppSide.Client)
                    {
                        device.NetworkId = nowNetworkId;
                        if (device.NetworkId == 0)
                        {
                            device.LeaveNetwork();
                            network = null;
                        }
                        else if (manager != null)
                        {
                            // Main change of this patch.
                            // Otherwise, it doesn't leave the previous network.
                            device.JoinNetwork(manager.GetOrCreateNetwork(device.NetworkId));
                            device.Blockentity.MarkDirty();
                        }
                    }
                }
            }

            device.SetOrientations();
            typeof(BEBehaviorMPBase).GetMethod("updateShape", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(device, new object[] { worldAccessForResolve });
        }


        [HarmonyPatch(nameof(BEBehaviorMPBase.CreateJoinAndDiscoverNetwork))]
        [HarmonyTranspiler]
        static IEnumerable<CodeInstruction> CreateJoinAndDiscoverNetworkTranspiler(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            // Replaces:
            // ....
            //  MechanicalNetwork newNetwork = this.network;
            //  if (newNetwork == null)
            //  {
            //      newNetwork = manager.CreateNetwork(this);
            //      var codes = new List<CodeInstruction>(instructions);
            // ....
            // With:
            // ....
            //  MechanicalNetwork newNetwork = this.network;
            //  if (newNetwork == null || !newNetwork.Valid)
            //  {
            //      newNetwork = manager.CreateNetwork(this);
            //      var codes = new List<CodeInstruction>(instructions);
            // ....

            var codes = new List<CodeInstruction>(instructions);

            // We'll need labels to jump to the modified blocks
            Label ifTrueLabel = generator.DefineLabel();

            // The network field that gets assigned to a local variable
            FieldInfo networkField = AccessTools.Field(typeof(BEBehaviorMPBase), "network");

            var getValidProp = typeof(MechanicalNetwork).GetProperty("Valid").GetGetMethod();

            for (int i = 0; i < codes.Count; i++)
            {
                // Look for: if (newNetwork == null)
                if (
                    i >= 3 &&
                    codes[i-3].opcode == OpCodes.Ldarg_0 &&
                    codes[i-2].opcode == OpCodes.Ldfld &&
                    codes[i-2].operand is FieldInfo fieldInfo &&
                    fieldInfo == networkField &&
                    codes[i-1].opcode == OpCodes.Stloc_3 &&
                    codes[i].opcode == OpCodes.Ldloc_3 &&
                    codes[i + 1].opcode == OpCodes.Brtrue_S
                )
                {
                    // Save original jump label
                    var originalJumpLabel = (Label)codes[i + 1].operand;

                    // Replace with compound condition
                    // First check: if (newNetwork == null)
                    yield return codes[i]; // ldloc newNetwork
                    yield return new CodeInstruction(OpCodes.Brfalse_S, ifTrueLabel); // If null, skip valid check.

                    // Second check: if (!newNetwork.Valid)
                    yield return new CodeInstruction(OpCodes.Ldloc_3); // ldloc newNetwork
                    yield return new CodeInstruction(OpCodes.Callvirt, getValidProp);    // callvirt get_Valid
                    yield return new CodeInstruction(OpCodes.Brtrue_S, originalJumpLabel); // if valid, jump to branch that newNetwork != null would have jumped to.

                    // Skip original `brtrue.s`
                    i++;

                    // Label the branch that newNetwork != null would have jumped to.
                    var ifTrueBranch = codes[i + 1];
                    ifTrueBranch.labels.Add(ifTrueLabel);
                }
                else
                {
                    yield return codes[i];
                }
            }
        }

        //return new[]
        //{
        //    new CodeInstruction(OpCodes.Ldarg_0),              // this
        //
        //    new CodeInstruction(OpCodes.Ldarg_1),              // powerOutFacing
        //
        //    new CodeInstruction(OpCodes.Ldarg_0),              // this
        //    new CodeInstruction(OpCodes.Ldflda, AccessTools.Field(typeof(BEBehaviorMPBase), "network")),  // ref this.network
        //
        //    new CodeInstruction(OpCodes.Ldarg_0),              // this
        //    new CodeInstruction(OpCodes.Ldflda, AccessTools.Field(typeof(BEBehaviorMPBase), "manager")),  // ref this.manager
        //    
        //    new CodeInstruction(OpCodes.Ldarg_0),              // this
        //    new CodeInstruction(OpCodes.Ldflda, AccessTools.Field(typeof(BEBehaviorMPBase), "gearedRatio")),  // ref this.gearedRatio
        //
        //
        //    new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(BEBehaviorMPBasePatches), nameof(BEBehaviorMPBasePatches.FromTreeAttributes))),
        //
        //    new CodeInstruction(OpCodes.Ret)
        //};
    }
    //public virtual MechanicalNetwork CreateJoinAndDiscoverNetwork(BEBehaviorMPBase device, BlockFacing powerOutFacing, ref MechanicalNetwork network, ref MechanicalPowerMod manager, ref float gearedRatio)
    //{
    //    BlockPos neibPos = device.Position.AddCopy(powerOutFacing);
    //    IMechanicalPowerBlock neibMechBlock = null;
    //    neibMechBlock = device.Api.World.BlockAccessor.GetBlock(neibPos) as IMechanicalPowerBlock;
    //
    //    MechanicalNetwork neibNetwork = neibMechBlock == null ? null : neibMechBlock.GetNetwork(device.Api.World, neibPos);
    //
    //    if (neibNetwork == null || !neibNetwork.Valid)
    //    {
    //        MechanicalNetwork newNetwork = device.Network;
    //        if (newNetwork == null || !newNetwork.Valid)
    //        {
    //            newNetwork = manager.CreateNetwork(device);
    //            device.JoinNetwork(newNetwork);
    //            device.SetPropagationDirection(new MechPowerPath(powerOutFacing, 1));
    //        }
    //
    //        //bool chunksLoaded = spreadTo(Api, newNetwork, neibPos, new MechPowerPath(GetPropagationDirection(), this.gearedRatio), out missingChunkPos);
    //        var parameters = new object[] {
    //            device.Api,
    //            newNetwork,
    //            neibPos,
    //            new MechPowerPath(device.GetPropagationDirection(),gearedRatio),
    //            null
    //        };
    //        bool chunksLoaded = (bool)typeof(BEBehaviorMPBase).GetMethod("spreadTo",BindingFlags.Instance | BindingFlags.NonPublic).Invoke(device, parameters);
    //        Vec3i missingChunkPos = (Vec3i)parameters[4];
    //
    //        if (network == null)
    //        {
    //            return null;
    //        }
    //
    //        if (!chunksLoaded)
    //        {
    //            network.AwaitChunkThenDiscover(missingChunkPos);
    //            manager.testFullyLoaded(network); // To trigger that allFullyLoaded gets false
    //            return network;
    //        }
    //        else
    //        {
    //            IMechanicalPowerDevice node = Api.World.BlockAccessor.GetBlockEntity(neibPos)?.GetBehavior<BEBehaviorMPBase>() as IMechanicalPowerDevice;
    //            if (node != null)
    //            {
    //                BlockFacing facing = node.IsPropagationDirection(Position, powerOutFacing) ? powerOutFacing : powerOutFacing.Opposite;
    //                SetPropagationDirection(new MechPowerPath(facing, node.GetGearedRatio(facing.Opposite), neibPos));
    //            }
    //        }
    //    }
    //    else
    //    {
    //        BEBehaviorMPBase neib = Api.World.BlockAccessor.GetBlockEntity(neibPos).GetBehavior<BEBehaviorMPBase>();
    //        if (OutFacingForNetworkDiscovery != null)
    //        {
    //            if (tryConnect(OutFacingForNetworkDiscovery))
    //            {
    //                this.gearedRatio = neib.GetGearedRatio(OutFacingForNetworkDiscovery);  //no need to set propagationDir, it's already been set by tryConnect
    //            }
    //        }
    //        else
    //        {
    //            JoinNetwork(neibNetwork);
    //            SetPropagationDirection(new MechPowerPath(neib.propagationDir, neib.GetGearedRatio(neib.propagationDir), neibPos));
    //        }
    //    }
    //
    //    return network;
    //}

}
