using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mechanica.Devices
{
    /// <summary>
    /// A thing that has drag.
    /// </summary>
    public interface IRotationalDragDevice : IRotaryDevice
    {
        public float RotationalDragCoefficient { get; set; }
    }
}
