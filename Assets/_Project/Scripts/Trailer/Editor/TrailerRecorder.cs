using System;
using System.IO;
using UnityEditor;
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
using UnityEngine;

namespace Emberfront.Trailer.Editor
{
    /// <summary>
    /// Records one trailer shot with the Unity Recorder API: MP4 H.264, 1920x1080, constant 60 fps, Game View + audio.
    /// Usage (Play mode, e.g. from `unity cmd eval`): TrailerRecorder.Run("S1") then poll TrailerRecorder.Status.
    /// The shot's TrailerDirector stages the scene; recording starts when it is Ready and stops after
    /// RecordSeconds (+ handles) of game time. Output: C:\Users\PC\Desktop\EmberfrontTrailer\shots\{file}.mp4
    /// </summary>
    [InitializeOnLoad]
    public static class TrailerRecorder
    {
        public const string OutputDirV1 = @"C:\Users\PC\Desktop\EmberfrontTrailer\shots";
        public const string OutputDirV2 = @"C:\Users\PC\Desktop\EmberfrontTrailer\shots_v2";
        public const string OutputDirGameplay = @"C:\Users\PC\Desktop\EmberfrontTrailer\gameplay_shots";
        static string OutputDir => _file != null && _file.StartsWith("G") ? OutputDirGameplay
            : _file != null && (_file.StartsWith("S") || _file == "scout") ? OutputDirV1 : OutputDirV2;

        static TrailerRecorder()
        {
            // whatever happens to a take, leaving Play mode puts the renderer features and time scale back
            EditorApplication.playModeStateChanged += s =>
            {
                if (s != PlayModeStateChange.ExitingPlayMode && s != PlayModeStateChange.EnteredEditMode) return;
                Time.timeScale = 1f;
                Time.captureFramerate = 0;
                CinematicLook.SilhouettesOn();
                if (s == PlayModeStateChange.ExitingPlayMode) CinematicLook.Restore();
            };
        }
        public static string Status = "idle";
        public static string LastFile = "";

        static RecorderController _controller;
        static TrailerDirector _director;
        static string _file;
        static int _startFrame, _frames;
        static double _waitUntil;
        static bool _recording, _record;
        static int _stillFrame = -1;
        static string _stillPath;

        /// <summary>Stage and record a shot. file = output name without extension (default = shot id).</summary>
        public static string Run(string shot, string file = null, float extraSeconds = 0f) => Start(shot, file ?? shot, true, extraSeconds);

        /// <summary>Stage and play the shot without recording (for framing checks); Status reports the timeline time.</summary>
        public static string Preview(string shot) => Start(shot, shot, false, 0f);

        static string Start(string shot, string file, bool record, float extraSeconds)
        {
            if (!EditorApplication.isPlaying) return Status = "error: not in play mode";
            Cleanup();
            EditorApplication.isPaused = false;
            _director = TrailerDirector.Begin(shot);
            _file = file;
            _record = record;
            _extra = extraSeconds;
            Status = "staging " + shot;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
            return Status;
        }

        static float _extra;
        static readonly System.Collections.Generic.List<(int frame, string path)> _stills = new System.Collections.Generic.List<(int, string)>();

        /// <summary>Queue PNG stills at timeline seconds (prefix + "_t{sec}.png"), for preview or takes.</summary>
        public static void Stills(string prefix, params float[] seconds)
        {
            _stills.Clear();
            foreach (var s in seconds) _stills.Add((Mathf.RoundToInt(s * 60f), $"{prefix}_t{s:0.0}.png".Replace(',', '.')));
        }

        /// <summary>Saves a PNG of the game view at the given timeline second of the running shot.</summary>
        public static void StillAt(float timelineSeconds, string path)
        {
            _stillFrame = Mathf.RoundToInt(timelineSeconds * 60f);
            _stillPath = path;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) { Status = _recording ? "error: play mode ended while recording" : Status; Cleanup(); return; }
            if (EditorApplication.isPaused) EditorApplication.isPaused = false;   // console error pause must not stall a take
            if (_director == null) { Status = "error: director gone"; Cleanup(); return; }

