using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Vintagestory.API.MathTools;

namespace Mechanica.Interfaces
{
    public interface IBeltAttachable : IAcceptsMPAttachments
    {
        MPBeltSystem BeltSystem { get; }
        int PositionInSystem { get; }
        Vec3f PointOfAttachment { get; }
        float RadiusOfAttachment { get; }
        float Speed { get; }
        float CoefficientOfFriction { get; }
    }
}
