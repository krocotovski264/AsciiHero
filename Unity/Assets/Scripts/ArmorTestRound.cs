using System.Collections.Generic;

namespace AsciiHero
{
    internal sealed class ArmorTestRound
    {
        internal enum Stage { Waiting, Reduced, Collected }

        readonly HashSet<string> occupants = new HashSet<string>();

        internal int Number { get; private set; }
        internal string First { get; private set; }
        internal Stage Current { get; private set; }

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
            Current = Stage.Waiting;
            return true;
        }

        internal bool Advance(string id, int number, Stage next)
        {
            if (number != Number || id != First || !occupants.Contains(id)) return false;
            if (next != Stage.Reduced && next != Stage.Collected) return false;
            if ((int)next != (int)Current + 1) return false;
            Current = next;
            return true;
        }
    }
}
