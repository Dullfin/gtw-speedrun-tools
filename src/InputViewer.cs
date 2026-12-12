using System.Collections.Generic;
using UnityEngine;

namespace SpeedrunTools
{
    /// <summary>
    /// The input viewer, drawn like the "Input viewer" board on the design canvas: steering and camera as the game
    /// reads them, plus a Grab chip. Three styles: sticks (with a quarter-second trail and the
    /// deadzone ring), keys (WASD + a mouse box) and bars (one bar per axis with its value).
    /// Sizes are in board units; <c>u</c> turns them into pixels.
    /// </summary>
    internal static class InputViewer
    {
        public static Vector2 Size(string style) =>
            style == "bars" ? new Vector2(364, 120) : style == "keys" ? new Vector2(342, 116) : new Vector2(272, 124);

        private static Color Steer => Theme.HudAccent;
        private static Color Cam => Theme.Secondary;

        public static void Draw(Rect r, float u, string style, Inputs f, Queue<(float t, Vector2 v)> trail)
        {
            Theme.Box(r, Theme.Hud, Mathf.Round(10 * u));
            float pad = 10 * u;
            var area = new Rect(r.x + pad, r.y + pad, r.width - 64 * u - pad * 3, r.height - pad * 2);
            if (style == "bars") Bars(area, u, f);
            else if (style == "keys") Keys(area, u, f);
            else Sticks(area, u, f, trail);
            Chips(new Rect(area.xMax + pad, r.y + pad, 64 * u, r.height - pad * 2), u, f);
        }

        private static Vector2 _mouse;   // smoothed mouse speed, already mapped to -1..1
        private static float _mouseSeen = -10f;

        /// <summary>
        /// Once a frame: the mouse as a speed (per second, so the frame rate doesn't shrink it), curved so slow turns
        /// still show and fast swipes reach the edge, then smoothed over about 60 ms so a quick flick stays visible.
        /// </summary>
        public static void Tick(Inputs f)
        {
            float dt = Mathf.Max(Time.unscaledDeltaTime, 1e-4f);
            var raw = new Vector2(f.MouseX, f.MouseY);
            var target = Vector2.zero;
            if (raw.sqrMagnitude > 1e-10f)
            {
                var speed = raw / dt * Mathf.Clamp(Store.Active.MouseSensitivity, 0.1f, 10f);
                float m = speed.magnitude;
                target = speed / m * (m / (m + 25f)); // 25 units/s (about 250 px/s) reaches half way
                _mouseSeen = Time.unscaledTime;
            }
            _mouse = Vector2.Lerp(_mouse, target, 1f - Mathf.Exp(-dt / 0.06f));
        }

        /// <summary>The camera as one vector: the mouse while it's being used, else the right stick.</summary>
        private static Vector2 Camera(Inputs f)
        {
            if (Time.unscaledTime - _mouseSeen < 0.3f || _mouse.sqrMagnitude > 1e-4f) return _mouse;
            return new Vector2(f.CamX, f.CamY);
        }

        // ---------- sticks ----------

        private static void Sticks(Rect a, float u, Inputs f, Queue<(float t, Vector2 v)> trail)
        {
            float cs = 84 * u;
            var move = new Rect(a.x, a.y, cs, cs);
            var cam = new Rect(a.x + cs + 10 * u, a.y, cs, cs);

            Base(move, u);
            int i = 0, n = trail.Count;
            foreach (var p in trail)
            {
                float alpha = (++i) / (float)(n + 1);
                Dot(move, p.v, 7 * u, new Color(Steer.r, Steer.g, Steer.b, alpha * 0.4f));
            }
            Knob(move, new Vector2(f.MoveX, f.MoveY), Steer, u);

            Base(cam, u);
            Knob(cam, Camera(f), Cam, u);

            float ly = move.yMax + 4 * u;
            Theme.Write(new Rect(move.x, ly, move.width, 16 * u), "STEER", Theme.Muted, 11 * u, TextAnchor.MiddleCenter, true);
            Theme.Write(new Rect(cam.x, ly, cam.width, 16 * u), "CAMERA", Theme.Muted, 11 * u, TextAnchor.MiddleCenter, true);
        }

        private static void Base(Rect r, float u)
        {
            var c = new Rect(r.x + 4 * u, r.y + 4 * u, r.width - 8 * u, r.height - 8 * u); // r38 in an 84 box
            Theme.Tex(c, Theme.Disc, new Color(1f, 1f, 1f, 0.06f));
            Theme.Tex(c, Theme.StickRing, new Color(1f, 1f, 1f, 0.35f));
            var line = new Color(1f, 1f, 1f, 0.12f);
            Theme.Fill(new Rect(r.center.x - 0.5f * u, c.y + 4 * u, 1 * u, c.height - 8 * u), line);
            Theme.Fill(new Rect(c.x + 4 * u, r.center.y - 0.5f * u, c.width - 8 * u, 1 * u), line);
            // the deadzone, dashed
            float dz = 38 * u * 0.15f;
            for (int k = 0; k < 16; k += 2)
            {
                float a0 = k / 16f * Mathf.PI * 2f, a1 = (k + 1) / 16f * Mathf.PI * 2f;
                Theme.Line(r.center + new Vector2(Mathf.Cos(a0), Mathf.Sin(a0)) * dz, r.center + new Vector2(Mathf.Cos(a1), Mathf.Sin(a1)) * dz,
                    new Color(1f, 1f, 1f, 0.3f), Mathf.Max(1f, 1f * u));
            }
        }

