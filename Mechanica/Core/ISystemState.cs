using ProtoBuf;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mechanica.Core
{
    public interface ISystemState<T> where T : ISystemState<T>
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
