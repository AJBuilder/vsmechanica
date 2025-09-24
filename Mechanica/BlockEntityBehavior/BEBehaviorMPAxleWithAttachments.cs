using Mechanica.Interfaces;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent.Mechanics;

namespace Mechanica.Content
{
    public class BEBehaviorMPAxleWithAttachments : BEBehaviorMPAxle, IBeltAttachable
    {
        long? sysToJoin = null;
        public MPBeltSystem belt;
        public IEnumerable<IMPAttachment> Attachments
        {
            get
            {
                return new MPBeltSystem[] { belt };
            }
        }

        public Vec3f PointOfAttachment => Position.ToVec3f();

        public float RadiusOfAttachment => 0.5f;

        public float Speed => Network.Speed * GearedRatio * (isRotationReversed() ? -1f : 1f);

        public MPBeltSystem BeltSystem => belt;

        public int PositionInSystem
        {
            get
            {
                if (belt != null)
                {
                    return belt.GetPositionInSystem(this);
                }
                else
                {
                    return -1;
                }

            }
        }

        public float CoefficientOfFriction => 1f;

        public BEBehaviorMPAxleWithAttachments(Vintagestory.API.Common.BlockEntity blockentity) : base(blockentity)
        {
            belt = null;
        }

        public override void Initialize(ICoreAPI api, JsonObject properties)
        {
            base.Initialize(api, properties);
            if (sysToJoin.HasValue)
            {
                var manager = api.ModLoader.GetModSystem<BeltsModSystem>();
                Attach(manager.GetOrCreateSystem(sysToJoin.Value));
            }
        }

        public bool TryAttach(IMPAttachment attachment)
        {
            if (belt == null && attachment is MPBeltSystem)
            {
                Attach(attachment);
                return true;
            }
            return false;
        }

        public bool TryDetach(IMPAttachment attachment)
        {
            Detach(attachment);
            return true;
        }

        public override void ToTreeAttributes(ITreeAttribute tree)
        {
            base.ToTreeAttributes(tree);
            if (belt != null)
            {
                tree.SetLong("beltSystem", belt.Id);
                tree.SetInt("positionInBeltSystem", belt.GetPositionInSystem(this));
            }
        }

        public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldAccessForResolve)
        {
            base.FromTreeAttributes(tree, worldAccessForResolve);
            var sys = tree.TryGetLong("beltSystem");
            if (sys.HasValue && sys.Value != belt?.Id)
            {
                if (Api == null) return;
                var manager = Api.ModLoader.GetModSystem<BeltsModSystem>();
                Attach(manager.GetOrCreateSystem(sys.Value));
                var pos = tree.TryGetInt("positionInBeltSystem");
                if (pos.HasValue)
                {
                    belt.SetPositionInSystem(this, pos.Value);
                }
            }
        }

        public override void OnBlockRemoved()
        {
            base.OnBlockRemoved();
            if (belt != null)
            {
                Detach(belt);
            }
        }

        public void Attach(IMPAttachment attachment)
        {
            if(belt != null) Detach(belt);
            belt = attachment as MPBeltSystem;
            belt.OnAttach(this);
            Blockentity.MarkDirty();
        }

        public void Detach(IMPAttachment attachment)
        {
            if (belt == attachment)
            {
                var tempBelt = belt;
                belt = null;
                tempBelt.OnDettach(this);
                Blockentity.MarkDirty();
            }
        }

        public override float GetTorque(long tick, float speed, out float resistance)
        {
            resistance = 0f;
            var torque = belt?.CalculateTorque(tick, this) ?? 0f;
            return torque * (isRotationReversed() ? -1f : 1f);
        }
    }
}
