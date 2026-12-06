using System.Collections.Generic;

namespace AsciiHero
{
    internal sealed class ArmorTestRound
    {
        readonly HashSet<string> occupants = new HashSet<string>();

        internal int Number { get; private set; }
        internal string First { get; private set; }

        internal bool Enter(string id)
        {
            if (!occupants.Add(id)) return false;
            if (occupants.Count == 1) First = id;
            return true;
        }

        internal bool Leave(string id)
        {
            if (!occupants.Remove(id) || occupants.Count != 0) return false;
            Number++;
            First = null;
            return true;
        }
    }
}
