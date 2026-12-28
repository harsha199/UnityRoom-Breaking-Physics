using System;
using System.Collections.Generic;
using System.Linq;

namespace RageRoom.EditorTools
{
    /// <summary>Which identical picture files the app should carry once. No Unity calls, so it is tested offline.</summary>
    public static class SharedTexturePlan
    {
        /// <summary>Maps every extra copy to the copy that is kept: one under _Project if there is one (rooms
        /// use those directly), else the first path. Files are only read when sizes match.</summary>
        public static Dictionary<string, string> Map(IEnumerable<string> paths, Func<string, long> size, Func<string, string> hash)
        {
            var map = new Dictionary<string, string>();
            foreach (var sameSize in paths.GroupBy(size).Where(g => g.Count() > 1))
            foreach (var same in sameSize.GroupBy(hash))
            {
                string[] copies = same.OrderBy(p => !p.StartsWith("Assets/_Project/", StringComparison.Ordinal)).ThenBy(p => p, StringComparer.Ordinal).ToArray();
                for (int i = 1; i < copies.Length; i++) map[copies[i]] = copies[0];
            }
            return map;
        }

        /// <summary>The import size the kept copy needs so that no item gets a smaller picture than before.</summary>
        public static int Largest(IEnumerable<int> sizes) => sizes.Max();
    }
}
