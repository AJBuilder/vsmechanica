using ProtoBuf;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mechanica.Core
{
    public interface ISystemInput<T> where T : ISystemInput<T>
    {
        byte[] Serialize()
        {
            using var ms = new MemoryStream();
            Serializer.Serialize(ms, (T)this);
            return ms.ToArray();
        }

        static abstract T Deserialize(byte[] bytes);
    }
}
