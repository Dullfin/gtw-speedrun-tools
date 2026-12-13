using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using UnityEngine;

namespace SpeedrunTools
{
    [BepInPlugin(Guid, "GTW Speedrun Tools", Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.Dullfin.SpeedrunTools";
        public const string Version = "0.2.0";

        internal static ManualLogSource Log;

        private void Awake()
        {
            Log = Logger;
            Store.Load();
            OtherMods.Load();
            Fps.Init();
            RunStats.Init();
            SplitTimes.Init();
            Podcasts.Init();
            GameHooks.Teleported += RunStats.OnCheckpointLoad;
            Importer.Init();

            var host = new GameObject("SpeedrunTools") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(host);
            host.AddComponent<Runner>();

            var harmony = new Harmony(Guid);
            try
            {
                harmony.PatchAll(typeof(Plugin).Assembly);
                foreach (var m in harmony.GetPatchedMethods()) Log.LogInfo("Patched " + m.DeclaringType?.Name + "." + m.Name);
            }
            catch (System.Exception e) { Log.LogError("Patching failed (some features won't work): " + e); }

            Log.LogInfo($"Speedrun Tools {Version} loaded. {Store.Settings.MenuKey} (or hold Select) opens the menu. " +
                        $"Clash checks: {string.Join(", ", System.Linq.Enumerable.Distinct(System.Linq.Enumerable.Select(OtherMods.Binds, b => b.Mod)))} ({OtherMods.Binds.Count} binds)." );
        }
    }

    /// <summary>The one object that runs everything each frame and draws the HUD and menus.</summary>
    internal sealed class Runner : MonoBehaviour
    {
        private bool _cursorTaken, _oldVisible;
        private CursorLockMode _oldLock;

        private void Update()
        {
            try
            {
                bool wasCapturing = Capture.Active; // the key that ends a rebind mustn't also do its usual job
                Ui.UpdateInput(Menu.Open || (Importer.Show && Importer.Settled));
                Capture.Update();
                if (!wasCapturing && !Capture.Active && !Importer.Show)
                {
                    Menu.UpdateKeys();
                    // the Level Editor's edit mode uses 1-0, R and more for itself, so ours stand aside meanwhile
                    if (!Overlay.Editing && !LevelEditorLink.Editing) GlobalBinds();
                }
                GameHooks.BlockGameInput = Menu.Open || Overlay.Editing || Importer.Show || Time.frameCount <= Menu.EscClosedAt + 1;
                GameHooks.SyncPadMode(GameHooks.BlockGameInput, Ui.PadMode);
                PauseGameUi(GameHooks.BlockGameInput);
                Pause.Update(Menu.Open || Overlay.Editing, Store.Settings.PauseWithMenu);
                BehindMenu.Update();
                Menu.Wheel();
                Fps.Update();
                Overlay.Update();
                RunStats.Update();
                Podcasts.Update();
                SplitTimes.Update();
                StreamFiles.Tick();
                Store.Tick(Time.unscaledTime);
            }
            catch (System.Exception e) { Plugin.Log.LogError(e); }
        }

        private static UnityEngine.EventSystems.EventSystem _pausedUi;

        /// <summary>
        /// Runs <paramref name="a"/> with the game's UI switched back on: closing the game's menu clears its selection
        /// through EventSystem.current, which is null while that's off, and the close would stop halfway (controls
        /// left in menu mode, so no input at all afterwards).
        /// </summary>
        public static void WithGameUi(System.Action a)
        {
            var es = _pausedUi;
            if (es != null) es.enabled = true;
            try { a(); }
            finally { if (es != null && ReferenceEquals(_pausedUi, es)) es.enabled = false; }
        }

        /// <summary>Clicks on our windows would also land on the game's menus underneath; its UI is switched off meanwhile.</summary>
        private static void PauseGameUi(bool pause)
        {
            if (pause)
            {
                var es = UnityEngine.EventSystems.EventSystem.current;
                if (es != null && es.enabled) { es.enabled = false; _pausedUi = es; }
            }
            else if (_pausedUi != null || !ReferenceEquals(_pausedUi, null))
            {
                if (_pausedUi != null) _pausedUi.enabled = true;
                _pausedUi = null;
            }
        }

        private static void GlobalBinds()
        {
            var s = Store.Settings;
            Fps.CheckBinds();
            if (s.CycleKey.Pressed() || s.CyclePad.Pressed()) Fps.Cycle();
            if (s.HideKey.Pressed() || s.HidePad.Pressed()) Overlay.HideAll = !Overlay.HideAll;
            if (s.ResetKey.Pressed() || s.ResetPad.Pressed()) { RunStats.ResetRun(); Toast.Show("GRABS RESET", ""); }
            if (s.RestartKey.Pressed() || s.RestartPad.Pressed())
            {
                if (LevelRestart.Run()) { Pause.Forget(); if (Menu.Open) Menu.Toggle(); }
                else Toast.Show("CAN'T RESTART HERE", "");
            }
            if (s.NextProfileKey.Pressed() || s.NextProfilePad.Pressed()) { Store.Next(); Toast.Show("PROFILE: " + Store.Active.Name.ToUpperInvariant(), ""); }
            foreach (var p in Store.Profiles)
                if (p != Store.Active && (p.SwapKey.Pressed() || p.SwapPad.Pressed())) { Store.Use(p); Toast.Show("PROFILE: " + p.Name.ToUpperInvariant(), ""); break; }
        }

        private void LateUpdate()
        {
            // The game locks the cursor while playing; free it while one of our screens needs the mouse.
            bool want = Menu.Open || Overlay.Editing || Importer.Show;
            if (want)
            {
                if (!_cursorTaken) { _oldLock = Cursor.lockState; _oldVisible = Cursor.visible; _cursorTaken = true; }
                // on a controller the game hides the cursor too, so agree with it instead of fighting every frame
                if (Ui.PadMode) Cursor.visible = false;
                else
                {
                    Cursor.lockState = CursorLockMode.None;
                    Cursor.visible = true;
                }
            }
            else if (_cursorTaken)
            {
                Cursor.lockState = _oldLock;
                Cursor.visible = _oldVisible;
                _cursorTaken = false;
            }
        }

        private void OnGUI()
        {
            try
            {
                Theme.Ensure();
                var old = GUI.skin;
                GUI.skin = Theme.Skin;
                GUI.depth = -100;
                if (!GameHooks.OnTitleScreen || Overlay.Editing)
                {
                    if (!BehindMenu.Using) Overlay.Draw();
                    else if (Event.current.type == EventType.Repaint)
                    {
                        // the game's menu is up: the overlays go on the layer behind it
                        BehindMenu.Begin();
                        try { Overlay.Draw(); }
                        finally { BehindMenu.End(); }
                    }
                }
                if (Importer.Show) Importer.Draw();
                else Menu.Draw();
                GUI.skin = old;
            }
            catch (System.Exception e) { Plugin.Log.LogError(e); }
        }

        private void OnApplicationQuit() => Store.Flush();
    }
}
