using System;
using GameNetcodeStuff;

namespace ArmorTailorMod
{
    /// <summary>For other mods (her standard, 2026-12-08: our mods ship a public API). Best effort: documented, may change
    /// before 1.0. Armor looks travel as share codes ("AT1-..."), the same codes players copy and paste in the Armor tab.</summary>
    public static class Api
    {
        /// <summary>The local player's armor looks changed (an edit, a paste, Match my suit, or <see cref="SetLocalCode"/>).</summary>
        public static event Action LocalChanged
        {
            add => Mine.Changed += value;
            remove => Mine.Changed -= value;
        }

        /// <summary>The local player's armor looks as a share code.</summary>
        public static string LocalCode => Mine.Set.ToCode();

        /// <summary>Replaces the local player's armor looks with a share code (saved, and sent to the lobby). False if the
        /// code can't be read.</summary>
        public static bool SetLocalCode(string code)
        {
            if (!LookSet.TryParse(code, out var s)) return false;
            Mine.Replace(s);
            return true;
        }

        /// <summary>A player's armor looks as a share code: the local player's, or another player's as the host passed it
        /// on (null if they haven't sent any, for example because they don't have Armor Tailor).</summary>
        public static string CodeOf(PlayerControllerB player) => Wearers.LooksOf(player)?.ToCode();

        /// <summary>The ids (Company Armor's) of the items a share code gives a look of its own.</summary>
        public static string[] ItemsIn(string code) =>
            LookSet.TryParse(code, out var s) ? new System.Collections.Generic.List<string>(s.Items.Keys).ToArray() : new string[0];
    }
}
