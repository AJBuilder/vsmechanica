using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using System.Text;
using System.Threading.Tasks;
using Vintagestory.API.Client;
using Vintagestory.GameContent.Mechanics;

namespace Mechanica.Patches
{
    [HarmonyPatch(typeof(MechNetworkRenderer))]
    class MechNetworkRendererPatches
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
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(MechNetworkRendererPatches), nameof(MechNetworkRendererPatches.AddDevice)))
            };
        }
    }
}
