using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent.Mechanics;

namespace Mechanica
{
    public class BEBehaviorFlywheel : BEBehaviorMPBase, IMechanicalPowerNodeExtras
    {
        public float inertia;
        public BEBehaviorFlywheel(BlockEntity blockentity) : base(blockentity)
        {
        }

        public override void Initialize(ICoreAPI api, JsonObject properties)
        {
            inertia = Block.Attributes["inertia"].AsFloat();
            switch (Block.Variant["rotation"])
            {
                case "ns":
                    AxisSign = new int[] { 0, 0, -1 };
                    break;

                case "we":
                    AxisSign = new int[] { -1, 0, 0 };
                    break;

                case "ud":
                    AxisSign = new int[] { 0, 1, 0 };
                    break;
            }
            base.Initialize(api, properties);
        }

        public void GetExtras(out float inertia)
        {
            inertia = this.inertia;
        }

        public override float GetResistance()
        {
            return 0.001f;
        }
    }
}
