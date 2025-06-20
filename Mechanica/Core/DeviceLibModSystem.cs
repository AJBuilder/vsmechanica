using HarmonyLib;
using Mechanica.Packets;
using Mechanica.Systems;
using ProtoBuf;
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Vintagestory.API.Client;
using Vintagestory.API.Common;
using Vintagestory.API.Server;
using Vintagestory.GameContent;

namespace Mechanica.Core
{
    [ProtoContract]
    public class SerializableSystemState
    {
        public SerializableSystemState(object state)
        {
            stateName = state.GetType().AssemblyQualifiedName;
            using var ms = new MemoryStream();
            Serializer.NonGeneric.Serialize(ms, state);
            stateBytes = ms.ToArray();
        }

        [ProtoMember(1)]
        public string stateName;

        [ProtoMember(2)]
        public byte[] stateBytes;

        public object Deserialize()
        {
            var type = Type.GetType(stateName);
            if (type == null)
                throw new InvalidOperationException($"Unable to resolve type: {stateName}");

            using var ms = new MemoryStream(stateBytes);
            return Serializer.NonGeneric.Deserialize(type, ms);
        }
    }

    [ProtoContract]
    public class UpdateSystemMessage
    {
        public UpdateSystemMessage(ISystem system, IDictionary<long, List<long>> connections)
        {
            systemId = system.Id;
            states = system.States.Select(state => new SerializableSystemState(state)).ToArray();
            deviceIds = connections[systemId].ToArray(); 
        }
        [ProtoMember(1)]
        public long systemId;

        [ProtoMember(2)]
        public SerializableSystemState[] states;

        [ProtoMember(3)]
        public long[] deviceIds;
    }

    [ProtoContract]
    public class UpdateDeviceMessage
    {
        public UpdateDeviceMessage(IDevice device, IDictionary<long, List<long>> connections)
        {
            deviceId = device.Id;
            systemIds = connections[deviceId].ToArray();
        }
        [ProtoMember(1)]
        public long deviceId;

        [ProtoMember(2)]
        public long[] systemIds;
    }

    [ProtoContract]
    public class DeleteSystemMessage
    {
        [ProtoMember(1)]
        public long systemId;
    }

    [ProtoContract]
    public class DeleteDeviceMessage
    {
        [ProtoMember(1)]
        public long deviceId;
    }


    public class DeviceLibModSystem : ModSystem
    {
        /// Indexes
        protected Dictionary<long, ISystem> systems;
        protected Dictionary<long, IDevice> devices;

        /// <summary>
        /// The devices connected to a system
        /// </summary>
        protected Dictionary<long, HashSet<long>> connectedDevices;

        /// <summary>
        /// The systems connected to a device
        /// </summary>
        protected Dictionary<long, HashSet<long>> connectedSystems;

        protected long nextSystemId;
        protected long nextDeviceId;
        protected ICoreServerAPI serverAPI;
        protected ICoreClientAPI clientAPI;
        protected IClientNetworkChannel clientChannel;
        protected IServerNetworkChannel serverChannel;
        protected long tickNumber;

        protected Dictionary<string, ISolver> solvers;

