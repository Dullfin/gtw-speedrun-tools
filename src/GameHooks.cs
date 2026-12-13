using System;
using HarmonyLib;
using Isto.Core.Inputs;
using Isto.GTW;
using Isto.GTW.Camera;
using Isto.GTW.Inputs;
using UnityEngine;
using GamePlayer = Isto.GTW.Player.PlayerController;

namespace SpeedrunTools
{
    /// <summary>What the player is pressing this frame, as the game reads it.</summary>
    public struct Inputs
    {
        public float MoveX, MoveY, CamX, CamY, MouseX, MouseY;
        public bool Grab;
        public bool Controller;
    }

    /// <summary>
    /// Everything that touches the game's own classes, so a game update that renames something only breaks this file.
    /// Hooks used: Controls (input), PlayerController.ActivateGrabLink (grabs), NewGameButton.StartGame (new runs),
    /// GTWProgressProvider (chapter, time, game end), GTWGameStats (podcasts).
    /// </summary>
    internal static class GameHooks
    {
        // ---------- the game's objects ----------

        public static GamePlayer Player => GamePlayer.CurrentPlayer;

        private static GTWProgressProvider _progress;
        public static GTWProgressProvider Progress
        {
            get { if (_progress == null) _progress = UnityEngine.Object.FindFirstObjectByType<GTWProgressProvider>(); return _progress; }
        }

        private static GTWGameStats _stats;
        private static GTWGameStats Stats
        {
            get { if (_stats == null) _stats = UnityEngine.Object.FindAnyObjectByType<GTWGameStats>(); return _stats; }
        }

        private static GTWGameState _state;
        private static GTWGameState State
        {
            get { if (_state == null) _state = UnityEngine.Object.FindFirstObjectByType<GTWGameState>(FindObjectsInactive.Include); return _state; }
        }

        /// <summary>Out of play: the opening and title screens (no player yet) or a loading screen.</summary>
        public static bool OutOfPlay { get { try { return Player == null || Loading; } catch { return true; } } }
        public static bool Loading { get { try { return Isto.Core.Game.GameState.CurrentlyLoading; } catch { return false; } } }
        public static bool OnTitleScreen { get { try { var s = State; return s != null && s.IsInTitleScene(); } catch { return false; } } }
        public static bool DoinklerPortfolio { get { try { var s = State; return s != null && s.IsDoinklerPortfolio; } catch { return false; } } }
        public static bool DoinklerSpecial { get { try { var s = State; return s != null && s.IsDoinklerSpecial; } catch { return false; } } }

        public static int Chapter { get { try { return Progress != null ? Progress.GetCurrentGameProgressLevel() : -1; } catch { return -1; } } }
        public static float RunSeconds { get { try { return Progress != null ? Progress.GetTotalGameSecondsElapsedInPlaythrough() : 0f; } catch { return 0f; } } }
        /// <summary>The game's own timer for one split (what the in-game speedrun timer shows for it).</summary>
        public static float LevelSeconds(int split) { try { return Progress != null ? Progress.GetGameSecondsElapsedInLevel(split) : 0f; } catch { return 0f; } }
        public static bool GameEnded { get { try { return Progress != null && Progress.GameEnded; } catch { return false; } } }

        public static int Podcasts { get { try { return Stats != null ? Stats.GetPodcastCount() : 0; } catch { return 0; } } }
        /// <summary>The podcasts' ids (their dialogue titles, like Podcast_004_EyeContact), or empty before a level loads.</summary>
        public static System.Collections.Generic.List<string> PodcastIds()
        {
            var ids = new System.Collections.Generic.List<string>();
            try
            {
                var db = Stats != null ? Traverse.Create(Stats).Field("_podcastsDatabase").GetValue() : null;
                var list = db != null ? Traverse.Create(db).Field("conversations").GetValue() as System.Collections.IEnumerable : null;
                if (list != null) foreach (var c in list) { var t = Traverse.Create(c).Property("Title").GetValue<string>() ?? Traverse.Create(c).Field("Title").GetValue<string>(); if (!string.IsNullOrEmpty(t)) ids.Add(t); }
            }
            catch { }
            return ids;
        }

        /// <summary>Whether this podcast has been heard in the current playthrough (the game's own record, the one its count uses).</summary>
        public static bool PodcastHeard(string id)
        {
            try
            {
                var lv = Stats != null ? Traverse.Create(Stats).Field("_levelVariables").GetValue<Isto.GTW.Managers.LevelVariables>() : null;
                return lv != null && lv.GetBool(id + "_Triggered");
            }
            catch { return false; }
        }

