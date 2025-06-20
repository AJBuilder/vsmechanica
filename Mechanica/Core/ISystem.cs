using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Server;

namespace Mechanica.Core
{
    /// <summary>
    /// A System must receive interactions from Devices, Solvers, and Managers.
    /// 
    /// For a Device to interact, a System must provide an interface to:
    /// - Connect to the System.
    /// - Get state.
    /// 
    /// For a Solver to interact, a System must provide an interface to:
    /// - Get state.
    /// 
    /// For a Manager to interact, a System must provide an interface to:
    /// - Check if solved/unsolved.
    /// </summary>
    /// <typeparam name="TState"></typeparam>
    /// <typeparam name="TInputs"></typeparam>
    public interface ISystem : IDisposable
    {
        long Id { get; }
        /// <summary>
        /// Managers need to know if this system is solved or not.
        /// </summary>
        bool Solved { get; }

        IDictionary<Type, object> States { get; set; }
        string Solver { get; set; }

        /// <summary>
        /// Devices need to know the state of the system
        /// </summary>
        T GetState<T>();

        /// <summary>
        /// Devices need to be able to connect themselves to a system.
        /// </summary>
        /// <param name="device"></param>
        /// <returns></returns>
        bool TryConnect<T>(T device) where T : IDevice;

        /// <summary>
        /// Devices need to be able to indicate when they have changed in a way that makes the system unsolved.
        /// </summary>
        void SetUnsolved();

        void OnDeviceDisconnected(IDevice device, bool removed);

    }

}
