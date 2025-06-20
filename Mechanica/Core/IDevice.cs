using ProtoBuf;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Vintagestory.GameContent;
using Vintagestory.ServerMods;

namespace Mechanica.Core
{


    /// <summary>
    /// A Device must receive interactions from other Devices, Systems, and Managers.
    /// 
    /// For a Device to interact, a Device must provide an interface to:
    /// - See what Systems it belongs to.
    /// 
    /// For a System to interact, a Device must provide an interface to:
    /// - Get inputs
    /// 
    /// For a Manager to interact, a Device must provide an interface to:
    /// - Get the Device's domain.
    /// - Get the Device's unique identifier (for it's domain)
    /// </summary>
    /// <typeparam name="TState"></typeparam>
    /// <typeparam name="TInputs"></typeparam>
    public interface IDevice : IDisposable
    {

        /// <summary>
        /// Devices are responsible for having a unique identifier.
        /// They must find some way to uniquely identify themselves so that the client and server can synchronize.
        /// They can do this by using some unique property of themselve in their "Domain".
        /// For example, devices that are Blocks can define themselves in the "block" domain and cant derive their
        /// Id from their position, since two blocks can't have the same position. However, since BlockEntities can also
        /// have the same position, BlockEntities should use the "block_entity" domain.
        /// It doesn't matter the name of the domain, as long as the Device can gaurentee that another device won't
        /// </summary>
        long Id { get; }

        /// <summary>
        /// Systems and other devices need to be able to connect a device to a system.
        /// </summary>
        /// <param name="system"></param>
        void TryConnect(ISystem system);

        /// <summary>
        /// Devices need to know when they have been connected to a system.
        /// Called when a this device is connected to a system.
        /// </summary>
        /// <returns></returns>
        public void OnSystemConnection(ISystem system);

        /// <summary>
        /// </summary>
        /// <returns></returns>
        public void OnSystemDisconnected(ISystem system, bool deleted);

        public T GetInputs<T>(ISystem system);


    }
}
