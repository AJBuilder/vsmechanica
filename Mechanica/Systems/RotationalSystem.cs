using HarmonyLib;
using Mechanica.Core;
using Mechanica.Devices;
using Mechanica.Core;
using Mechanica.Packets;
using ProtoBuf;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using System.Xml.Linq;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.API.Server;
using Vintagestory.GameContent.Mechanics;
using Vintagestory.Server;

namespace Mechanica.Systems
{
    public interface IRotationalState : ISystemState
    {
        public ref float Angle { get; }
        public ref float AngularVelocity { get; }
        public ref float AngularAcceleration { get; }
        public ref float AngularJerk { get; }
    }

    [ProtoContract]
    public class RotarySystemState : IRotationalState
    {
        [ProtoMember(1)]
        public float angle;
        [ProtoMember(2)]
        public float velocity;
        [ProtoMember(3)]
        public float acceleration;
        [ProtoMember(4)]
        public float jerk;
        public ref float Angle => ref angle;

        public ref float AngularVelocity => ref velocity;

        public ref float AngularAcceleration => ref acceleration;

        public ref float AngularJerk => ref jerk;

        [ProtoMember(5)]
        public long SystemId { get; set; }
    }

    [ProtoContract]
    public class RotationalSystem : BaseSystem<RotarySystemState>
    {

        [ProtoMember(1)]
        public Dictionary<Vec3i, int> inChunks = new Dictionary<Vec3i, int>();

        public Dictionary<BlockPos, IRotaryDevice> devices = new Dictionary<BlockPos, IRotaryDevice>();

        [ProtoMember(2)]
        public float MomentOfInertia { get; set; }

        [ProtoMember(3)]
        public float DragCoefficient { get; set; }

        [ProtoMember(4)]
        public float Impulse { get; set; } // The change in momentum

        [ProtoMember(5)]
        public float Moment { get; set; } // The torque
        public override ICoreClientAPI capi { get; set; }
        public override ICoreServerAPI sapi { get; set; }
        public override bool Stable { get; set; }

        public override void RefreshClient(IPlayer player)
        {
            foreach (IRotaryDevice dev in devices.Values)
            {
                if (dev is BlockEntityBehavior behavior)
                {
                    behavior.Blockentity.MarkDirty();
                }
            }
        }

        public RotarySystemState Solve(float dt, int steps, int substeps, Action<RotarySystemState> callback)
        {
            var step_size = dt / steps;
            var impulse = Impulse;
            var inertia = MomentOfInertia;
            var drag_coeff = DragCoefficient;
            var acceleration_due_to_moment = Moment / inertia;

            ref var angle = ref State.Angle;
            ref var velocity = ref State.AngularVelocity;
            ref var acceleration = ref State.AngularAcceleration;
            ref var jerk = ref State.AngularJerk;

            for (int i = 0; i < steps; i++)
            {
                var sub_step_size = step_size / (substeps+1);
                for (int j = 0; j < sub_step_size; j++)
                {
                    acceleration += (jerk + (impulse / inertia / sub_step_size) - (drag_coeff * velocity * velocity)) * sub_step_size;
                    velocity += (acceleration + acceleration_due_to_moment ) * sub_step_size;
                    angle += velocity * sub_step_size;
                }
                callback(State);
            }
            return State;
        }
    }

}
