using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mechanica.Devices
{
    /// <summary>
    /// A thing that has torque.
    /// </summary>
    public interface ITorqueDevice : IRotaryDevice
    {
        public float Torque {  get; set; }
    }
}
