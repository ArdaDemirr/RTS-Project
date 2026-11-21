using System;
using System.Collections.Generic;
using System.IO;

namespace Emberfront.Network.Sync
{
    /// <summary>
    /// Pure (Fusion-free, testable) part of <see cref="ResourceNodeSync"/>: the wire format of a node batch
    /// (count, then "scene id, amount" pairs) and the host's record of every node that differs from its start amount.
    /// The same format carries the 4 Hz deltas and the full snapshot a late joiner gets.
    /// </summary>
    public static class ResourceNodeSnapshot
    {
        /// <summary>Host: remembers the node's latest amount; forgets it when it is back at its start amount. Id 0 is ignored.</summary>
        public static void Record(IDictionary<int, int> changed, int id, int amount, int initialAmount)
        {
            if (changed == null || id == 0) return;
            if (amount == initialAmount) changed.Remove(id);
            else changed[id] = amount;
        }

        public static byte[] Encode(ICollection<KeyValuePair<int, int>> entries)
        {
            using var ms = new MemoryStream();
            using (var w = new BinaryWriter(ms))
            {
                int count = entries?.Count ?? 0;
                w.Write(count);
                if (entries != null)
                    foreach (var e in entries) { w.Write(e.Key); w.Write(e.Value); }
            }
            return ms.ToArray();
        }

        /// <summary>False (and an empty list) for data that is truncated or malformed.</summary>
        public static bool TryDecode(byte[] data, List<KeyValuePair<int, int>> into)
        {
            into.Clear();
            if (data == null || data.Length < 4) return false;
            int count = BitConverter.ToInt32(data, 0);
            if (count < 0 || data.Length != 4 + count * 8L) return false;
            for (int i = 0; i < count; i++)
            {
                int at = 4 + i * 8;
                into.Add(new KeyValuePair<int, int>(BitConverter.ToInt32(data, at), BitConverter.ToInt32(data, at + 4)));
            }
            return true;
        }
    }
}
