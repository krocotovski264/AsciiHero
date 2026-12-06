using System.Collections.Generic;

namespace AsciiHero
{
    internal sealed class ArmorTestRound
    {
        readonly HashSet<string> occupants = new HashSet<string>();

        internal int Number { get; private set; }
        internal string First { get; private set; }

        internal string[] Occupants()
        {
            var ids = new string[occupants.Count];
            occupants.CopyTo(ids);
            return ids;
        }

        internal void Restore(int number, string first, string[] ids)
        {
            Number = number;
            First = first;
            occupants.Clear();
            if (ids != null) occupants.UnionWith(ids);
        }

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
