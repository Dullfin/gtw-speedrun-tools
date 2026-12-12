using HarmonyLib;
using UnityEngine;

namespace SpeedrunTools
{
    /// <summary>
    /// The restart bind: runs exactly what the Esc menu's Restart button runs (GTWGameMenuState.HandleRestartClicked:
    /// stop all sounds, time back to normal, start the current game mode again), without opening the menu.
    /// </summary>
    internal static class LevelRestart
    {
        /// <summary>Restarts the level; false when the game wouldn't allow its own Restart button here (title screen, no game mode).</summary>
        public static bool Run()
        {
            var menu = Object.FindAnyObjectByType<GTWGameMenuState>();
            if (menu == null) return false;
            var t = Traverse.Create(menu);
            // the game's base rule for showing Restart (the "show restart button" display setting is left out on purpose)
            var mode = t.Field("_gameState").Property("CurrentGameMode").GetValue();
            if (mode == null || !(Traverse.Create(mode).Property("ShowRestartButton").GetValue() is bool allowed) || !allowed) return false;
            // the button only works once per menu visit; opening the menu clears this flag, so clear it here too
            t.Field("_exiting").SetValue(false);
            menu.HandleRestartClicked();
            return true;
        }
    }
}
