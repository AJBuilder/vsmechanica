using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Mechanica.Core
{
    public interface ISolver
    {
        void Solve(ICollection<ISystem> system, float dt);
    }
}
