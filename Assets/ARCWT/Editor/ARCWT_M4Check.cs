// Verification suite for the M4 lab-hardening milestone.
//
//   Unity.exe -batchmode -projectPath <project> -executeMethod ARCWT.EditorTools.M4Check.Run
//   (set ARCWT_M4_REPORT to a file path to capture the report; exit code 0 = all passed)
//
// Runs in PLAY MODE - batch mode still allows play mode, it only disables XR - so the real
// Unity lifecycle (Awake/OnEnable/Update, event subscription, component destruction) is
// exercised rather than simulated. That distinction is not academic: the first version of this
// suite wired its fixture after AddComponent had already run OnEnable, and every teaching
// assertion failed because the controller had subscribed to nothing.
//
// What it does NOT cover: anything that needs real hardware. No passthrough, no physical
// registration accuracy, no controller ergonomics, no pen tracking.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using ARCWT.App;
using ARCWT.Teaching;
using ARCWT.XR;
using UnityEditor;
using UnityEngine;

namespace ARCWT.EditorTools
{
    public static class M4Check
    {
        static readonly List<string> Report = new List<string>();
        static int passed, failed;
        static IEnumerator<object> run;
        static bool started;

        // ---- entry point ----------------------------------------------------------------

        public static void Run()
        {
            EditorApplication.update += Pump;
            Debug.Log("[M4] armed");
        }

        static void Pump()
        {
            if (!started)
            {
                if (EditorApplication.isCompiling || EditorApplication.isUpdating) return;
                started = true;
                EditorApplication.EnterPlaymode();
                return;
            }

            if (!EditorApplication.isPlaying) return;

            run ??= Body();
            bool more;
            try { more = run.MoveNext(); }
            catch (Exception e)
            {
                Fail("suite", "threw " + e);
                more = false;
            }
            if (more) return;

            EditorApplication.update -= Pump;
            Finish();
        }

        static void Finish()
        {
            var sb = new StringBuilder();
            sb.AppendLine($"M4 verification: {passed} passed, {failed} failed");
            sb.AppendLine();
            foreach (var line in Report) sb.AppendLine(line);

            var path = Environment.GetEnvironmentVariable("ARCWT_M4_REPORT");
            if (!string.IsNullOrEmpty(path))
            {
                try { File.WriteAllText(path, sb.ToString()); } catch { }
            }
            Debug.Log("[M4]\n" + sb);
            EditorApplication.Exit(failed == 0 ? 0 : 1);
        }

        // ---- assertions ------------------------------------------------------------------

        static void Ok(string group, string what) { passed++; Report.Add($"PASS [{group}] {what}"); }

        static void Fail(string group, string what)
        {
            failed++;
            Report.Add($"FAIL [{group}] {what}");
            Debug.LogError($"[M4] FAIL [{group}] {what}");
        }

        static void Check(string group, string what, bool condition)
        {
            if (condition) Ok(group, what); else Fail(group, what);
        }

        static void Equal<T>(string group, string what, T expected, T actual)
        {
            if (EqualityComparer<T>.Default.Equals(expected, actual)) Ok(group, $"{what} == {expected}");
            else Fail(group, $"{what}: expected {expected}, got {actual}");
        }

        // ---- reflection helpers -----------------------------------------------------------

        static void SetField(object target, string field, object value)
        {
            var f = target.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)
                    ?? target.GetType().GetField(field, BindingFlags.Public | BindingFlags.Instance);
            if (f == null) throw new Exception($"no field '{field}' on {target.GetType().Name}");
            f.SetValue(target, value);
        }

