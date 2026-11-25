using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Emberfront.Trailer
{
    /// <summary>
    /// Trailer-only camera driver (editor-only assembly). Takes over the main camera from RTSCameraController and moves it
    /// along eased paths in LateUpdate (after units moved, so follow shots do not jitter). A move is a function of
    /// normalized time -> (position, look target, fov); helpers build dolly, crane, orbit and follow moves.
    /// Optional Bokeh depth of field on a runtime copy of the global Volume profile (the asset is never modified).
    /// </summary>
    [DefaultExecutionOrder(10000)]
    public class CinematicCamera : MonoBehaviour
    {
        public struct Pose
        {
            public Vector3 Position;
            public Vector3 LookAt;
            public float Fov;
            public Pose(Vector3 p, Vector3 l, float fov) { Position = p; LookAt = l; Fov = fov; }
        }

        public static CinematicCamera Instance { get; private set; }

        Camera _cam;
        Func<float, Pose> _move;
        float _duration = 1f, _t;
        Pose _last;


        // follow smoothing state
        Vector3 _smoothPos, _smoothLook, _velPos, _velLook;
        bool _smoothInit;

        DepthOfField _dof;
        Func<float> _focus;   // focus distance provider (metres), null = DoF off

        /// <summary>Unscaled frame step: exactly 1/60 s while recording (captureFramerate), so time-scale tricks never speed up the camera.</summary>
        public static float Dt => Time.captureFramerate > 0 ? 1f / Time.captureFramerate : Time.unscaledDeltaTime;

        public Camera Cam => _cam;
        public float Progress => _duration > 0f ? Mathf.Clamp01(_t / _duration) : 1f;

        public static CinematicCamera Attach()
        {
            var cam = Camera.main;
            if (cam == null) return null;
            foreach (var mb in cam.GetComponentsInParent<MonoBehaviour>(true))
                if (mb != null && mb.GetType().Name == "RTSCameraController") mb.enabled = false;
            var cc = cam.GetComponent<CinematicCamera>() ?? cam.gameObject.AddComponent<CinematicCamera>();
            cc._cam = cam;
            cam.farClipPlane = Mathf.Max(cam.farClipPlane, 3000f);
            cam.nearClipPlane = 0.1f;
            Instance = cc;
            return cc;
        }

        void OnDestroy() { if (Instance == this) Instance = null; }

        /// <summary>Plays move over duration seconds of game time (deterministic under captureFramerate).</summary>
        public void Play(Func<float, Pose> move, float duration)
        {
            _move = move;
            _duration = Mathf.Max(0.01f, duration);
            _t = 0f;
            _smoothInit = false;
            Apply(0f);
        }

        public void Hold(Pose pose) => Play(_ => pose, 1f);

        void LateUpdate()
        {
            if (_move == null) return;
            _t += Dt;
            Apply(Progress);
        }

        // ── v2: handheld shake, dutch roll, focus pulls on the trailer look volume ──
        /// <summary>Handheld amplitude: degrees of rotation noise (position noise scales with it). 0 = locked off.</summary>
        public float ShakeDeg;
        /// <summary>Shake frequency (Hz-ish) of the Perlin noise.</summary>
        public float ShakeFreq = 1.6f;
        /// <summary>Extra kick that decays (impacts): set via <see cref="Kick"/>.</summary>
        float _kick;
        /// <summary>Dutch angle (deg), may be a function of normalized time.</summary>
        public Func<float, float> Roll;
        float _noiseT;
        float _apert = 4f, _focal = 60f;

        public void Kick(float deg) => _kick = Mathf.Max(_kick, deg);

        void Apply(float n)
        {
            var p = _move(n);
            _last = p;
            transform.position = p.Position;
            var dir = p.LookAt - p.Position;
            if (dir.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
            float roll = Roll != null ? Roll(n) : 0f;
            float amp = ShakeDeg + _kick;
            if (amp > 0f || Mathf.Abs(roll) > 0.001f)
            {
                _noiseT += Dt * ShakeFreq;
                float k = _kick > 0f ? 3.5f : 1f;   // impacts shake faster
                float nx = (Mathf.PerlinNoise(_noiseT * k, 0.13f) - 0.5f) * 2f;
                float ny = (Mathf.PerlinNoise(7.7f, _noiseT * k) - 0.5f) * 2f;
                float nz = (Mathf.PerlinNoise(_noiseT * 0.7f * k, 3.3f) - 0.5f) * 2f;
                transform.rotation = transform.rotation * Quaternion.Euler(nx * amp, ny * amp, nz * amp * 0.6f + roll);
                transform.position += transform.right * (ny * amp * 0.02f) + transform.up * (nx * amp * 0.02f);
            }
            _kick = Mathf.MoveTowards(_kick, 0f, Dt * 2.2f);
            if (_cam != null && p.Fov > 1f) _cam.fieldOfView = p.Fov;
            if (_focus != null)
            {
                if (CinematicLook.Active) CinematicLook.SetDof(_focus(), _apert, _focal);
                else if (_dof != null) _dof.focusDistance.value = Mathf.Max(0.3f, _focus());
            }
        }

        /// <summary>Whip pan: holds pose a, then snaps (ease in-out over whip seconds, centred at tWhip of total) to pose b.</summary>
        public static Func<float, Pose> Whip(Func<float, Pose> a, Func<float, Pose> b, float whipAt, float whipLen)
        {
            return n =>
            {
                float u = Mathf.Clamp01((n - (whipAt - whipLen * 0.5f)) / Mathf.Max(1e-4f, whipLen));
                var pa = a(n); var pb = b(n);
                if (u <= 0f) return pa;
                if (u >= 1f) return pb;
                float e = EaseInOut(u);
                var da = (pa.LookAt - pa.Position).normalized; var db = (pb.LookAt - pb.Position).normalized;
                var pos = Vector3.Lerp(pa.Position, pb.Position, e);
                var d = Vector3.Slerp(da, db, e);
                return new Pose(pos, pos + d * 10f, Mathf.Lerp(pa.Fov, pb.Fov, e));
            };
        }

        public Pose LastPose => _last;

        // ── easing ────────────────────────────────────────────────────────
        public static float EaseInOut(float t) { t = Mathf.Clamp01(t); return t < 0.5f ? 4f * t * t * t : 1f - Mathf.Pow(-2f * t + 2f, 3f) / 2f; }
        public static float EaseOut(float t) { t = Mathf.Clamp01(t); return 1f - Mathf.Pow(1f - t, 3f); }
        public static float EaseIn(float t) { t = Mathf.Clamp01(t); return t * t * t; }
        public static float Smooth(float t) { t = Mathf.Clamp01(t); return t * t * (3f - 2f * t); }

        // ── move builders ─────────────────────────────────────────────────
        public static Func<float, Pose> Dolly(Pose a, Pose b, Func<float, float> ease = null)
        {
            ease ??= EaseInOut;
            return n =>
            {
                float e = ease(n);
                return new Pose(Vector3.Lerp(a.Position, b.Position, e), Vector3.Lerp(a.LookAt, b.LookAt, e), Mathf.Lerp(a.Fov, b.Fov, e));
            };
        }

        /// <summary>Catmull-Rom spline through several poses (smooth multi-point camera path).</summary>
        public static Func<float, Pose> Spline(IList<Pose> keys, Func<float, float> ease = null)
        {
            ease ??= EaseInOut;
            return n =>
            {
                float e = ease(n) * (keys.Count - 1);
                int i = Mathf.Clamp(Mathf.FloorToInt(e), 0, keys.Count - 2);
                float u = e - i;
                Pose p0 = keys[Mathf.Max(0, i - 1)], p1 = keys[i], p2 = keys[i + 1], p3 = keys[Mathf.Min(keys.Count - 1, i + 2)];
                return new Pose(CatmullRom(p0.Position, p1.Position, p2.Position, p3.Position, u),
                                CatmullRom(p0.LookAt, p1.LookAt, p2.LookAt, p3.LookAt, u),
                                Mathf.Lerp(p1.Fov, p2.Fov, Smooth(u)));
            };
        }

        static Vector3 CatmullRom(Vector3 p0, Vector3 p1, Vector3 p2, Vector3 p3, float t)
        {
            float t2 = t * t, t3 = t2 * t;
            return 0.5f * ((2f * p1) + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 + (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
        }

        /// <summary>Orbit around center: angle (deg, 0 = +Z side) from a0 to a1, radius and height interpolated.</summary>
        public static Func<float, Pose> Orbit(Func<Vector3> center, float a0, float a1, float r0, float r1, float h0, float h1, float fov, Vector3 lookOffset = default, Func<float, float> ease = null)
        {
            ease ??= EaseInOut;
            return n =>
            {
                float e = ease(n);
                float a = Mathf.Lerp(a0, a1, e) * Mathf.Deg2Rad, r = Mathf.Lerp(r0, r1, e), h = Mathf.Lerp(h0, h1, e);
                var c = center();
                var pos = c + new Vector3(Mathf.Sin(a) * r, h, Mathf.Cos(a) * r);
                return new Pose(pos, c + lookOffset, fov);
            };
        }

        /// <summary>
        /// Follows a moving point (e.g. a cavalry group's centroid) with a world-space offset, critically damped so the
        /// unit's stride bobbing does not shake the frame. offset(n) lets the camera slide/sweep while following.
        /// </summary>
        public Func<float, Pose> Follow(Func<Vector3> target, Func<float, Vector3> offset, Func<float, Vector3> lookOffset, Func<float, float> fov, float smoothTime = 0.35f)
        {
            return n =>
            {
                var tgt = target();
                var wantPos = tgt + offset(n);
                var wantLook = tgt + lookOffset(n);
                if (!_smoothInit) { _smoothPos = wantPos; _smoothLook = wantLook; _velPos = _velLook = Vector3.zero; _smoothInit = true; }
                float dt = Mathf.Max(1e-4f, Dt);
                _smoothPos = Vector3.SmoothDamp(_smoothPos, wantPos, ref _velPos, smoothTime, Mathf.Infinity, dt);
                _smoothLook = Vector3.SmoothDamp(_smoothLook, wantLook, ref _velLook, smoothTime * 0.8f, Mathf.Infinity, dt);
                return new Pose(_smoothPos, _smoothLook, fov(n));
            };
        }

        // ── depth of field ────────────────────────────────────────────────
        /// <summary>Bokeh DoF on a runtime clone of the global volume profile; focus = distance provider in metres.</summary>
        public void SetDepthOfField(Func<float> focus, float aperture = 4f, float focalLength = 60f)
        {
            _focus = focus;
            _apert = aperture; _focal = focalLength;
            if (CinematicLook.Active)
            {
                CinematicLook.SetDof(focus != null ? focus() : 0f, aperture, focalLength);
                return;
            }
            if (_dof == null)
            {
                Volume vol = null;
                foreach (var v in FindObjectsByType<Volume>()) if (v.isGlobal) { vol = v; break; }
                if (vol == null) return;
                var profile = vol.profile;   // runtime instance: the shared asset stays untouched
                if (!profile.TryGet(out _dof)) _dof = profile.Add<DepthOfField>(true);
            }
            if (_dof == null) return;
            if (focus == null)
            {
                _dof.mode.overrideState = true;
                _dof.mode.value = DepthOfFieldMode.Off;
                return;
            }
            _dof.active = true;
            _dof.mode.overrideState = true; _dof.mode.value = DepthOfFieldMode.Bokeh;
            _dof.focusDistance.overrideState = true; _dof.focusDistance.value = Mathf.Max(0.3f, focus());
            _dof.aperture.overrideState = true; _dof.aperture.value = aperture;
            _dof.focalLength.overrideState = true; _dof.focalLength.value = focalLength;
        }

        /// <summary>Distance from the camera to a world point (for focus pulls).</summary>
        public float DistanceTo(Vector3 p) => Vector3.Distance(transform.position, p);
    }
}
