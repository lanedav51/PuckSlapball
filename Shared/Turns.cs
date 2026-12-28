using System.Collections.Generic;
using System.Linq;

namespace Slapball
{
    /// <summary>
    /// People taking turns. The first in line is up; once they've had their go they're at the back. Somebody new joins the
    /// back too, and somebody leaving changes nobody else's place.
    /// </summary>
    public sealed class Turns
    {
        private readonly List<ulong> line = new List<ulong>();
        public IReadOnlyList<ulong> Line => line;

        /// <summary>Who's here now: anyone gone is dropped, and anyone new goes to the back in the order given.</summary>
        public void Sync(IEnumerable<ulong> here)
        {
            var now = here.ToList();
            line.RemoveAll(id => !now.Contains(id));
            foreach (ulong id in now) if (!line.Contains(id)) line.Add(id);
        }

        /// <summary>They've had their go. Somebody who isn't in the line changes nothing.</summary>
        public void Done(ulong id) { if (line.Remove(id)) line.Add(id); }

        public void Clear() => line.Clear();
    }
}
