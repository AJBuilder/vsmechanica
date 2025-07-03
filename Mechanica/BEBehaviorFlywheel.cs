using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.GameContent.Mechanics;

namespace Mechanica
{
    public class BEBehaviorFlywheel : BEBehaviorMPBase, IMechanicalPowerNodeExtras
    {
        public BEBehaviorFlywheel(BlockEntity blockentity) : base(blockentity)
        {
        }

        public void GetExtras(out float inertia)
        {
            inertia = 5f;
        }

        public override float GetResistance()
        {
            return 0.001f;
        }
    }
}
