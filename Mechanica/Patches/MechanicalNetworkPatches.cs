using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent.Mechanics;
using Mechanica.Utilities;

namespace Mechanica.Patches
{
    [HarmonyPatch(typeof(MechanicalNetwork))]
    class MechanicalNetworkPatches
    {
        [HarmonyPatch(nameof(MechanicalNetwork.updateNetwork))]
        [HarmonyTranspiler]
        static IEnumerable<CodeInstruction> updateNetworkTranspiler(IEnumerable<CodeInstruction> instructions, ILGenerator il)
        {
            return new[]
            {
                // Push 'this'
                new CodeInstruction(OpCodes.Ldarg_0), // this

                // Load instance fields
                new CodeInstruction(OpCodes.Ldarg_0), // this for field access
                new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(MechanicalNetwork), "mechanicalPowerMod")),

                new CodeInstruction(OpCodes.Ldarg_0), // this for field access
                new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(MechanicalNetwork), "nodes")),

                // Load tick (Ldarg_1, since this is the first parameter after `this`)
                new CodeInstruction(OpCodes.Ldarg_1),

                // Now call your method
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(MechanicalNetworkPatches), nameof(MechanicalNetworkPatches.updateNetwork)))
            };
        }

        public static void updateNetwork(MechanicalNetwork network, MechanicalPowerMod power_mod, Dictionary<BlockPos, IMechanicalPowerNode> nodes, long tick)
        {
            float stepSize = 1f / MechanicaCoreModSystem.server_config.steps;
            float speed = network.Speed;
            float totalTorque = 0f;
            float totalResistance = 0f;
            float totalInertia = 0f;

            for (int i = 0; i < MechanicaCoreModSystem.server_config.steps; i++)
            {
                // Ensure no speed discontinuities if whole network direction suddenly reverses (e.g. because a block was added or removed)
                if (network.DirectionHasReversed)
                {
                    speed = -speed;
                    network.DirectionHasReversed = false;
                    //TurnDir = TurnDir == EnumRotDirection.Clockwise ? EnumRotDirection.Counterclockwise : EnumRotDirection.Clockwise;
                }

                // Use the shared calculation function
                //bool hasStartingNode = false;
                //if (torque != 0f) hasStartingNode = true; TODO: Check for OutFacingForNetworkDiscovery
                (speed, totalTorque, totalResistance, totalInertia) = NetworkCalculationUtils.CalculateNetworkSpeed(nodes.Values, speed, tick, stepSize);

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
            network.TotalAvailableTorque = totalTorque;
            network.NetworkResistance = totalResistance;
            MechanicaCoreModSystem.extraNetworkData.GetOrCreateValue(network).networkInertia = totalInertia;
        }


        //[HarmonyPatch(nameof(MechanicalNetwork.Leave))]
        //[HarmonyTranspiler]
        //static IEnumerable<CodeInstruction> leaveTranspiler(IEnumerable<CodeInstruction> instructions, ILGenerator il)
        //{
        //    return new[]
        //    {
        //        // Push 'this'
        //        new CodeInstruction(OpCodes.Ldarg_0), // this
        //
        //        // Load node (Ldarg_1, since this is the first parameter after `this`)
        //        new CodeInstruction(OpCodes.Ldarg_1),
        //        
        //        // Load instance fields
        //        new CodeInstruction(OpCodes.Ldarg_0), // this for field access
        //        new CodeInstruction(OpCodes.Ldfld, AccessTools.Field(typeof(MechanicalNetwork), "mechanicalPowerMod")),
        //
        //        // Now call your method
        //        new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(MechanicalNetworkPatches), nameof(MechanicalNetworkPatches.Leave)))
        //    };
        //}
        //
        //public static void Leave(MechanicalNetwork network, IMechanicalPowerNode node, MechanicalPowerMod power_mod)
        //{
        //    BlockPos position = node.GetPosition();
        //    network.nodes.Remove(position);
        //    Vec3i key = new Vec3i(position.X / 32, position.Y / 32, position.Z / 32);
        //    network.inChunks.TryGetValue(key, out var value);
        //    if (value <= 1)
        //    {
        //        network.inChunks.Remove(key);
        //    }
        //    else
        //    {
        //        network.inChunks[key] = value - 1;
        //    }
        //
        //    if(network.nodes.Count == 0)
        //    {
        //        power_mod.DeleteNetwork(network);
        //    }
        //}
        //}
    }
}