        public static int PodcastTotal { get { try { int n = Stats != null ? Stats.GetPodcastTotal() : 0; return n > 0 ? n : 19; } catch { return 19; } } }

        private static readonly string[] MainChapters =
        {
            "Applying For Jobs", "Your First Interview", "Warehouse Trainee", "Warehouse Worker", "Unpaid Intern", "Junior Financial Analyst",
            "Middle Manager Interview", "Middle Management", "Department Head", "Vice President", "CEO",
        };
        private static readonly string[] MainShort = { "AFJ", "YFI", "WT", "WW", "UI", "JFA", "MMI", "MM", "DH", "VP", "CEO" };
        /// <summary>The main game's split count (the size of per-split records).</summary>
        public static int ChapterCount => MainChapters.Length;
        /// <summary>Room for per-split run counts in any mode (the Doinkler Portfolio splits by world).</summary>
        public const int MaxSplits = 32;

        /// <summary>Doinkler Special or Portfolio, which split differently from the main game and have no podcasts.</summary>
        public static bool Doinkler => DoinklerSpecial || DoinklerPortfolio;

        /// <summary>
        /// Splits in the current mode, as the game counts them: the main game's 11 chapters, Doinkler Special's 11
        /// height steps (0%, 10% ... 100%), or one per Doinkler Portfolio world.
        /// </summary>
        public static int SplitCount
        {
            get
            {
                if (DoinklerPortfolio)
                {
                    try { int n = State.GetDoinklerWorldCount(); if (n > 0) return Mathf.Min(n, MaxSplits); } catch { }
                }
                return MainChapters.Length;
            }
        }

        public static string ChapterShort(int c)
        {
            if (DoinklerSpecial) return c < 0 ? "-" : Mathf.Min(c, 10) * 10 + "%";
            if (DoinklerPortfolio) return c < 0 ? "-" : "W" + (c + 1);
            return c >= 0 && c < MainShort.Length ? MainShort[c] : (c + 1).ToString();
        }

        public static string ChapterName(int c)
        {
            if (c < 0) return "Start";
            if (DoinklerSpecial) return "Height " + Mathf.Min(c, 10) * 10 + "%";
            if (DoinklerPortfolio) return "World " + (c + 1);
            return c < MainChapters.Length ? MainChapters[c] : "Chapter " + (c + 1);
        }

        // ---------- input ----------

        /// <summary>True while the menu or layout editor is open: the player and camera get no input.</summary>
        public static bool BlockGameInput;
        internal static bool Bypass; // set while we read the real controls ourselves

        public static Inputs Read()
        {
            var f = new Inputs();
            var p = Player;
            var c = p != null ? p.InputControls : null;
            if (c == null) return f;
            Bypass = true;
            try
            {
                f.MoveX = c.GetAxis(Controls.MovementAxis.MoveHorizontal);
                f.MoveY = c.GetAxis(Controls.MovementAxis.MoveVertical);
                f.CamX = c.GetAxis(Controls.MovementAxis.SecondaryHorizontal);
                f.CamY = c.GetAxis(Controls.MovementAxis.SecondaryVertical);
                f.Grab = c.GetButton(GTWUserActions.GRAB);
                f.Controller = c.UsingJoystick();
            }
            catch { }
            finally { Bypass = false; }
            f.MouseX = Input.GetAxis("Mouse X");
            f.MouseY = Input.GetAxis("Mouse Y");
            return f;
        }

        /// <summary>The menu's own reads of the UI axes (stick / WASD), which work while the game's input is blocked.</summary>
        public static Vector2 MenuAxes()
        {
            var p = Player;
            var c = p != null ? p.InputControls : null;
            if (c == null) return Vector2.zero;
            Bypass = true;
            try { return new Vector2(c.GetAxis(Controls.MovementAxis.UIHorizontal), c.GetAxis(Controls.MovementAxis.UIVertical)); }
            catch { return Vector2.zero; }
            finally { Bypass = false; }
        }

        private static bool Block => BlockGameInput && !Bypass;

        private static bool? _gamePadMode;

