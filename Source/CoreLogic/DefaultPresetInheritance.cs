using System.Collections.Generic;
using System.Linq;

namespace BetterPawnControlForked.CoreLogic
{
    /// <summary>
    /// Decides which of a pawn's settings in a non-default preset follow the default preset.
    /// A setting follows the default while its value matches the default preset's value for the
    /// same pawn; changing it in the preset makes it an override until it matches again.
    /// </summary>
    internal static class DefaultPresetInheritance
    {
        internal const int DefaultPresetId = 0;

        internal static List<string> InheritedKeys(
            IDictionary<string, object> presetValues,
            IDictionary<string, object> defaultValues)
        {
            var inherited = new List<string>();
            if (presetValues == null || defaultValues == null)
            {
                return inherited;
            }

            foreach (var pair in presetValues)
            {
                if (defaultValues.TryGetValue(pair.Key, out var defaultValue) && Equals(pair.Value, defaultValue))
                {
                    inherited.Add(pair.Key);
                }
            }

            inherited.Sort(System.StringComparer.Ordinal);
            return inherited;
        }

        /// <summary>Keys present in both value sets: everything a reset can make follow the default.</summary>
        internal static List<string> SharedKeys(
            IDictionary<string, object> presetValues,
            IDictionary<string, object> defaultValues)
        {
            if (presetValues == null || defaultValues == null)
            {
                return new List<string>();
            }

            return presetValues.Keys.Where(defaultValues.ContainsKey).OrderBy(key => key, System.StringComparer.Ordinal).ToList();
        }
    }
}
