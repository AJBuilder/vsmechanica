using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;

namespace Mechanica.Core
{
    /// <summary>
    /// A Network must receive interactions from Systems and Devices.
    /// 
    /// For a System to interact, a Manager must provide an interface to:
    /// - Add itself to be tracked by the Manager.
    /// - Remove itself to no longer be tracked by the Manager.
    /// 
    /// For a Device to interact, a Manager must provide an interface to:
    /// - Add itself to be tracked by the Manager.
    /// - Remove itself to no longer be tracked by the Manager.
    /// </summary>
    /// <typeparam name="TState"></typeparam>
    /// <typeparam name="TInputs"></typeparam>
    public interface IManager
    {
        /// <summary>
        /// Add a System to be tracked by this Manager.
        /// </summary>
        /// <param name="system"></param>
        void RegisterSystem(ISystem system);

        /// <summary>
        /// Remove a System from being tracked by this Manager.
        /// </summary>
        /// <param name="system"></param>
        void UnregisterSystem(ISystem system);

        /// <summary>
        /// Register a Device to be tracked by this Manager.
        /// </summary>
        /// <param name="device"></param>
        void RegisterDevice(IDevice device);

        /// <summary>
        /// Remove a Device from being tracked by this Manager.
        /// </summary>
        /// <param name="device"></param>
        void UnregisterDevice(IDevice device);

        ref readonly ICollection<IDevice> GetConnectedDevices(ISystem system);
        ref readonly ICollection<ISystem> GetConnectedSystems(IDevice system);

        
        public virtual void Initialize(ICoreAPI api)
        {
            if (api.Side == EnumAppSide.Server)
            {
                serverAPI = (ICoreServerAPI)api;
                serverChannel =
                    ((ICoreServerAPI)api).Network.RegisterChannel(nameof(ISystem))
                    .RegisterMessageType(typeof(UpdateSystemMessage))
                    .RegisterMessageType(typeof(UpdateDeviceMessage))
                    .RegisterMessageType(typeof(DeleteSystemMessage))
                    .RegisterMessageType(typeof(DeleteDeviceMessage))
                    .RegisterMessageType(typeof(ClientSystemRefreshRequest))
                    .SetMessageHandler<ClientSystemRefreshRequest>(OnClientRefreshRequestPacket);
                ;
            }
            if (api.Side == EnumAppSide.Client)
            {
                clientAPI = (ICoreClientAPI)api;
                clientChannel =
                    ((ICoreClientAPI)api).Network.RegisterChannel(nameof(ISystem))
                    .RegisterMessageType(typeof(UpdateSystemMessage))
                    .RegisterMessageType(typeof(DeleteSystemMessage))
                    .RegisterMessageType(typeof(ClientSystemRefreshRequest))
                    .SetMessageHandler<DeleteSystemMessage>(OnDeleteMessage)
                    .SetMessageHandler<UpdateSystemMessage> (ClientStateUpdateHandler);

            }
        }

        private void OnClientRefreshRequestPacket(IServerPlayer fromPlayer, ClientSystemRefreshRequest packet)
        {
            throw new NotImplementedException();
        }

        private void ClientStateUpdateHandler(UpdateSystemMessage packet)
        {
            throw new NotImplementedException();
        }

        public virtual void OnDeleteMessage(DeleteSystemMessage system)
        {
            DeleteSystemMessage(system.systemId);
        }

    }
}
