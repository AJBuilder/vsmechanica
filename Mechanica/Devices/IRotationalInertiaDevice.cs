using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mechanica.Devices
{
    /// <summary>
    /// A thing that has inertia.
    /// </summary>
    public interface IRotationalInertiaDevice : IRotaryDevice
    {
        public float MomentOfInertia { get; set; }
    }
}
