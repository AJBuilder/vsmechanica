using HarmonyLib;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Text;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.Config;
using Vintagestory.GameContent.Mechanics;

namespace Mechanica.Patches
{

    [HarmonyPatch(typeof(BEBehaviorWindmillRotor))]
    static class BEBehaviorWindmillRotorPatches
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
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(BEBehaviorWindmillRotorPatches), nameof(BEBehaviorWindmillRotorPatches.GetBlockInfo)))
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