        static T GetField<T>(object target, string field)
        {
            var f = target.GetType().GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)
                    ?? target.GetType().GetField(field, BindingFlags.Public | BindingFlags.Instance);
            return (T)f.GetValue(target);
        }

        // ---- fixture ----------------------------------------------------------------------

        sealed class Fixture
        {
            public GameObject Root;
            public PaperSurface Paper;
            public CharacterPlacement Placement;
            public StrokeRecorder Recorder;
            public TeachingController Controller;
            public FakeSource Source;
        }

        /// <summary>A scripted writing source, so attempts are exact and repeatable.</summary>
        sealed class FakeSource : MonoBehaviour, IWritingInputSource
        {
            public string SourceName => "Fake (test)";
            public WritingInputFidelity FidelityValue = WritingInputFidelity.ProxyPointer;
            public WritingInputFidelity Fidelity => FidelityValue;
            public bool IsWriting => false;
            public bool HasValidPoint => false;
            public Vector2 NormalizedPoint => Vector2.zero;
            public event Action<Vector2> PointerDown;
            public event Action<Vector2> PointerMoved;
            public event Action PointerUp;
            public void Touch() { PointerDown?.Invoke(Vector2.zero); PointerMoved?.Invoke(Vector2.zero); PointerUp?.Invoke(); }
        }

        static Fixture NewFixture(string glyph)
        {
            var root = new GameObject("M4Fixture");
            // Built inactive on purpose: AddComponent on a live object runs Awake/OnEnable
            // immediately, and TeachingController subscribes to its recorder in OnEnable. Wiring
            // the fields afterwards would leave it subscribed to nothing.
            root.SetActive(false);

            var paperGo = new GameObject("Paper");
            paperGo.transform.SetParent(root.transform, false);
            var paper = paperGo.AddComponent<PaperSurface>();
            paper.SetSize(0.210f, 0.297f);

            var placement = paperGo.AddComponent<CharacterPlacement>();

            var recorder = root.AddComponent<StrokeRecorder>();
            var source = root.AddComponent<FakeSource>();
            recorder.SetInputSource(source);

            var controller = root.AddComponent<TeachingController>();
            SetField(controller, "placement", placement);
            SetField(controller, "recorder", recorder);
            SetField(controller, "glyph", glyph);
            SetField(controller, "watchSecondsPerStroke", 0f);   // deterministic: Watch ends at once
            SetField(controller, "feedbackHoldSeconds", 0f);

            // Everything is wired, so lifecycle may now run and the subscriptions will stick.
            root.SetActive(true);
            controller.LoadCharacter(glyph);

            return new Fixture
            {
                Root = root, Paper = paper, Placement = placement,
                Recorder = recorder, Controller = controller, Source = source
            };
        }

        /// <summary>
        /// The target stroke traced exactly, in normalized PAPER coordinates.
        ///
        /// Densified to ~32 samples rather than replaying the authored control points: a real
        /// recorder samples continuously, and some authored strokes (永's opening 点 has three
        /// points) are shorter than StrokeTolerances.minPointCount, which would make a faithful
        /// trace fail for a reason no learner could ever hit.
        /// </summary>
        static List<Vector2> PerfectStroke(Fixture f)
        {
            var points = new List<Vector2>();
            var stroke = f.Controller.CurrentStroke;
            if (stroke == null || stroke.PointCount < 2) return points;

            const int samples = 32;
            var source = stroke.Points;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)(samples - 1) * (source.Count - 1);
                int whole = Mathf.Min(Mathf.FloorToInt(t), source.Count - 2);
                var p = Vector2.Lerp(source[whole], source[whole + 1], t - whole);
                points.Add(f.Placement.CharacterToPaper(p));
            }
            return points;
        }

        static List<Vector2> WrongStroke()
        {
            // Far from any target, in the corner: fails on start/end distance.
            var points = new List<Vector2>();
            for (int i = 0; i < 8; i++) points.Add(new Vector2(0.02f + i * 0.001f, 0.02f));
            return points;
        }

        static void Advance(Fixture f)
        {
            // Watch auto-advances on the controller's own Update; with the duration set to 0 a
            // single frame is enough.
            var update = typeof(TeachingController).GetMethod("Update", BindingFlags.NonPublic | BindingFlags.Instance);
            update.Invoke(f.Controller, null);
        }

        // ---- the suite ---------------------------------------------------------------------

        static IEnumerator<object> Body()
        {
            yield return null;   // let play mode settle

            TeachingEvents();
            yield return null;

            ReplayGuidance();
            yield return null;

            Fidelity();
            yield return null;

            Audio();
            yield return null;

            LabControls();
            yield return null;

            Calibration();
            yield return null;

            Panel();
            yield return null;

            TeachingRegression();
            yield return null;
        }

        // A. events ---------------------------------------------------------------------------

        static void TeachingEvents()
        {
            const string g = "A. teaching events";
            var f = NewFixture(BuiltInCharacterLibrary.Yong);

            var records = new List<AttemptRecord>();
            int completed = 0;
            f.Controller.AttemptEvaluated += records.Add;
            f.Controller.CharacterCompleted += _ => completed++;

            // Watch must ignore input entirely.
            Equal(g, "starts in Watch", TeachingPhase.Watch, f.Controller.Phase);
            f.Recorder.SubmitTrajectory(PerfectStroke(f));
            Check(g, "attempt during Watch raises no event", records.Count == 0);

            Advance(f);
            Equal(g, "Watch auto-advances to Trace", TeachingPhase.Trace, f.Controller.Phase);

            // A passing Trace attempt: event fires once, describing the attempt as made.
            f.Recorder.SubmitTrajectory(PerfectStroke(f));
            Check(g, "one event per evaluated attempt", records.Count == 1);
            if (records.Count == 1)
            {
                var r = records[0];
                Check(g, "record says PASS", r.Passed);
                Equal(g, "record keeps pre-transition phase", TeachingPhase.Trace, r.Phase);
                Equal(g, "record keeps stroke index", 0, r.StrokeIndex);
                Equal(g, "record carries stroke count", 5, r.StrokeCount);
                Equal(g, "record carries glyph", BuiltInCharacterLibrary.Yong, r.Glyph);
                Equal(g, "record carries fidelity", WritingInputFidelity.ProxyPointer, r.Fidelity);
                Equal(g, "record stroke number is 1-based", 1, r.StrokeNumber);
            }
            Equal(g, "controller moved on to Write", TeachingPhase.Write, f.Controller.Phase);

            // A failing attempt also raises exactly one event.
            records.Clear();
            f.Recorder.SubmitTrajectory(WrongStroke());
            Check(g, "failed attempt raises one event", records.Count == 1);
            if (records.Count == 1) Check(g, "record says RETRY", !records[0].Passed);
            Equal(g, "failure keeps the phase", TeachingPhase.Write, f.Controller.Phase);

            // Drive the whole character to completion.
            records.Clear();
            for (int stroke = 0; stroke < 5; stroke++)
            {
                if (f.Controller.Phase == TeachingPhase.Complete) break;
                Advance(f);
                if (f.Controller.Phase == TeachingPhase.Trace) f.Recorder.SubmitTrajectory(PerfectStroke(f));
                if (f.Controller.Phase == TeachingPhase.Write) f.Recorder.SubmitTrajectory(PerfectStroke(f));
            }
            Equal(g, "character completes", TeachingPhase.Complete, f.Controller.Phase);
            Equal(g, "CharacterCompleted raised once", 1, completed);

            // After completion input is ignored again.
            int before = records.Count;
            f.Recorder.SubmitTrajectory(PerfectStroke(f));
            Check(g, "attempt after Complete raises no event", records.Count == before);

            UnityEngine.Object.DestroyImmediate(f.Root);
        }

        // B. replay ----------------------------------------------------------------------------

        static void ReplayGuidance()
        {
            const string g = "B. replay guidance";
            var f = NewFixture(BuiltInCharacterLibrary.Mu);

            Advance(f);
            f.Recorder.SubmitTrajectory(PerfectStroke(f));      // Trace pass -> Write
            Equal(g, "in Write before replay", TeachingPhase.Write, f.Controller.Phase);
            Equal(g, "on stroke 0", 0, f.Controller.CurrentStrokeIndex);

            f.Controller.ReplayGuidance();
            Equal(g, "replay returns to Watch", TeachingPhase.Watch, f.Controller.Phase);
            Equal(g, "replay keeps the same stroke", 0, f.Controller.CurrentStrokeIndex);
            Equal(g, "replay clears the verdict", AttemptOutcome.None, f.Controller.LastOutcome);

            // From Trace as well.
            Advance(f);
            Equal(g, "back to Trace", TeachingPhase.Trace, f.Controller.Phase);
            f.Controller.ReplayGuidance();
            Equal(g, "replay from Trace returns to Watch", TeachingPhase.Watch, f.Controller.Phase);

            // Complete the character, then confirm replay is inert.
            for (int i = 0; i < 20 && f.Controller.Phase != TeachingPhase.Complete; i++)
            {
                Advance(f);
                f.Recorder.SubmitTrajectory(PerfectStroke(f));
            }
            Equal(g, "character complete", TeachingPhase.Complete, f.Controller.Phase);
            f.Controller.ReplayGuidance();
            Equal(g, "replay is a no-op once complete", TeachingPhase.Complete, f.Controller.Phase);

            UnityEngine.Object.DestroyImmediate(f.Root);
        }

        // C. fidelity honesty --------------------------------------------------------------------

        static void Fidelity()
        {
            const string g = "C. input fidelity";
            var f = NewFixture(BuiltInCharacterLibrary.Yi);

            Equal(g, "controller reports proxy", WritingInputFidelity.ProxyPointer, f.Controller.InputFidelity);
            Check(g, "no physical pen tracking is claimed", !f.Controller.HasPhysicalPenTracking);

            var host = new GameObject("Sources");
            var mouse = host.AddComponent<MouseWritingInputSource>();
            var xr = host.AddComponent<XrWritingInputSource>();
            Equal(g, "mouse source is a proxy", WritingInputFidelity.ProxyPointer, mouse.Fidelity);
            Equal(g, "XR controller source is a proxy", WritingInputFidelity.ProxyPointer, xr.Fidelity);
            Check(g, "XR source name says proxy", xr.SourceName.ToLowerInvariant().Contains("proxy"));

            var routerGo = new GameObject("Router");
            var router = routerGo.AddComponent<WritingInputRouter>();
            SetField(router, "xrSourceBehaviour", xr);
            SetField(router, "pcSourceBehaviour", mouse);
            Check(g, "router label denies pen tracking",
                  router.InputModeLabel.ToLowerInvariant().Contains("not pen tracking"));

            UnityEngine.Object.DestroyImmediate(routerGo);
            UnityEngine.Object.DestroyImmediate(host);
            UnityEngine.Object.DestroyImmediate(f.Root);
        }

        // D. audio ---------------------------------------------------------------------------

        static void Audio()
        {
            const string g = "D. audio feedback";
            var f = NewFixture(BuiltInCharacterLibrary.Shi);

            var audio = f.Root.AddComponent<AudioFeedback>();
            SetField(audio, "controller", f.Controller);
            SetField(audio, "minSecondsBetweenCues", 0f);   // determinism, not debounce, under test here
            audio.enabled = false;
            audio.enabled = true;                            // force OnEnable with the wiring in place

            Advance(f);
            f.Recorder.SubmitTrajectory(PerfectStroke(f));
            Equal(g, "pass plays the pass cue", "pass", audio.LastCue);
            Equal(g, "one cue for one pass", 1, audio.CueCount);

            f.Recorder.SubmitTrajectory(WrongStroke());
            Equal(g, "failure plays the retry cue", "retry", audio.LastCue);
            Equal(g, "one cue for one failure", 2, audio.CueCount);

            // Complete the character: expect exactly one extra completion cue on top of the
            // pass cue for the final stroke.
            int before = audio.CueCount;
            for (int i = 0; i < 20 && f.Controller.Phase != TeachingPhase.Complete; i++)
            {
                Advance(f);
                f.Recorder.SubmitTrajectory(PerfectStroke(f));
            }
            Equal(g, "completion cue is the last one", "character-complete", audio.LastCue);
            Check(g, "completion adds cues but does not spam", audio.CueCount > before && audio.CueCount < before + 12);

            // Calibration cue travels over the static event.
            int beforeCalibration = audio.CueCount;
            PaperCalibrationStatus.RaiseCalibrationSucceeded(new Vector2(0.21f, 0.297f));
            Equal(g, "calibration plays its own cue", "calibrated", audio.LastCue);
            Equal(g, "calibration adds exactly one cue", beforeCalibration + 1, audio.CueCount);

            // Debounce: the window is armed by the cue that opens it, so the interval has to be
            // set before the first of the pair, not between them.
            SetField(audio, "minSecondsBetweenCues", 5f);
            PaperCalibrationStatus.RaiseCalibrationSucceeded(new Vector2(0.21f, 0.297f));
            int beforeRepeat = audio.CueCount;
            PaperCalibrationStatus.RaiseCalibrationSucceeded(new Vector2(0.21f, 0.297f));
            Equal(g, "repeat inside the debounce window is dropped", beforeRepeat, audio.CueCount);

            // Master switch.
            audio.AudioEnabled = false;
            SetField(audio, "minSecondsBetweenCues", 0f);
            int beforeOff = audio.CueCount;
            PaperCalibrationStatus.RaiseCalibrationSucceeded(new Vector2(0.21f, 0.297f));
            Equal(g, "disabled audio plays nothing", beforeOff, audio.CueCount);

            // Unsubscription: a destroyed component must not keep receiving the static event.
            audio.AudioEnabled = true;
            UnityEngine.Object.DestroyImmediate(audio);
            PaperCalibrationStatus.RaiseCalibrationSucceeded(new Vector2(0.21f, 0.297f));
            Ok(g, "static calibration event after destroy does not throw");

            UnityEngine.Object.DestroyImmediate(f.Root);
        }

        // E. controller bindings ----------------------------------------------------------------

        static void LabControls()
        {
            const string g = "E. lab controls";
            var f = NewFixture(BuiltInCharacterLibrary.Mu);

            var calibratorGo = new GameObject("Calibrator");
            var calibrator = calibratorGo.AddComponent<PaperCalibrator>();
            SetField(calibrator, "paper", f.Paper);

            var controls = f.Root.AddComponent<XrLabControls>();
            controls.Configure(calibrator, f.Controller);

            Advance(f);
            f.Recorder.SubmitTrajectory(PerfectStroke(f));
            Equal(g, "in Write", TeachingPhase.Write, f.Controller.Phase);

            // Replay via the new right-stick binding.
            controls.ProcessButtons(false, false, false, false, replayGuidance: true);
            Equal(g, "stick click replays guidance", TeachingPhase.Watch, f.Controller.Phase);
            Equal(g, "replay keeps the stroke", 0, f.Controller.CurrentStrokeIndex);

            // Holding must not repeat: advance to Trace, hold the same button, stay in Trace.
            Advance(f);
            Equal(g, "advanced to Trace", TeachingPhase.Trace, f.Controller.Phase);
            controls.ProcessButtons(false, false, false, false, replayGuidance: true);
            Equal(g, "held stick does not retrigger", TeachingPhase.Trace, f.Controller.Phase);

            // Release then press again -> fires.
            controls.ProcessButtons(false, false, false, false, replayGuidance: false);
            controls.ProcessButtons(false, false, false, false, replayGuidance: true);
            Equal(g, "press after release replays again", TeachingPhase.Watch, f.Controller.Phase);

            // Mid-calibration the teaching buttons are inert.
            controls.ProcessButtons(false, false, false, false, replayGuidance: false);
            calibrator.StartCalibration();
            Check(g, "calibration is running", calibrator.IsCalibrating);
            Advance(f);
            var phaseBefore = f.Controller.Phase;
            controls.ProcessButtons(false, true, false, false, replayGuidance: true);
            Equal(g, "replay ignored during calibration", phaseBefore, f.Controller.Phase);

            // Character stepping still works after calibration ends.
            calibrator.CancelCalibration();
            string glyphBefore = f.Controller.Glyph;
            controls.ProcessButtons(false, false, false, true);
            Check(g, "Y steps to the next character", f.Controller.Glyph != glyphBefore);

            UnityEngine.Object.DestroyImmediate(calibratorGo);
            UnityEngine.Object.DestroyImmediate(f.Root);
        }

        // F. calibration safety ------------------------------------------------------------------

        static void Calibration()
        {
            const string g = "F. calibration";
            var f = NewFixture(BuiltInCharacterLibrary.Yi);

            var go = new GameObject("Calibrator");
            var calibrator = go.AddComponent<PaperCalibrator>();
            SetField(calibrator, "paper", f.Paper);

            var sourceGo = new GameObject("XrSource");
            var writing = sourceGo.AddComponent<XrWritingInputSource>();
            SetField(calibrator, "writingSource", writing);

            // A clean rectangle: 0.30 wide, 0.20 tall.
            var tl = new Vector3(0f, 1f, 0f);
            var tr = new Vector3(0.30f, 1f, 0f);
            var bl = new Vector3(0f, 1f, 0.20f);

            var result = calibrator.CalibrateFrom(tl, tr, bl);
            Check(g, "valid corners solve", result.Success);
            Check(g, "width is measured", Mathf.Abs(result.WidthMeters - 0.30f) < 0.001f);
            Check(g, "height is measured", Mathf.Abs(result.HeightMeters - 0.20f) < 0.001f);
            Check(g, "paper takes the measured width", Mathf.Abs(f.Paper.WidthMeters - 0.30f) < 0.001f);
            Check(g, "status is published", PaperCalibrationStatus.Calibrated);

            // A degenerate solve must not destroy the good calibration.
            float keptWidth = f.Paper.WidthMeters;
            float keptHeight = f.Paper.HeightMeters;
            var bad = calibrator.CalibrateFrom(tl, tl, tl);
            Check(g, "degenerate corners are rejected", !bad.Success);
            Check(g, "previous width survives a failure", Mathf.Approximately(keptWidth, f.Paper.WidthMeters));
            Check(g, "previous height survives a failure", Mathf.Approximately(keptHeight, f.Paper.HeightMeters));
            Check(g, "failure explains itself", !string.IsNullOrEmpty(PaperCalibrator.Describe(bad.Error)));
            Equal(g, "failure restarts at the first corner", CalibrationStep.CaptureTopLeft, calibrator.Step);

            // Writing is suppressed while capturing, and stays suppressed until release.
            calibrator.StartCalibration();
            Check(g, "writing suppressed when calibration starts", writing.SuppressWriting);
            calibrator.Capture(tl);
            calibrator.Capture(tr);
            calibrator.Capture(bl);
            Equal(g, "three corners complete the solve", CalibrationStep.Calibrated, calibrator.Step);
            Check(g, "still suppressed until the trigger is released",
                  GetField<bool>(calibrator, "suppressUntilRelease"));

            UnityEngine.Object.DestroyImmediate(sourceGo);
            UnityEngine.Object.DestroyImmediate(go);
            UnityEngine.Object.DestroyImmediate(f.Root);
        }

        // G. status panel ---------------------------------------------------------------------

        static void Panel()
        {
            const string g = "G. status panel";
            var f = NewFixture(BuiltInCharacterLibrary.Yong);

            var panel = f.Root.AddComponent<LabStatusPanel>();
            SetField(panel, "controller", f.Controller);
            SetField(panel, "paper", f.Paper);
            SetField(panel, "showInPcMode", true);
            panel.Refresh();

            var text = panel.CurrentText ?? string.Empty;
            Check(g, "panel renders text", text.Length > 0);
            Check(g, "panel states the input mode", text.Contains("Input:"));
            Check(g, "panel denies pen tracking", text.ToLowerInvariant().Contains("not pen tracking"));
            Check(g, "panel shows calibration", text.Contains("Calibration:"));
            Check(g, "panel shows the stroke counter", text.Contains("Stroke "));
            Check(g, "panel lists the replay control", text.ToLowerInvariant().Contains("replay"));

            // Chinese glyph handling: either the hanzi renders, or the panel says it cannot and
            // falls back to pinyin. What it must never do is emit an unrenderable glyph.
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            bool fontHasHanzi = font != null && font.HasCharacter('永');
            if (fontHasHanzi)
            {
                Check(g, "hanzi shown when the font supports it", text.Contains("永"));
            }
            else
            {
                Check(g, "unsupported hanzi is not emitted", !text.Contains("永"));
                Check(g, "fallback names the pinyin", text.Contains("yong") || text.Contains("yǒng"));
                Check(g, "fallback explains itself", text.ToLowerInvariant().Contains("not in headset font"));
            }
            Report.Add($"INFO [{g}] LegacyRuntime.ttf HasCharacter('永') = {fontHasHanzi}");

            // Which branch this desktop takes depends on the desktop's font. Exercise the
            // fallback machinery directly so it is covered either way - on the Quest the answer
            // may well differ, and that is exactly the case the fallback exists for.
            var renderable = typeof(LabStatusPanel).GetMethod("Renderable",
                BindingFlags.NonPublic | BindingFlags.Instance);
            var fold = typeof(LabStatusPanel).GetMethod("Fold",
                BindingFlags.NonPublic | BindingFlags.Static);

            // Font.HasCharacter is optimistic for a DYNAMIC font: it may answer true because the
            // engine can fall back to an OS font, so it cannot be relied on as a hard gate. The
            // guarantee that actually matters is therefore the one asserted here - pinyin and
            // meaning are on the panel in BOTH branches, so the lesson stays readable even if
            // the hanzi comes out as an empty box on the headset.
            Check(g, "pinyin is always shown", text.Contains("yong") || text.Contains("yǒng"));
            Check(g, "meaning is always shown", text.Contains("forever"));
            Report.Add($"INFO [{g}] HasCharacter('\\uE000') = " +
                       $"{(bool)renderable.Invoke(panel, new object[] { "" })} " +
                       "(true means the font engine reports OS fallback coverage)");
            Check(g, "Renderable accepts plain ASCII",
                  (bool)renderable.Invoke(panel, new object[] { "yong" }));
            Equal(g, "Fold strips pinyin tone marks", "yong", (string)fold.Invoke(null, new object[] { "yǒng" }));
            Equal(g, "Fold leaves ASCII alone", "wood", (string)fold.Invoke(null, new object[] { "wood" }));

            UnityEngine.Object.DestroyImmediate(f.Root);
        }

        // H. existing teaching behaviour -----------------------------------------------------

        static void TeachingRegression()
        {
            const string g = "H. teaching regression";
            var f = NewFixture(BuiltInCharacterLibrary.Yong);

            Equal(g, "永 has five strokes", 5, f.Controller.StrokeCount);

            Advance(f);
            Equal(g, "Watch -> Trace", TeachingPhase.Trace, f.Controller.Phase);
            f.Recorder.SubmitTrajectory(PerfectStroke(f));
            Equal(g, "Trace pass -> Write", TeachingPhase.Write, f.Controller.Phase);
            Equal(g, "same stroke through Trace and Write", 0, f.Controller.CurrentStrokeIndex);

            f.Recorder.SubmitTrajectory(PerfectStroke(f));
            Equal(g, "Write pass -> next stroke", 1, f.Controller.CurrentStrokeIndex);
            Equal(g, "next stroke starts at Watch", TeachingPhase.Watch, f.Controller.Phase);

            // A wrong stroke keeps the learner where they are.
            Advance(f);
            f.Recorder.SubmitTrajectory(WrongStroke());
            Equal(g, "failure stays on the stroke", 1, f.Controller.CurrentStrokeIndex);
            Equal(g, "failure stays in Trace", TeachingPhase.Trace, f.Controller.Phase);
            Equal(g, "failure is reported", AttemptOutcome.Failed, f.Controller.LastOutcome);

            // Switching character resets the lesson safely.
            f.Controller.LoadCharacter(BuiltInCharacterLibrary.Da);
            Equal(g, "character switch resets the stroke", 0, f.Controller.CurrentStrokeIndex);
            Equal(g, "character switch resets the phase", TeachingPhase.Watch, f.Controller.Phase);
            Equal(g, "character switch clears the verdict", AttemptOutcome.None, f.Controller.LastOutcome);
            Equal(g, "大 has three strokes", 3, f.Controller.StrokeCount);

            // Arbitrary paper keeps the character square in metres.
            f.Paper.SetSize(0.50f, 0.15f);
            float side = f.Placement.SideMeters;
            Check(g, "character box follows the shorter side",
                  Mathf.Abs(side - 0.8f * 0.15f) < 1e-4f);
            var centre = f.Placement.CharacterToPaper(new Vector2(0.5f, 0.5f));
            Check(g, "character stays centred on odd paper",
                  Mathf.Abs(centre.x - 0.5f) < 1e-4f && Mathf.Abs(centre.y - 0.5f) < 1e-4f);

            UnityEngine.Object.DestroyImmediate(f.Root);
        }
    }
}
