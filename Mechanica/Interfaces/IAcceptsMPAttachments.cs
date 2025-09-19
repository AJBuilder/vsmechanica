using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Mail;
using System.Text;
using System.Threading.Tasks;
using Vintagestory.API.Common;
using Vintagestory.API.MathTools;
using Vintagestory.GameContent.Mechanics;

namespace Mechanica.Interfaces
{
    public interface IAcceptsMPAttachments
    {
        IEnumerable<IMPAttachment> Attachments { get; }
        bool TryAttach(IMPAttachment attachment);
        bool TryDetach(IMPAttachment attachment);
        void Attach(IMPAttachment attachment);
        void Detach(IMPAttachment attachment);
    }
}