        private static Vector2 Point(Rect r, Vector2 v)
        {
            if (v.sqrMagnitude > 1f) v.Normalize();
            float rad = r.width * (38f - 9f) / 84f; // the knob stays inside the ring
            return new Vector2(r.center.x + v.x * rad, r.center.y - v.y * rad);
        }

        private static void Knob(Rect r, Vector2 v, Color c, float u)
        {
            if (v.sqrMagnitude > 1e-6f) Theme.Line(r.center, Point(r, v), c, 3 * u);
            Dot(r, v, 18 * u, c);
        }

        private static void Dot(Rect r, Vector2 v, float size, Color c)
        {
            var p = Point(r, v);
            Theme.Tex(new Rect(p.x - size / 2f, p.y - size / 2f, size, size), Theme.Disc, c);
        }

        // ---------- keys + mouse ----------

        private static void Keys(Rect a, float u, Inputs f)
        {
            float k = 40 * u, g = 6 * u;
            float gx = a.x, gy = a.y + (a.height - (k * 2 + g)) / 2f;
            Key(new Rect(gx + k + g, gy, k, k), "W", f.MoveY > 0.2f, u);
            Key(new Rect(gx, gy + k + g, k, k), "A", f.MoveX < -0.2f, u);
            Key(new Rect(gx + k + g, gy + k + g, k, k), "S", f.MoveY < -0.2f, u);
            Key(new Rect(gx + (k + g) * 2, gy + k + g, k, k), "D", f.MoveX > 0.2f, u);

            float bs = 96 * u;
            var box = new Rect(a.xMax - bs, a.y + (a.height - bs) / 2f, bs, bs);
            Theme.Box(box, new Color(1f, 1f, 1f, 0.06f), Mathf.Round(10 * u), new Color(1f, 1f, 1f, 0.3f));
            var v = Camera(f);
            if (v.sqrMagnitude > 1e-6f)
            {
                if (v.sqrMagnitude > 1f) v.Normalize();
                var tip = box.center + new Vector2(v.x, -v.y) * (bs / 2f - 12 * u);
                Theme.Line(box.center, tip, Cam, 4 * u);
                // arrow head
                var dir = (tip - box.center).normalized;
                var side = new Vector2(-dir.y, dir.x);
                float h = 9 * u;
                Theme.Line(tip, tip - dir * h + side * h * 0.7f, Cam, 3 * u);
                Theme.Line(tip, tip - dir * h - side * h * 0.7f, Cam, 3 * u);
            }
            Theme.Tex(new Rect(box.center.x - 3 * u, box.center.y - 3 * u, 6 * u, 6 * u), Theme.Disc, Theme.Text);
        }

        private static void Key(Rect r, string text, bool held, float u)
        {
            if (held) Theme.Box(r, Theme.HudAccent, Mathf.Round(6 * u));
            else Theme.Box(r, new Color(1f, 1f, 1f, 0.03f), Mathf.Round(6 * u), new Color(1f, 1f, 1f, 0.3f));
            Theme.Write(r, text, held ? Theme.OnHudAccent : Theme.Dim, 15 * u, TextAnchor.MiddleCenter, true);
        }

        // ---------- bars ----------

        private static void Bars(Rect a, float u, Inputs f)
        {
            var cam = Camera(f);
            (string, float, Color)[] rows =
            {
                ("STEER X", f.MoveX, Steer), ("STEER Y", f.MoveY, Steer),
                ("CAM X", cam.x, Cam), ("CAM Y", cam.y, Cam),
            };
            float rh = a.height / rows.Length;
            for (int i = 0; i < rows.Length; i++)
            {
                var (name, v, c) = rows[i];
                float y = a.y + i * rh;
                Theme.Write(new Rect(a.x, y, 64 * u, rh), name, Theme.Muted, 11 * u, TextAnchor.MiddleLeft, true);
                var bar = new Rect(a.x + 64 * u, y + rh / 2f - 5 * u, a.width - 64 * u - 52 * u, 10 * u);
                Theme.Box(bar, new Color(1f, 1f, 1f, 0.1f), Mathf.Round(5 * u));
                float half = bar.width / 2f, w = Mathf.Clamp(v, -1f, 1f) * half;
                if (Mathf.Abs(w) >= 1f) Theme.Box(new Rect(w < 0 ? bar.center.x + w : bar.center.x, bar.y, Mathf.Abs(w), bar.height), c, Mathf.Round(Mathf.Min(5 * u, Mathf.Abs(w) / 2f)));
                Theme.Fill(new Rect(bar.center.x - 1 * u, bar.y - 3 * u, 2 * u, bar.height + 6 * u), new Color(1f, 1f, 1f, 0.4f));
                Theme.Write(new Rect(bar.xMax + 8 * u, y, 44 * u, rh), (v >= 0 ? "+" : "") + v.ToString("0.00"), Theme.Text, 11 * u, TextAnchor.MiddleRight, false, true);
            }
        }

        // ---------- Grab ----------

        private static void Chips(Rect a, float u, Inputs f)
        {
            float h = 28 * u;
            Chip(new Rect(a.x, a.y + (a.height - h) / 2f, a.width, h), "GRAB", f.Grab, u);
        }

        private static void Chip(Rect r, string text, bool held, float u)
        {
            Theme.Box(r, held ? Theme.HudAccent : new Color(1f, 1f, 1f, 0.08f), Mathf.Round(6 * u));
            Theme.Write(r, text, held ? Theme.OnHudAccent : Theme.Muted, 12 * u, TextAnchor.MiddleCenter, true);
        }
    }
}
