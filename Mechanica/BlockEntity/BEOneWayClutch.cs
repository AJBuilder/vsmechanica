using System;
using System.Collections.Generic;
using System.Linq;
using Vintagestory.API.Common;
using Vintagestory.API.Datastructures;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent.Mechanics;
using Mechanica.Interfaces;
using Mechanica.Utilities;
using System.Text;
using Vintagestory.API.Util;

namespace Mechanica.BlockEntity
{
    public class BEOneWayClutch : BEClutch
    {
        private long lastCheckTick = 0;
        private const int CHECK_INTERVAL = 5; // Check every 5 ticks
        MechanicalPowerMod mechanicalPowerMod;
        float rightSpeed = 0;
        float leftSpeed = 0;

        /// <summary>
        /// Player's desired engagement state - what the player wants
        /// </summary>
        public bool PlayerDesiredEngaged { get; private set; }

        /// <summary>
        /// Override the angle property to use PlayerDesiredEngaged for animation
        /// This ensures the visual animation reflects the player's intent, not the automatic state
        /// </summary>
        public override float AngleRad
        {
            get
            {
                // Use the same logic as parent, but base it on PlayerDesiredEngaged for animation
                return PlayerDesiredEngaged ? base.AngleRad : 0f;
            }
        }

        public override void Initialize(ICoreAPI api)
        {
            base.Initialize(api);

            mechanicalPowerMod = Api.ModLoader.GetModSystem<MechanicalPowerMod>();

            if (api.World.Side == EnumAppSide.Server)
            {
                RegisterGameTickListener(OnServerGameTick, 100); // Check every 100ms
            }
        }

        private void OnServerGameTick(float dt)
        {
            CheckOneWayTransmission();
        }

        private void CheckOneWayTransmission()
        {
            // Calculate transmission position (same as parent class)
            BlockPos transmissionPos = Pos.AddCopy(Facing);
            BEBehaviorMPTransmission transmission = Api.World.BlockAccessor.GetBlockEntity(transmissionPos)?.GetBehavior<BEBehaviorMPTransmission>();
            if (transmission == null) return;

            if (Engaged && PlayerDesiredEngaged)
            {
                // Currently engaged, check if we should disengage
                // Get the left and right sides of the transmission from the clutch's perspective
                var (leftSideNodes, rightSideNodes) = GetTransmissionSideNetworks(transmissionPos);

                if (leftSideNodes != null && rightSideNodes != null)
                {
                    // Calculate next step for both sides
                    float leftNextSpeed = CalculateNextStepSpeed(leftSideNodes);
                    float rightNextSpeed = CalculateNextStepSpeed(rightSideNodes);
                    rightSpeed = rightNextSpeed;
                    leftSpeed = rightNextSpeed;

                    // Check if driving side would fall behind driven side
                    // For now, assume left is driving and right is driven (can be configurable)
                    if (ShouldDisengage(leftNextSpeed, rightNextSpeed))
                    {
                        Engaged = false;
                        transmission.CheckEngaged(Api.World.BlockAccessor, true);
                        MarkDirty(true);
                    }
                }
            }
            else if (!Engaged && PlayerDesiredEngaged)
            {
                // Player wants it engaged but it's currently disengaged
                // Check if conditions now allow re-engagement
                if (CanEngage())
                {
                    Engaged = true;
                    transmission.CheckEngaged(Api.World.BlockAccessor, true);
                    MarkDirty(true);
                }
            }
        }

        private bool ShouldDisengage(float leftNextSpeed, float rightNextSpeed)
        {
            // For now, assume left is driving and right is driven
            // TODO: Make this configurable based on clutch orientation or user setting

            // Determine the intended driving direction based on current state
            bool isDrivingPositive = leftNextSpeed >= 0;

            // Check if the driving side (left) would fall behind the driven side (right)
            if (isDrivingPositive)
            {
                // For positive direction, disengage if driving speed would be less than driven speed
                return leftNextSpeed < rightNextSpeed;
            }
            else
            {
                // For negative direction, disengage if driving speed magnitude would be less than driven speed magnitude
                return Math.Abs(leftNextSpeed) < Math.Abs(rightNextSpeed);
            }
        }