        /// <summary>
        /// While our screens are open, puts the game in the same mouse or controller mode as our menu, the way the
        /// game itself switches (which also shows or hides its cursor), so the two never fight over the cursor.
        /// </summary>
        public static void SyncPadMode(bool open, bool pad)
        {
            if (!open) { _gamePadMode = null; return; }
            if (_gamePadMode == pad) return;
            _gamePadMode = pad;
            var c = Player != null ? Player.InputControls as Controls : null;
            if (c == null) c = UnityEngine.Object.FindAnyObjectByType<Controls>();
            if (c == null) return;
            if (c.UsingJoystick() == pad) return;
            // its menus underneath react to the switch and may throw; the switch itself is done by then
            try { AccessTools.Method(typeof(Controls), "SetUseJoystick", new[] { typeof(bool) })?.Invoke(c, new object[] { pad }); } catch { }
            try { c.SetControlMode(Traverse.Create(c).Field("_currentMode").GetValue<Controls.Mode>()); } catch { }
        }

        /// <summary>
        /// The game hands "any button" presses to its selected menu control through EventSystem.current, which is null
        /// while we've switched its UI off under our screens, so every press logged a NullReferenceException. Its menus
        /// mustn't react to presses meant for ours anyway, so it skips a frame without an EventSystem.
        /// </summary>
        [HarmonyPatch(typeof(Isto.Core.UI.AdditionalUIInputEventDispatcher), "Update")]
        private static class QuietAnyButton
        {
            private static bool Prefix() => UnityEngine.EventSystems.EventSystem.current != null;
        }

        /// <summary>
        /// While our screens are open the game mustn't flip between mouse and controller mode: each flip hides or
        /// shows the cursor, which fights ours and flickers (and errors in the hidden pause menu underneath).
        /// </summary>
        [HarmonyPatch(typeof(Controls), "CheckUserUsingController")]
        private static class HoldInputMode
        {
            private static bool Prefix() => !BlockGameInput;
        }

        [HarmonyPatch(typeof(Controls), nameof(Controls.GetAxis))]
        private static class BlockAxis
        {
            private static void Postfix(Controls.MovementAxis axis, ref float __result)
            {
                if (Block) __result = 0f; // the UI axes too: they'd move the hidden pause menu's selection
            }
        }

        [HarmonyPatch(typeof(Controls), nameof(Controls.GetRawAxis), new[] { typeof(Controls.MovementAxis) })]
        private static class BlockRawAxis
        {
            private static void Postfix(Controls.MovementAxis axis, ref float __result)
            {
                if (Block) __result = 0f; // the UI axes too: they'd move the hidden pause menu's selection
            }
        }

        // Every game button is held off while our screens are open, the menu ones too: the game's own pause menu can
        // sit hidden underneath, and Start, B or Esc meant for our menu would otherwise close it (and unpause the game).

        [HarmonyPatch(typeof(Controls), nameof(Controls.GetButton))]
        private static class BlockButton
        {
            private static void Postfix(UserActions action, ref bool __result) { if (Block) __result = false; }
        }

        [HarmonyPatch(typeof(Controls), nameof(Controls.GetButtonDown))]
        private static class BlockButtonDown
        {
            private static void Postfix(UserActions action, ref bool __result) { if (Block) __result = false; }
        }

        /// <summary>The camera reads the mouse itself: hold it still while the cursor is ours.</summary>
        [HarmonyPatch(typeof(PlayerVirtualCameraController), "GetCameraRotationInput")]
        private static class BlockCamera
        {
            private static bool Prefix(ref Vector2 __result)
            {
                if (!BlockGameInput) return true;
                __result = Vector2.zero;
                return false;
            }
        }

        // ---------- events ----------

        public static event Action Grabbed;
        public static event Action NewRun;

        /// <summary>
        /// The same rule as the community Grab Counter: a grab counts when it starts from the ground, isn't already
        /// held and isn't on cooldown.
        /// </summary>
        [HarmonyPatch(typeof(GamePlayer), nameof(GamePlayer.ActivateGrabLink))]
        private static class GrabPatch
        {
            private static readonly AccessTools.FieldRef<GamePlayer, float> Cooldown = AccessTools.FieldRefAccess<GamePlayer, float>("_grabCooldownTimeLeft");

            private static void Prefix(GamePlayer __instance, out bool __state)
            {
                try { __state = !__instance.IsGrabLinkActive && Cooldown(__instance) <= 0f; }
                catch { __state = false; }
            }

