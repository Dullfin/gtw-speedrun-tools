using UnityEngine;
using UnityEngine.UI;

namespace SpeedrunTools
{
    /// <summary>
    /// While the game's pause or settings menu is up, the overlays go on a layer behind it instead of on top.
    /// IMGUI always draws over the game's UI, so the overlays are drawn into a texture instead, and the texture is
    /// shown by a full-screen image placed in the menu's canvas just before the menu, so the menu covers it.
    /// </summary>
    internal static class BehindMenu
    {
        private static RenderTexture _rt;
        private static GameObject _go;
        private static RawImage _img;
        private static Canvas _own; // used when the menu is its own canvas, with nothing to slot in front of
        private static RenderTexture _prev;

        /// <summary>The overlays go into the texture this frame.</summary>
        public static bool Using { get; private set; }
        /// <summary>Set while the overlays draw into the texture.</summary>
        public static bool Drawing { get; private set; }

        public static void Update()
        {
            bool want = Pause.GameMenuShown;
            if (want)
            {
                try { want = Place(); }
                catch (System.Exception e) { Plugin.Log.LogWarning("Overlays behind the game menu: " + e.Message); want = false; }
            }
            Using = want;
            if (_go != null && _go.activeSelf != want) _go.SetActive(want);
        }

        /// <summary>Puts the image just behind the menu (and any screen opened from it, like settings).</summary>
        private static bool Place()
        {
            var menu = Pause.MenuRoot();
            if (menu == null) return false;
            var canvas = menu.GetComponentInParent<Canvas>();
            if (canvas == null) return false;
            var root = canvas.rootCanvas;
            if (_go == null) Create();

            // the menu's branch directly under the root canvas, and the current sub-screen's if it's elsewhere
            int index = int.MaxValue;
            foreach (var t in new[] { menu, Pause.CurrentScreen() })
            {
                if (t == null) continue;
                var top = TopUnder(t, root.transform);
                if (top != null && top != _go.transform) index = Mathf.Min(index, top.GetSiblingIndex());
            }

            if (index != int.MaxValue)
            {
                if (_own != null) { Object.Destroy(_own); _own = null; }
                if (_go.transform.parent != root.transform) _go.transform.SetParent(root.transform, false);
                int mine = _go.transform.GetSiblingIndex();
                if (mine != index - 1 || mine > index) _go.transform.SetSiblingIndex(mine < index ? index - 1 : index);
            }
            else
            {
                // the menu is a canvas of its own: sit one step below it
                if (_go.transform.parent != null) _go.transform.SetParent(null, false);
                if (_own == null) { _own = _go.AddComponent<Canvas>(); Object.DontDestroyOnLoad(_go); }
                _own.renderMode = root.renderMode;
                _own.worldCamera = root.worldCamera;
                _own.planeDistance = root.planeDistance;
                _own.sortingLayerID = root.sortingLayerID;
                _own.sortingOrder = root.sortingOrder - 1;
            }

            var rt = (RectTransform)_go.transform;
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            rt.localScale = Vector3.one;

            if (_rt == null || _rt.width != Screen.width || _rt.height != Screen.height)
            {
                if (_rt != null) { _rt.Release(); Object.Destroy(_rt); }
                _rt = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32) { name = "SpeedrunTools overlays" };
            }
            if (_img.texture != _rt) _img.texture = _rt; // the image is rebuilt after a scene change
            return true;
        }

        private static Transform TopUnder(Transform t, Transform root)
        {
            while (t != null && t.parent != root) t = t.parent;
            return t;
        }

        private static void Create()
        {
            _go = new GameObject("SpeedrunTools overlays", typeof(RectTransform));
            _img = _go.AddComponent<RawImage>();
            _img.raycastTarget = false;
            _img.color = Color.white;
        }

        /// <summary>From OnGUI's repaint: the overlays that follow draw into the texture.</summary>
        public static void Begin()
        {
            _prev = RenderTexture.active;
            RenderTexture.active = _rt;
            GL.Clear(true, true, Color.clear);
            Drawing = true;
        }

        public static void End()
        {
            Drawing = false;
            RenderTexture.active = _prev;
            _prev = null;
        }
    }
}