        private MechanicalNetwork GetNetworkAtPosition(BlockPos pos)
        {
            IMechanicalPowerBlock block = Api.World.BlockAccessor.GetBlock(pos) as IMechanicalPowerBlock;
            return block?.GetNetwork(Api.World, pos);
        }

        /// <summary>
        /// Custom interaction logic for one-way clutch
        /// Player toggles their desired state, actual engagement depends on conditions
        /// </summary>
        public new bool OnInteract(IPlayer byPlayer)
        {
            // Calculate transmission position (same as parent class)
            BlockPos transmissionPos = Pos.AddCopy(Facing);
            BEBehaviorMPTransmission transmission = Api.World.BlockAccessor.GetBlockEntity(transmissionPos)?.GetBehavior<BEBehaviorMPTransmission>();

            // Don't allow interaction if transmission is already engaged by another clutch
            if (!PlayerDesiredEngaged && transmission != null && transmission.engaged) return true;

            // Toggle player's desired state
            PlayerDesiredEngaged = !PlayerDesiredEngaged;

            // Update actual engagement based on player desire and one-way logic
            UpdateEngagementState();

            // Play sound and mark dirty
            Api.World.PlaySoundAt(new AssetLocation("sounds/effect/woodswitch.ogg"), Pos, 0, byPlayer);
            MarkDirty(true);

            // Update transmission
            if (transmission != null)
            {
                transmission.CheckEngaged(Api.World.BlockAccessor, true);
            }

            return true;
        }

        /// <summary>
        /// Updates the actual Engaged state based on PlayerDesiredEngaged and one-way conditions
        /// </summary>
        private void UpdateEngagementState()
        {
            if (!PlayerDesiredEngaged)
            {
                // Player doesn't want it engaged, so disengage
                Engaged = false;
            }
            else
            {
                // Player wants it engaged, check if conditions allow it
                if (CanEngage())
                {
                    Engaged = true;
                }
                // If conditions don't allow engagement, keep Engaged = false
                // but PlayerDesiredEngaged = true (player still wants it engaged)
            }
        }

        /// <summary>
        /// Check if the clutch can engage based on one-way logic
        /// </summary>
        private bool CanEngage()
        {
            // Calculate transmission position
            BlockPos transmissionPos = Pos.AddCopy(Facing);

            // Get networks on both sides of the transmission
            var (leftSideNodes, rightSideNodes) = GetTransmissionSideNetworks(transmissionPos);

            if (leftSideNodes == null || rightSideNodes == null) return true; // Allow engagement if one side has no network

            // Get the networks from the first nodes
            var leftNetwork = (leftSideNodes[0] as BEBehaviorMPBase)?.Network;
            var rightNetwork = (rightSideNodes[0] as BEBehaviorMPBase)?.Network;

            if (leftNetwork == null || rightNetwork == null) return true;

            // Allow engagement if driving side speed >= driven side speed (same direction)
            // For now, assume left is driving and right is driven
            return Math.Abs(leftNetwork.Speed) >= Math.Abs(rightNetwork.Speed) ||
                   Math.Abs(rightNetwork.Speed) < 0.001f;
        }

        /// <summary>
        /// Get the networks on the left and right sides of the transmission from the clutch's perspective
        /// </summary>
        private (List<IMechanicalPowerNode> leftSide, List<IMechanicalPowerNode> rightSide) GetTransmissionSideNetworks(BlockPos transmissionPos)
        {
            // Calculate left and right directions based on clutch's facing direction
            BlockFacing leftFacing = GetLeftFacing(Facing);
            BlockFacing rightFacing = GetRightFacing(Facing);

            // Get networks on left and right sides of the transmission
            BlockPos leftPos = transmissionPos.AddCopy(leftFacing);
            BlockPos rightPos = transmissionPos.AddCopy(rightFacing);

            var leftSideNodes = DiscoverNetworkNodes(leftPos);
            var rightSideNodes = DiscoverNetworkNodes(rightPos);

            return (leftSideNodes, rightSideNodes);
        }

        /// <summary>
        /// Get the left facing direction relative to the given facing direction
        /// </summary>
        private BlockFacing GetLeftFacing(BlockFacing facing)
        {
            return BlockFacing.HORIZONTALS_ANGLEORDER[GameMath.Mod(facing.HorizontalAngleIndex - 1, 4)];
        }