            private static void Postfix(GamePlayer __instance, bool __state)
            {
                try
                {
                    if (!__state || __instance.PlayerCollisionHandler == null || !__instance.PlayerCollisionHandler.IsGrounded) return;
                    Grabbed?.Invoke();
                }
                catch (Exception e) { Plugin.Log.LogWarning("Grab hook: " + e.Message); }
            }
        }

        /// <summary>
        /// A fresh run: every way of starting a level from scratch goes through GameState.StartGameMode, which covers
        /// New Game, the Esc menu's Restart (and our restart bind) and the Doinkler level buttons. Moving on to the next
        /// Doinkler level from the end-of-level popup uses it too, but that carries on the same run, so it's left out.
        /// </summary>
        [HarmonyPatch(typeof(Isto.Core.Game.GameState), nameof(Isto.Core.Game.GameState.StartGameMode))]
        private static class NewRunPatch
        {
            private static void Prefix()
            {
                try
                {
                    if (Isto.Core.Game.GameState.CurrentlyLoading || NextLevelPatch.Active) return; // the game ignores the call while loading
                    NewRun?.Invoke();
                }
                catch (Exception e) { Plugin.Log.LogWarning("New run hook: " + e.Message); }
            }
        }

        [HarmonyPatch(typeof(Isto.GTW.UI.GTWUINextLevelPopup), "StartNextWorldLevel")]
        private static class NextLevelPatch
        {
            public static bool Active;
            private static void Prefix() => Active = true;
            private static void Finalizer() => Active = false;
        }

        /// <summary>
        /// A Doinkler Portfolio level started over in place: the restart button, a fall, or Retry on the end-of-level
        /// popup (the game zeroes the level's time). Doinkler Special raises the same event, but there it only puts you
        /// back at your checkpoint with the clock running, so it isn't a new attempt.
        /// </summary>
        public static event Action StageRestart;

        /// <summary>
        /// Doinkler levels restart without reloading: everything raises DOINKLER_STAGE_RESET, which the game's level
        /// time manager handles (and counts as an attempt itself). Next Level on the end-of-level popup raises it too,
        /// but carries on the same run, so it's left out.
        /// </summary>
        [HarmonyPatch(typeof(Isto.GTW.Managers.GTWDoinklerLevelTimeManager), "Events_OnDoinklerStageReset")]
        private static class StageResetPatch
        {
            private static void Prefix()
            {
                try { if (!NextStagePatch.Active && !Loading && DoinklerPortfolio) StageRestart?.Invoke(); }
                catch (Exception e) { Plugin.Log.LogWarning("Stage restart hook: " + e.Message); }
            }
        }

        [HarmonyPatch(typeof(Isto.GTW.UI.GTWUINextLevelPopup), "Button_NextLevel")]
        private static class NextStagePatch
        {
            public static bool Active;
            private static void Prefix() => Active = true;
            private static void Finalizer() => Active = false;
        }

        public static event Action Teleported;

        /// <summary>The Practice Mod's checkpoint teleports (and any other teleport) go through TeleportCharacter.</summary>
        [HarmonyPatch]
        private static class TeleportPatch
        {
            private static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                foreach (var m in typeof(GamePlayer).GetMethods())
                    if (m.Name == nameof(GamePlayer.TeleportCharacter)) yield return m;
            }

            private static void Postfix()
            {
                try { if (!Loading) Teleported?.Invoke(); }
                catch (Exception e) { Plugin.Log.LogWarning("Teleport hook: " + e.Message); }
            }
        }

        /// <summary>
        /// The game's PixelCrushers input manager re-locks the cursor every frame during play, which pins the mouse
        /// to the centre. While one of our windows is open its cursor calls are skipped. Found by name, so a game
        /// update that drops these only loses this fix.
        /// </summary>
        [HarmonyPatch]
        private static class CursorPatch
        {
            private static System.Collections.Generic.IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                foreach (var (type, method) in new[] { ("PixelCrushers.InputDeviceManager", "ForceCursor"), ("PixelCrushers.CursorControl", "LockCursor"), ("PixelCrushers.DialogueSystem.Tools", "LockCursor") })
                {
                    var t = AccessTools.TypeByName(type);
                    if (t == null) continue;
                    foreach (var m in AccessTools.GetDeclaredMethods(t))
                        if (m.Name == method && !m.IsAbstract) yield return m;
                }
            }

            private static bool Prefix() => !BlockGameInput;
        }

        public static void Forget(){ _progress = null; _stats = null; _state = null; }
    }
}
