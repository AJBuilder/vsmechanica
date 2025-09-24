using Mechanica.Interfaces;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.GameContent.Mechanics;

namespace Mechanica.Content
{
    public class BEBehaviorFlywheel : BEBehaviorMPBase, IMechanicalPowerNodeExtras
    {
        public float inertia;
        public BEBehaviorFlywheel(Vintagestory.API.Common.BlockEntity blockentity) : base(blockentity)
        {
        }

        public override void Initialize(ICoreAPI api, JsonObject properties)
        {
            base.Initialize(api, properties);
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
        }

        public void GetExtras(out float inertia)
        {
            if (this.inertia == 0)
            {
                this.inertia = Block.Attributes["inertia"].AsFloat();
            }
            inertia = this.inertia;
        }

        public override float GetResistance()
        {
            return 0.001f;
        }
    }
}
