using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace ArtCore.Archive.Core
{
    /// <summary>The colours of the window, 0xRRGGBB by name.</summary>
    public sealed class ThemeDef
    {
        public string Id = "";
        public bool Dark;
        readonly Dictionary<string, int> _c = new Dictionary<string, int>();
        public int this[string key] => _c[key];

        public static readonly string[] Keys = { "accent", "accentText", "window", "chrome", "panel", "editor", "field", "text", "muted", "border", "hover", "selected", "track", "good", "error" };

        static ThemeDef Of(string id, bool dark, params string[] colors)
        {
            var t = new ThemeDef { Id = id, Dark = dark };
            for (int i = 0; i < Keys.Length; i++) t._c[Keys[i]] = int.Parse(colors[i], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
            return t;
        }

        public static readonly ThemeDef Light = Of("light", false, "d9252f", "ffffff", "ffffff", "f7f8fa", "ffffff", "ffffff", "ffffff", "1f2933", "616b7a", "e3e6eb", "eef0f3", "fde8ea", "e3e6eb", "15885a", "c4161f");
        public static readonly ThemeDef DarkOne = Of("dark", true, "e5414b", "ffffff", "1b1d23", "17191e", "20232a", "1b1d23", "17191e", "e4e7ec", "98a1af", "2e323b", "2a2e36", "3a2226", "343944", "3fbf85", "ff7a80");

        /// <summary>"system" follows Windows.</summary>
        public static ThemeDef Pick(string id, bool systemDark) => id == "dark" || id == "system" && systemDark ? DarkOne : Light;
    }
}