        /// <summary>
        /// Get the right facing direction relative to the given facing direction
        /// </summary>
        private BlockFacing GetRightFacing(BlockFacing facing)
        {
            return BlockFacing.HORIZONTALS_ANGLEORDER[GameMath.Mod(facing.HorizontalAngleIndex + 1, 4)];
        }

        // Helper method to discover network nodes starting from a given position
        private List<IMechanicalPowerNode> DiscoverNetworkNodes(BlockPos startPos)
        {
            var nodes = new List<IMechanicalPowerNode>();
            var visited = new HashSet<BlockPos>();
            var toVisit = new Queue<BlockPos>();

            toVisit.Enqueue(startPos);

            while (toVisit.Count > 0)
            {
                BlockPos currentPos = toVisit.Dequeue();
                if (visited.Contains(currentPos)) continue;

                visited.Add(currentPos);

                IMechanicalPowerBlock block = Api.World.BlockAccessor.GetBlock(currentPos) as IMechanicalPowerBlock;
                if (block == null) continue;

                BEBehaviorMPBase behavior = Api.World.BlockAccessor.GetBlockEntity(currentPos)?.GetBehavior<BEBehaviorMPBase>();
                if (behavior == null) continue;

                nodes.Add(behavior);

                // Add connected neighbors to visit queue
                foreach (BlockFacing face in BlockFacing.ALLFACES)
                {
                    if (block.HasMechPowerConnectorAt(Api.World, currentPos, face))
                    {
                        BlockPos neighborPos = currentPos.AddCopy(face);
                        if (!visited.Contains(neighborPos))
                        {
                            toVisit.Enqueue(neighborPos);
                        }
                    }
                }
            }

            return nodes.Count > 0 ? nodes : null;
        }

        // Calculate the next speed for a list of nodes using the shared utility
        private float CalculateNextStepSpeed(List<IMechanicalPowerNode> nodes)
        {
            if (nodes == null || nodes.Count == 0) return 0f;

            // Get the network from the first node to get current speed
            var firstNode = nodes[0] as BEBehaviorMPBase;
            if (firstNode?.Network == null) return 0f;

            float currentSpeed = firstNode.Network.Speed;

            // Get the proper tick number from the MechanicalPowerMod
            long currentTick = mechanicalPowerMod.getTickNumber();

            // Calculate step size (same as used in the patch)
            float stepSize = 1f / MechanicaCoreModSystem.server_config.steps;

            // Use the shared utility function that matches the patch logic exactly
            var (speed, _, _, _) = NetworkCalculationUtils.CalculateNetworkSpeed(nodes, currentSpeed, currentTick, stepSize);
            return speed;
        }

        /// <summary>
        /// Handle neighbor changes (called by block)
        /// </summary>
        public new void onNeighbourChange(BlockPos neibpos)
        {
            BlockPos transmissionPos = Pos.AddCopy(Facing);
            if (PlayerDesiredEngaged && neibpos.Equals(transmissionPos))
            {
                // Transmission was removed while we wanted to be engaged
                // Keep PlayerDesiredEngaged true but set Engaged false
                Engaged = false;
            }
        }

        public override void FromTreeAttributes(ITreeAttribute tree, IWorldAccessor worldAccessForResolve)
        {
            base.FromTreeAttributes(tree, worldAccessForResolve);
            PlayerDesiredEngaged = tree.GetBool("playerDesiredEngaged");
        }

        public override void ToTreeAttributes(ITreeAttribute tree)
        {
            base.ToTreeAttributes(tree);
            tree.SetBool("playerDesiredEngaged", PlayerDesiredEngaged);
        }

        public override void GetBlockInfo(IPlayer forPlayer, StringBuilder sb)
        {
            base.GetBlockInfo(forPlayer, sb);
            sb.AppendLine($"Right: {rightSpeed} Left: {leftSpeed}");

            // Show both player intent and actual state
            if (PlayerDesiredEngaged != Engaged)
            {
                sb.AppendLine(string.Format("Player: {0}, Actual: {1}",
                    PlayerDesiredEngaged ? "Engaged" : "Disengaged",
                    Engaged ? "Engaged" : "Disengaged"));
            }
        }
    }
}
