using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent.Mechanics;

namespace Mechanica.Interfaces
{
    /// <summary>
    /// Aguments the behavior of BEBehaviorAxleWithAttachment
    /// All methods of IMechanicalPowerDevice will be called after the Axle's.
    /// </summary>
    public interface IMPAttachment
    {
        /// <summary>
        /// Called by the entity accepting the attachment when attached.
        /// </summary>
        /// <param name="device"></param>
        void OnAttach(IAcceptsMPAttachments device);
        /// <summary>
        /// Called by the entity with the attachment when detached.
        /// </summary>
        /// <param name="device"></param>
        void OnDettach(IAcceptsMPAttachments device);

    }
}
