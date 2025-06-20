using Mechanica.Core;
using ProtoBuf;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mechanica.Packets
{
    [ProtoContract(ImplicitFields = ImplicitFields.AllPublic)]
    public class SystemsData<T> where T : ISystem
    {
        public Dictionary<long, T> systemsById = new Dictionary<long, T>();
        public long nextSystemId = 1;
        public long tickNumber = 0;

        public void AddNewSystem(T system)
        {
            systemsById[nextSystemId] = system;
            nextSystemId++;
        }

        public void UpdateState(ISystemState state)
        {
            var system = systemsById[state.SystemId];
            system.State = state;
        }
    }
}
