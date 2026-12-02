using System.Collections.Generic;
using Verse;

namespace BetterPawnControlForked
{
    public class Link
    {
        internal int zone = 0;
        internal int mapId = 0;

        /// <summary>
        /// False for links saved before default-preset inheritance existed: every setting stays an
        /// override until the player resets the preset to follow the default.
        /// </summary>
        internal bool tracksDefault = false;

        /// <summary>Setting keys that follow the default preset (only used in non-default presets).</summary>
        internal List<string> inheritedFromDefault;

        public Link() { }

        public Link(
            int zone, int mapId)
        {
            this.zone = zone;
            this.mapId = mapId;
        }

        internal virtual Pawn LinkedPawn => null;

        /// <summary>Comparable values of the settings that can follow the default preset, or null if unsupported.</summary>
        internal virtual Dictionary<string, object> InheritableValues() => null;

        /// <summary>Copies one setting, named by an <see cref="InheritableValues"/> key, from the default preset's link.</summary>
        internal virtual void CopyInheritableValue(Link source, string key) { }

        protected void CopyInheritanceFrom(Link source)
        {
            tracksDefault = source.tracksDefault;
            inheritedFromDefault = source.inheritedFromDefault != null ? new List<string>(source.inheritedFromDefault) : null;
        }

        protected void ExposeInheritance()
        {
            Scribe_Values.Look(ref tracksDefault, "tracksDefault", false);
            Scribe_Collections.Look(ref inheritedFromDefault, "inheritedFromDefault", LookMode.Value);
        }

        public override string ToString()
        {
            return
                "Policy:" + zone +
                "  MapID: " + mapId;
        }
    }
}
