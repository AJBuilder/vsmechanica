using ProtoBuf;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mechanica.Packets
{
    [ProtoContract]
    public class DeleteSystem
    {
        [ProtoMember(1)]
        public long systemId;
    }
}
