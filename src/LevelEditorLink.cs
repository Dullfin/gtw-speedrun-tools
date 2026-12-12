using System;
using System.Reflection;
using HarmonyLib;

namespace SpeedrunTools
{
    /// <summary>
    /// What the GTW Level Editor is doing, read by name so Speedrun Tools works with or without it installed.
    /// In edit mode its keys (1-0 pick objects, R tilts...) take over, so our global binds stand aside; in a custom
    /// level nothing counts toward attempts, splits or PBs.
    /// </summary>
    internal static class LevelEditorLink
    {
        private static bool _looked;
        private static PropertyInfo _instance, _isEditing, _sessionActive;

        private static void Look()
        {
            if (_looked) return;
            _looked = true;
            var controller = AccessTools.TypeByName("GTWLevelEditor.LevelEditorController");
            var session = AccessTools.TypeByName("GTWLevelEditor.CustomSession");
            if (controller != null)
            {
                _instance = AccessTools.Property(controller, "Instance");
                _isEditing = AccessTools.Property(controller, "IsEditing");
            }
            if (session != null) _sessionActive = AccessTools.Property(session, "Active");
        }

        /// <summary>The editor is open (building, not playing the level).</summary>
        public static bool Editing
        {
            get
            {
                try
                {
                    Look();
                    var inst = _instance?.GetValue(null);
                    return inst != null && _isEditing?.GetValue(inst) is bool b && b;
                }
                catch (Exception) { return false; }
            }
        }

        /// <summary>A custom level is loaded (from pressing its title-screen button until back on the title screen).</summary>
        public static bool CustomLevel
        {
            get
            {
                try { Look(); return _sessionActive?.GetValue(null) is bool b && b; }
                catch (Exception) { return false; }
            }
        }
    }
}
