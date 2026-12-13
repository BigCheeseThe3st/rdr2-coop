using System;
using System.Collections.Generic;

namespace RDR2Coop.Net
{
    // One cursor per tab. Rows can disappear, change labels or arrive later after a search.
    sealed class MenuCursor
    {
        Room _row;
        public int Index { get; private set; }
        public int First { get; private set; }

        bool Matches(Room r)
        {
            if (r.Extra >= 0 || _row.Extra >= 0) return r.Extra == _row.Extra;
            return r.Name == _row.Name && r.Address == _row.Address && r.Port == _row.Port && r.Lan == _row.Lan;
        }

        public Room Select(List<Room> rows, int visible, int step = 0)
        {
            if (rows.Count == 0) return null;   // keep the position during a lookup
            if (_row != null && (Index >= rows.Count || !Matches(rows[Index])))
            {
                int found = rows.FindIndex(Matches);
                Index = found >= 0 ? found : Math.Min(Index, rows.Count - 1);
            }
            Index = MenuValue.Cycle(Index, step, rows.Count);
            First = Math.Max(0, Math.Min(First, rows.Count - visible));
            First = Math.Max(Index - visible + 1, Math.Min(First, Index));
            _row = rows[Index];
            return _row;
        }
    }

    static class MenuValue
    {
        public static string Fit(string text, int limit) =>
            text == null || text.Length <= limit ? text : text.Substring(0, limit - 3) + "...";

        public static int Cycle(int index, int step, int count) => (index + step + count) % count;

        // The picker starts with the base outfit, then optional removal, then pieces 1..count.
        public static int PieceIndex(int value, bool removable, int count) =>
            value < 0 || value > count ? 0 : value + (removable ? 1 : 0);

        public static string PieceValue(int index, bool removable) =>
            index == 0 ? "" : (index - (removable ? 1 : 0)).ToString();

        public static int Adjust(int value, int step, int min, int max) => Math.Max(min, Math.Min(max, value + step));
    }
}
