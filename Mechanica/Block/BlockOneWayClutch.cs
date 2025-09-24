using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent.Mechanics;
using Mechanica.BlockEntity;

namespace Mechanica.Block
{
    public class BlockOneWayClutch : BlockClutch
    {
        public override bool OnBlockInteractStart(IWorldAccessor world, IPlayer byPlayer, BlockSelection blockSel)
        {
            BEOneWayClutch be = world.BlockAccessor.GetBlockEntity(blockSel.Position) as BEOneWayClutch;
            if (be != null) return be.OnInteract(byPlayer);

            return base.OnBlockInteractStart(world, byPlayer, blockSel);
        }

        public override void Activate(IWorldAccessor world, Caller caller, BlockSelection blockSel, ITreeAttribute activationArgs)
        {
            BEOneWayClutch be = world.BlockAccessor.GetBlockEntity(blockSel.Position) as BEOneWayClutch;
            if (be == null) return;

            if (activationArgs != null && activationArgs.HasAttribute("engaged"))
            {
                // For one-way clutch, check PlayerDesiredEngaged instead of Engaged
                if (activationArgs.GetBool("engaged") == be.PlayerDesiredEngaged) return;
            }
            be.OnInteract(caller.Player);
        }

        public override void OnNeighbourBlockChange(IWorldAccessor world, BlockPos pos, BlockPos neibpos)
        {
            BEOneWayClutch be = world.BlockAccessor.GetBlockEntity(pos) as BEOneWayClutch;
            be?.onNeighbourChange(neibpos);
        }
    }
}