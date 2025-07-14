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

            var speed1 = 0f;
            if (deviceNetwork != null)
            {
                // Let's consider the joining of two networks as a perfectly inelastic collision.
                // They both have starting momentum, but after colliding "stick together" and share the same momentum.
                // finalSpeed = (inertia1*speed1 + inertia2*speed2) / (inertia1 + inertia2)
                speed1 = deviceNetwork.Speed * device.GearedRatio;
                if (deviceNetwork != network)
                {
                    device.LeaveNetwork();
                }
            }

            deviceNetwork = network;

            if (network == null) device.NetworkId = 0;
            else
            {
                var speed2 = network.Speed;
                var oldTurnDir = device.GetPropagationDirection();
                network.Join(device);
                device.NetworkId = network.networkId;
                device.GetExtras(out float inertia1);
                network.GetExtras(api, out float inertia2);
                bool reversed = device.GetPropagationDirection() == oldTurnDir.Opposite;
                network.Speed = (inertia1 * speed1 * (reversed ? -1f : 1f) + inertia2 * speed2) / (inertia1 + inertia2);
            }

            device.Blockentity.MarkDirty();
        }


        //[HarmonyPatch(nameof(BEBehaviorMPBase.FromTreeAttributes))]
        //[HarmonyTranspiler]
        //static IEnumerable<CodeInstruction> FromTreeAttributesTranspiler(IEnumerable<CodeInstruction> instructions)
        //{
        //    return new[]
        //    {
        //        new CodeInstruction(OpCodes.Ldarg_0),              // this
        //
        //        new CodeInstruction(OpCodes.Ldarg_0),                                                                // this
        //        new CodeInstruction(OpCodes.Ldflda, AccessTools.Field(typeof(BEBehaviorMPBase), "propagationDir")),  // this.propagationDir
        //
        //        new CodeInstruction(OpCodes.Ldarg_0),              // this
        //        new CodeInstruction(OpCodes.Ldflda, AccessTools.Field(typeof(BEBehaviorMPBase), "gearedRatio")),  // this.propagationDir
        //
        //        new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(BEBehaviorMPBasePatches), "JoinNetwork")),
        //
        //        new CodeInstruction(OpCodes.Ret)
        //    };
        //}
        public static void FromTreeAttributes(BEBehaviorMPBase device, ref BlockFacing propagationDir, ref float gearedRatio, ref long networkId, ref MechanicalNetwork network, ref MechanicalPowerMod manager, ITreeAttribute tree, IWorldAccessor worldAccessForResolve)
        {
            // Don't need to do this for now since it it's an empty function.
            //base.FromTreeAttributes(tree, worldAccessForResolve);

            long nowNetworkId = tree.GetLong("networkid");
            if (worldAccessForResolve.Side == EnumAppSide.Client)
            {
                propagationDir = BlockFacing.ALLFACES[tree.GetInt("turnDirFromFacing")];
                gearedRatio = tree.GetFloat("g");

                if (networkId != nowNetworkId)   //don't ever change network settings from tree on server side - networkId is not data to be saved  (otherwise would mess up networks on chunk loading, if BE tree loaded after a BE has already had network assigned on the server by propagation from a neighbour)
                {
                    networkId = 0;
                    if (worldAccessForResolve.Side == EnumAppSide.Client)
                    {
                        networkId = nowNetworkId;
                        if (networkId == 0)
                        {
                            device.LeaveNetwork();
                            network = null;
                        }
                        else if (manager != null)
                        {
                            device.JoinNetwork(manager.GetOrCreateNetwork(networkId));
                            device.Blockentity.MarkDirty();
                        }
                    }
                }
            }

            device.SetOrientations();
            typeof(BEBehaviorMPBase).GetMethod("updateShape", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(device, new object[] { worldAccessForResolve });
        }

    }
}
