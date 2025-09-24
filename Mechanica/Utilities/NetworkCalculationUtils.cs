using System;
using System.Collections.Generic;
using Vintagestory.API.Common;
using Vintagestory.GameContent.Mechanics;
using Mechanica.Interfaces;

namespace Mechanica.Utilities
{
    public static class NetworkCalculationUtils
    {
        /// <summary>
        /// Calculate a single network step.
        /// </summary>
        /// <param name="nodes">Collection of nodes in the network</param>
        /// <param name="currentSpeed">Current network speed</param>
        /// <param name="tick">Current tick number</param>
        /// <param name="stepSize">Time step size (1/steps from config)</param>
        /// <returns>Tuple of (speed, totalTorque, totalResistance, totalInertia) after one step</returns>
        public static (float speed, float totalTorque, float totalResistance, float totalInertia) CalculateNetworkSpeed(IEnumerable<IMechanicalPowerNode> nodes, float currentSpeed, long tick, float stepSize)
        {
            if (nodes == null) return (currentSpeed, 0f, 0f, 0f);

            // Calculate totals for this network 
            float totalTorque = 0f;
            float totalResistance = 0f;
            float totalInertia = 0f;

            foreach (IMechanicalPowerNode powerNode in nodes)
            {
                float r = powerNode.GearedRatio;
                float torque = powerNode.GetTorque(tick, currentSpeed * r, out float resistance);
                totalTorque += r * torque;
                totalResistance += r * resistance;

                powerNode.GetExtras(out float inertia);
                totalInertia += r * inertia;
            }

            if (totalInertia == 0f) return (currentSpeed, totalTorque, totalResistance, totalInertia);

            float speed = currentSpeed;

            // Apply torque acceleration
            var nextStep = totalTorque / totalInertia * stepSize * MechanicaCoreModSystem.server_config.magicPowerCoefficient;
            speed += nextStep;

            // Apply resistance deceleration
            var stepDueToResistance = totalResistance / totalInertia * stepSize;
            stepDueToResistance = Math.Min(Math.Abs(speed), stepDueToResistance) * (speed > 0 ? -1f : 1f);
            speed += stepDueToResistance;

            return (speed, totalTorque, totalResistance, totalInertia);
        }
    }
}