using Mechanica.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Mail;
using System.Numerics;
using System.Text;
using System.Threading.Tasks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.Client.NoObf;
using Vintagestory.GameContent;
using Vintagestory.GameContent.Mechanics;
using static Vintagestory.Server.Timer;

namespace Mechanica.Content
{
    
    public class ItemMPBelt : Item
    {
        public IBeltAttachable GetBEAttachable(Vintagestory.API.Common.BlockEntity blockEntity)
        {
            if (blockEntity is IBeltAttachable beAttachable)
            {
                return beAttachable;
            }
            else
            {
                var axleBehavior = blockEntity?.GetBehavior<IBeltAttachable>();
                if (axleBehavior != null) return axleBehavior;
            }
            return null;
        }
        public override void OnHeldInteractStart(ItemSlot slot, EntityAgent byEntity, BlockSelection blockSel, EntitySelection entitySel, bool firstEvent, ref EnumHandHandling handling)
        {
            if (blockSel == null || byEntity?.World == null)
            {
                base.OnHeldInteractStart(slot, byEntity, blockSel, entitySel, firstEvent, ref handling);
                return;
            }

            BlockPos onBlockPos = blockSel.Position;

            IPlayer byPlayer = null;
            if (byEntity is EntityPlayer) byPlayer = byEntity.World.PlayerByUid(((EntityPlayer)byEntity).PlayerUID);
            if (byPlayer == null) return;

            if (!byEntity.World.Claims.TryAccess(byPlayer, onBlockPos, EnumBlockAccessFlags.BuildOrBreak))
            {
                return;
            }


            bool newSys = false;
            var be = byEntity.World.BlockAccessor.GetBlockEntity(onBlockPos);
            IBeltAttachable toAttachTo = GetBEAttachable(be);
            if (toAttachTo != null)
            {
                var prevTargetPos = slot.Itemstack.Attributes.GetBlockPos("prev_target");
                if(prevTargetPos != onBlockPos && prevTargetPos != null)
                {
                    var prevTarget = GetBEAttachable(api.World.BlockAccessor.GetBlockEntity(prevTargetPos));
                    if(prevTarget != null)
                    {
                        MPBeltSystem sysToAttach = null;

                        // See if the prevTarget is already apart of a system.
                        sysToAttach = prevTarget.BeltSystem;
                        if (sysToAttach == null)
                        {
                            // If not, make a new one
                            var manager = api.ModLoader.GetModSystem<BeltsModSystem>();
                            var newSystem = manager.CreateSystem("simple");
                            newSys = true;
                            if (prevTarget.TryAttach(newSystem))
                            {
                                newSystem.SetPositionInSystem(prevTarget, 0);
                                sysToAttach = newSystem;
                            }
                        }
                        // Attach new device
                        if (sysToAttach != null)
                        {
                            if (toAttachTo.TryAttach(sysToAttach))
                            {
                                sysToAttach.SetPositionInSystem(toAttachTo, prevTarget.PositionInSystem + 1);
                                handling = EnumHandHandling.Handled;
                                if (byPlayer.WorldData.CurrentGameMode != EnumGameMode.Creative)
                                {
                                    slot.TakeOut(1);
                                    slot.OnItemSlotModified(null);
                                }
                            }
                            else if (newSys)
                            {
                                // If failed to attach, and we made a new sys for this, detach from the old one.
                                prevTarget.Detach(sysToAttach);
                                sysToAttach.OnDettach(prevTarget);
                            }
                        }
                    }
                }
                slot.Itemstack.Attributes.SetBlockPos("prev_target", onBlockPos);
            }
        }
    }
}