            if (!_director.Started)
            {
                if (!_director.Ready) return;
                if (_record) BeginRecording();
                else Time.captureFramerate = 60;   // preview runs exactly like a take, just without the encoder
                _director.Go();
                _startFrame = Time.frameCount;
                _frames = Mathf.CeilToInt((_director.RecordSeconds + _extra) * 60f);
                Status = (_record ? "recording " : "previewing ") + _director.Shot;
                return;
            }

            int done = Time.frameCount - _startFrame;
            if (_stillFrame >= 0 && done >= _stillFrame && !string.IsNullOrEmpty(_stillPath))
            {
                ScreenCapture.CaptureScreenshot(_stillPath);
                _stillFrame = -1;
            }
            if (_record)
            {
                Status = $"recording {_director.Shot} {done}/{_frames} t={_director.TimelineTime:F2} {_director.Note}";
                if (done >= _frames)
                {
                    _controller?.StopRecording();
                    _recording = false;
                    Time.captureFramerate = 0;
                    Time.timeScale = 1f;
                    CinematicLook.SilhouettesOn();
                    Status = $"done {_director.Shot} -> {LastFile} frames={done} {_director.Note}";
                    EditorApplication.update -= Tick;
                }
            }
            else
            {
                Status = $"previewing {_director.Shot} t={_director.TimelineTime:F2} {_director.Note}";
                if (done >= _frames) { Time.captureFramerate = 0; Time.timeScale = 1f; CinematicLook.SilhouettesOn(); Status = $"previewed {_director.Shot} frames={done} {_director.Note}"; EditorApplication.update -= Tick; }
            }
            for (int i = 0; i < _stills.Count; i++)
                if (_stills[i].frame >= 0 && done >= _stills[i].frame) { ScreenCapture.CaptureScreenshot(_stills[i].path); _stills[i] = (-1, null); }
        }

        static void BeginRecording()
        {
            Directory.CreateDirectory(OutputDir);
            var settings = ScriptableObject.CreateInstance<RecorderControllerSettings>();
            var movie = ScriptableObject.CreateInstance<MovieRecorderSettings>();
            movie.name = "Trailer " + _file;
            movie.Enabled = true;
            movie.EncoderSettings = new CoreEncoderSettings
            {
                Codec = CoreEncoderSettings.OutputCodec.MP4,
                EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.Custom,
                TargetBitRate = 40f,
                EncodingProfile = CoreEncoderSettings.H264EncodingProfile.High,
                KeyframeDistance = 30,
            };
            movie.CaptureAlpha = false;
            movie.CaptureAudio = true;
            movie.ImageInputSettings = new GameViewInputSettings { OutputWidth = 1920, OutputHeight = 1080 };
            string path = Path.Combine(OutputDir, _file);
            if (File.Exists(path + ".mp4")) File.Delete(path + ".mp4");
            movie.OutputFile = path;
            LastFile = path + ".mp4";

            settings.AddRecorderSettings(movie);
            settings.SetRecordModeToManual();
            settings.FrameRatePlayback = FrameRatePlayback.Constant;
            settings.FrameRate = 60f;
            settings.CapFrameRate = true;
            settings.ExitPlayMode = false;

            _controller = new RecorderController(settings);
            _controller.PrepareRecording();
            _recording = _controller.StartRecording();
            if (!_recording) Status = "error: StartRecording returned false";
        }

        static void Cleanup()
        {
            if (_recording && _controller != null) { try { _controller.StopRecording(); } catch (Exception e) { Debug.LogWarning(e.Message); } }
            _recording = false;
            _controller = null;
            _stillFrame = -1;
            EditorApplication.update -= Tick;
        }

        /// <summary>Stops any take and removes the director (call before leaving Play mode).</summary>
        public static string Abort()
        {
            Cleanup();
            Time.captureFramerate = 0;
            Time.timeScale = 1f;
            CinematicLook.Restore();
            if (TrailerDirector.Instance != null) UnityEngine.Object.Destroy(TrailerDirector.Instance.gameObject);
            return Status = "aborted";
        }
    }
}