        public virtual void Initialize(ICoreAPI api)
        {
            if (api.Side == EnumAppSide.Server)
            {
                serverAPI = (ICoreServerAPI)api;
                serverChannel =
                    ((ICoreServerAPI)api).Network.RegisterChannel(nameof(ISystem))
                    .RegisterMessageType(typeof(UpdateSystemMessage))
                    .RegisterMessageType(typeof(UpdateDeviceMessage))
                ;
            }
            if (api.Side == EnumAppSide.Client)
            {
                clientAPI = (ICoreClientAPI)api;
                clientChannel =
                    ((ICoreClientAPI)api).Network.RegisterChannel(nameof(ISystem))
                    .RegisterMessageType(typeof(UpdateSystemMessage))
                    .RegisterMessageType(typeof(UpdateDeviceMessage))
                    .SetMessageHandler<UpdateSystemMessage>(msg =>
                    {
                        UpdateSystem(msg.systemId,
                            msg.states.Select(s => s.Deserialize()).ToArray(),
                            msg.deviceIds);
                    })
                    .SetMessageHandler<UpdateDeviceMessage>(msg =>
                    {
                        UpdateDevice(msg.deviceId, msg.systemIds);
                    });
            }
        }
        protected void UpdateSystem(long systemId, object[] states, long[] deviceIds)
        {
            // Update systems list
            if (!systems.TryGetValue(systemId, out var system))
            {
                clientAPI?.Logger.Warning("[DeviceLib] Tried to update a system that doesn't exist?");
            }
            foreach(var state in states)
            {
                system.States[states.GetType()] = states;
            }

            // Update connections to devices
            if (!connectedDevices.TryGetValue(systemId, out var deviceSet))
            {
                deviceSet = new HashSet<long>(deviceIds);
                connectedDevices[systemId] = deviceSet;
            }
            else
            {
                deviceSet.IntersectWith(deviceIds); // Remove old ones
                deviceSet.UnionWith(deviceIds);     // Add new ones
            }

            // Update device connections to this system
            foreach (var deviceId in deviceSet)
            {
                if (!connectedSystems.ContainsKey(deviceId))
                {
                    connectedSystems[deviceId] = new HashSet<long>();
                }
                connectedSystems[deviceId].Add(systemId);
            }
        }
        protected void UpdateDevice(long deviceId, long[] systemIds)
        {
            // Update systems list
            if (!devices.TryGetValue(deviceId, out var device))
            {
                clientAPI?.Logger.Warning("[DeviceLib] Tried to update a device that doesn't exist?");
            }

            // Update connections to systems
            if (!connectedSystems.TryGetValue(deviceId, out var systemSet))
            {
                systemSet= new HashSet<long>(systemIds);
                connectedSystems[deviceId] = systemSet;
            }
            else
            {
                systemSet.IntersectWith(systemIds); // Remove old ones
                systemSet.UnionWith(systemIds);     // Add new ones
            }

            // Update system connections to this device
            foreach (var systemId in systemSet)
            {
                if (!connectedDevices.ContainsKey(systemId))
                {
                    connectedDevices[systemId] = new HashSet<long>();
                }
                connectedDevices[systemId].Add(systemId);
            }
        }
        public virtual ISystem CreateSystem<T>(ISolver solver = null) where T : ISystem, new()
        {
            var system = new T();
            if (solver != null)
            {
                system.Solver = solver;
            }
            RegisterSystem(system);
            return system;
        }
        public virtual IDevice CreateDevice<T>() where T : IDevice, new()
        {
            var device = new T();
            RegisterDevice(device);
            return device;
        }
        public virtual void RegisterSystem(ISystem system)
        {
            var id = nextSystemId;
            while (systems.ContainsKey(id))
            {
                id++;
            }
            nextSystemId = id + 1;
            systems[id] = system;
        }
        public virtual void RegisterDevice(IDevice device)
        {
            var id = nextDeviceId;
            while (devices.ContainsKey(id))
            {
                id++;
            }
            nextDeviceId = id + 1;
            devices[id] = device;
        }
        public virtual void RegisterSolver(ISolver solver, "name")
        {
            solvers[] = solver;
        }
        protected virtual void RemoveSystem(long systemId)
        {
            if (systems.TryGetValue(systemId, out var system)) {
                systems.Remove(systemId);

                foreach (var id in connectedDevices[systemId])
                {
                    connectedSystems[id].Remove(systemId);
                    devices[id].OnSystemDisconnected(system, true);
                }
                connectedDevices.Remove(systemId);
            }
        }
        protected virtual void RemoveDevice(long deviceId)
        {
            if (devices.TryGetValue(deviceId, out var device))
            {
                devices.Remove(deviceId);

                foreach (var id in connectedSystems[deviceId])
                {
                    connectedDevices[id].Remove(deviceId);
                    systems[id].OnDeviceDisconnected(device, true);
                }
                connectedSystems.Remove(deviceId);
            }
        }
        protected virtual void OnServerGameTick(float dt)
        {
            tickNumber++;

            var unsolved = new Dictionary<Type, List<ISystem>>(systems.Count);
            foreach (ISystem system in systems.Values)
            {
                if (!system.Solved)
                {
                    if (!unsolved.TryGetValue(system, out var list))
                    {
                        list = new List<ISystem>();
                        unsolved[system.Solver] = list;
                    }
                    list.Add(system);
                }
            }
            
            foreach (var kvp in unsolved)
            {
                kvp.Key.Solve(kvp.Value, dt);
            }
        }


        public ICollection<IDevice> GetConnectedDevices(long systemId)
        {
            return connectedDevices[systemId].Select(deviceId => devices[deviceId]).ToArray();
        }

        public ICollection<ISystem> GetConnectedSystems(long deviceId)
        {
            return connectedSystems[deviceId].Select(systemId => systems[systemId]).ToArray();
        }
    }
}
