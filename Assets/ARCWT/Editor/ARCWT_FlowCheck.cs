// Play-mode checks for the guided lesson flow (group M of the M4 suite).
//
// Drives the real LessonFlow, cards and spatial buttons with a scripted pointer, in PC
// development mode (batch editor), so the paper counts as anchored. Calibration requests are
// checked against a real PaperCalibrator. Nothing here needs a headset.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using ARCWT.App;
using ARCWT.Teaching;
using ARCWT.XR;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ARCWT.EditorTools
{
    public static class FlowCheck
    {
        sealed class FakeSource : MonoBehaviour, IWritingInputSource
        {
            public string SourceName => "Fake (flow test)";
            public WritingInputFidelity Fidelity => WritingInputFidelity.ProxyPointer;
            public bool IsWriting => false;
            public bool HasValidPoint => false;
            public Vector2 NormalizedPoint => Vector2.zero;
            public event Action<Vector2> PointerDown;
            public event Action<Vector2> PointerMoved;
            public event Action PointerUp;
            public void Press(Vector2 p) => PointerDown?.Invoke(p);
            public void Move(Vector2 p) => PointerMoved?.Invoke(p);
            public void Release() => PointerUp?.Invoke();
        }

        /// <summary>A pointer that aims a ray at a chosen world point.</summary>
        sealed class ScriptedPointer : IUiPointerSource
        {
            public Vector3 Origin, Target;
            public bool Aim, Held;
            public Vector3? Tip;
            public string Name => "Scripted";
            public bool TryGetRay(out Ray ray) { ray = new Ray(Origin, (Target - Origin).normalized); return Aim; }
            public bool TryGetTip(out Vector3 tip) { tip = Tip ?? default; return Tip.HasValue; }
            public bool SelectHeld => Held;
            public void Pulse(float amplitude, float seconds) { }
        }

        static void Call(object target, string method) =>
            target.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
                .Invoke(target, null);

        static void Set(object target, string field, object value) =>
            target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

        static void Frame(LessonFlow flow)
        {
            Call(flow, "Update");
            Call(flow, "LateUpdate");
        }

        static SpatialButton FindButton(RectTransform root, string name) =>
            root == null ? null : root.GetComponentsInChildren<SpatialButton>(true).FirstOrDefault(b => b.name == name);

        static List<Vector2> Perfect(TeachingController c)
        {
            var points = new List<Vector2>();
            foreach (var p in StrokeEvaluator.Resample(c.CurrentStroke.Points, 32))
                points.Add(c.Placement.CharacterToPaper(p));
            return points;
        }

        public static void Run(Action<string, bool> check)
        {
            CatalogChecks(check);
            CoachChecks(check);
            PivotChecks(check);
            FlowChecks(check);
            CalibratorRequestChecks(check);
        }

        static void CatalogChecks(Action<string, bool> check)
        {
            var library = new BuiltInCharacterLibrary();
            check("every lesson glyph exists in the library",
                LessonCatalog.All.All(l => l.Characters.All(c => library.TryGet(c.Glyph, out _))));
            check("lessons start with a pictograph, not a challenge",
                LessonCatalog.All.All(l => l.Count == 1 || !l.Characters[0].IsChallenge));
            check("every lesson has line art and a story per character",
                LessonCatalog.All.All(l => l.Picture.Count > 0 && l.Characters.All(c => !string.IsNullOrEmpty(c.Story))));
            var tex = StrokeArt.Glyph(library.TryGet("木", out var mu) ? mu : null, 2, 128);
            check("glyph art renders from stroke data", tex != null && tex.width == 128);
            check("glyph art is cached", ReferenceEquals(tex, StrokeArt.Glyph(mu, 2, 128)));
            LessonCatalog.TryGet("dog", out var dog);
            check("pictogram renders", StrokeArt.Pictogram(dog, 96) != null);
        }

        static void CoachChecks(Action<string, bool> check)
        {
            var library = new BuiltInCharacterLibrary();
            library.TryGet("十", out var shi);
            var target = shi.Strokes[0].Points;
            var shifted = StrokeEvaluator.Resample(target, 32).Select(p => p + new Vector2(0f, 0.3f)).ToList();
            var result = StrokeEvaluator.Evaluate(target, shifted, new StrokeTolerances());
            check("shifted attempt is classified as a start problem", result.Issue == StrokeIssue.StartTooFar);
            check("coach names the green start dot", CoachScript.Tip(result, TeachingPhase.Trace).Contains("green dot"));
            check("coach offers replay after repeated misses", CoachScript.Tip(result, TeachingPhase.Trace, 3).Contains("Replay"));
            check("stroke names are translated", CoachScript.DescribeStroke(shi.Strokes[1]) == "shù · vertical");
            check("stars reward fewer misses", CoachScript.Stars(4, 0) == 3 && CoachScript.Stars(4, 3) == 2 && CoachScript.Stars(4, 9) == 1);
        }

        static void PivotChecks(Action<string, bool> check)
        {
            var tip = new Vector3(0.01f, -0.08f, 0.02f);
            var pivot = new Vector3(0.3f, 0.8f, -0.2f);
            var positions = new List<Vector3>();
            var rotations = new List<Quaternion>();
            for (int i = 0; i < 60; i++)
            {
                var q = Quaternion.Euler(Mathf.Sin(i * 0.37f) * 30f, i * 6f, Mathf.Cos(i * 0.23f) * 25f);
                rotations.Add(q);
                positions.Add(pivot - q * tip);
            }
            var solved = PivotCalibration.Solve(positions, rotations);
            check("pivot calibration recovers the controller tip within 1 mm",
                solved.Success && (solved.TipLocal - tip).magnitude < 0.001f && solved.RmsMeters < 0.001f);
            var still = PivotCalibration.Solve(Enumerable.Repeat(positions[0], 40).ToList(),
                Enumerable.Repeat(rotations[0], 40).ToList());
            check("pivot calibration rejects an untilted controller", !still.Success);
        }

        static void FlowChecks(Action<string, bool> check)
        {
            // Only this fixture's flow may own the spatial buttons.
            foreach (var other in Object.FindObjectsByType<LessonFlow>(FindObjectsInactive.Exclude)) other.enabled = false;
            var root = new GameObject("Flow fixture");
            root.SetActive(false);
            var paperGo = new GameObject("Paper");
            paperGo.transform.SetParent(root.transform, false);
            paperGo.transform.position = new Vector3(0f, 0.75f, 0.45f);
            paperGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            var paper = paperGo.AddComponent<PaperSurface>();
            paper.SetSize(0.21f, 0.297f);
            var placement = paperGo.AddComponent<CharacterPlacement>();
            var recorder = root.AddComponent<StrokeRecorder>();
            var source = root.AddComponent<FakeSource>();
            recorder.SetInputSource(source);
            var controller = root.AddComponent<TeachingController>();
            Set(controller, "placement", placement);
            Set(controller, "recorder", recorder);
            Set(controller, "watchSecondsPerStroke", 0f);
            Set(controller, "feedbackHoldSeconds", 0f);
            var flow = root.AddComponent<LessonFlow>();
            Set(flow, "controller", controller);
            var camGo = new GameObject("Flow camera");
            var cam = camGo.AddComponent<Camera>();
            camGo.transform.position = new Vector3(0f, 1.2f, 0f);
            camGo.transform.rotation = Quaternion.LookRotation(new Vector3(0f, -0.4f, 1f));
            var pointer = new ScriptedPointer();
            UiPointer.Register(pointer);
            root.SetActive(true);

            try
            {
                Frame(flow);
                check("flow starts at the picture gallery", flow.Session.Step == GuidedStep.ChooseLesson);
                check("writing is paused while choosing", recorder.Paused);
                source.Press(new Vector2(0.5f, 0.5f));
                check("a press on the paper while choosing records nothing", !recorder.IsRecording);
                source.Release();
                check("gallery board is built and visible", flow.Board.Root != null && flow.Board.Root.gameObject.activeSelf);
                var treeCard = FindButton(flow.Board.Root, "Card tree");
                check("gallery offers the tree lesson", treeCard != null);
                check("gallery has 12 cards (11 lessons + surprise)",
                    flow.Board.Root.GetComponentsInChildren<SpatialButton>(true).Count(b => b.name.StartsWith("Card ")) == 12);

                // Point at the tree card with the scripted ray and pull the trigger.
                pointer.Origin = cam.transform.position;
                pointer.Target = treeCard.transform.position;
                pointer.Aim = true;
                Frame(flow);
                check("ray hover highlights the card", treeCard.IsHovered);
                pointer.Held = true;
                Frame(flow);
                pointer.Held = false;
                pointer.Aim = false;
                Frame(flow);
                check("ray + trigger chooses the lesson", flow.Session.Lesson != null && flow.Session.Lesson.Id == "tree");
                check("desk paper goes straight to learning in PC mode", flow.Session.Step == GuidedStep.Learn);
                check("controller loads the lesson's first character", controller.Glyph == "木");
                check("lesson becomes the X/Y playlist", controller.Playlist != null && controller.Playlist.Contains("林"));
                check("writing resumes for learning", !recorder.Paused);

                Frame(flow);
                Frame(flow);
                var pt = paper.transform;
                var n = pt.TransformDirection(new Vector3(0, 0, paper.VisibleFaceLocalZ)).normalized;
                var right = Vector3.Cross(n, pt.up).normalized;
                check("picture card stands beyond the top edge",
                    Vector3.Dot(flow.Picture.Root.position - pt.position, pt.up) > paper.HeightMeters * 0.5f);
                check("picture card rises off the desk", Vector3.Dot(flow.Picture.Root.position - pt.position, n) > 0.02f);
                check("coach card sits left of the sheet for a right-handed writer",
                    Vector3.Dot(flow.Coach.Root.position - pt.position, right) < -paper.WidthMeters * 0.5f);
                check("coach card faces the learner side",
                    Vector3.Dot(-flow.Coach.Root.forward, n) > 0.3f);

                // Complete the character with perfect strokes through the real recorder path.
                int guard = 0;
                while (!controller.IsComplete && guard++ < 40)
                {
                    Call(controller, "Update");   // Watch -> Trace (zero watch time)
                    if (controller.Phase == TeachingPhase.Trace || controller.Phase == TeachingPhase.Write)
                        controller.SubmitStroke(Perfect(controller));
                    Frame(flow);
                    if (guard == 1) check("coach shows a verdict after an attempt", flow.Coach.VerdictVisible);
                }
                Frame(flow);
                check("finishing the character celebrates", flow.Session.Step == GuidedStep.Celebrate);
                check("no misses earns three stars", flow.Session.BestStars("木") == 3);
                check("celebration view is shown", flow.Picture.Root.Find("Celebrate").gameObject.activeSelf);
                check("writing pauses during the celebration", recorder.Paused);

                var next = FindButton(flow.Picture.Root, "Next");
                next.OnClick();
                Frame(flow);
                check("Next moves to the second character", flow.Session.Step == GuidedStep.Learn && controller.Glyph == "林");

                controller.StepCharacter(+1);
                Frame(flow);
                check("Y/next on the controller keeps the session in step", flow.Session.Character.Glyph == "森");
                controller.StepCharacter(+1);
                Frame(flow);
                check("stepping wraps within the lesson", controller.Glyph == "木" && flow.Session.CharacterIndex == 0);

                LessonNavigation.RequestHome();
                Frame(flow);
                check("menu returns to the gallery", flow.Session.Step == GuidedStep.ChooseLesson && recorder.Paused);
                check("gallery remembers earned stars", flow.Session.LessonStars(flow.Session.Lesson, out int max) == 3 && max == 9);

                // The suite runs inside one frame; clear the double-click guard between clicks.
                var ui = flow.GetType().GetField("ui", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(flow);
                Set(ui, "cooldownUntil", 0f);

                // Poke: a tip pushed into the card selects it.
                var fire = FindButton(flow.Board.Root, "Card fire");
                Frame(flow);
                var plane = fire.Plane;
                pointer.Tip = fire.transform.position + plane.normal * 0.04f;
                Frame(flow);
                check("a tip in front of a card hovers it", fire.IsHovered);
                pointer.Tip = fire.transform.position - plane.normal * 0.001f;
                Frame(flow);
                pointer.Tip = null;
                Frame(flow);
                check("poking a card chooses its lesson", flow.Session.Lesson.Id == "fire" && controller.Glyph == "火");
            }
            finally
            {
                UiPointer.Unregister(pointer);
                Object.DestroyImmediate(root);
                Object.DestroyImmediate(camGo);
            }
        }

        static void CalibratorRequestChecks(Action<string, bool> check)
        {
            var go = new GameObject("Calibrator request fixture");
            go.SetActive(false);
            var paper = go.AddComponent<PaperSurface>();
            var calibrator = go.AddComponent<PaperCalibrator>();
            Set(calibrator, "paper", paper);
            Set(calibrator, "showMarkers", false);
            go.SetActive(true);
            try
            {
                PaperCalibrationStatus.RequestCalibration();
                check("guide can start calibration", calibrator.Step == CalibrationStep.CaptureTopLeft);
                PaperCalibrationStatus.RequestCancelCapture();
                check("cancel without a previous fit returns to idle", calibrator.Step == CalibrationStep.Idle);

                var result = calibrator.CalibrateFrom(new Vector3(0, 1, 0.5f), new Vector3(0.21f, 1, 0.5f), new Vector3(0, 1, 0.797f));
                check("fixture calibrates", result.Success && calibrator.Step == CalibrationStep.Calibrated);
                PaperCalibrationStatus.RequestCalibration();
                PaperCalibrationStatus.RequestCancelCapture();
                check("cancelled recalibration keeps the previous fit", calibrator.Step == CalibrationStep.Calibrated);

                PaperCalibrationStatus.RequestRegistrationCheck();
                check("controllers can run the mm registration check", calibrator.Registration.Sampling);
                check("registration rows record the capture method", calibrator.Registration.Method == "controller_ray");
                PaperCalibrationStatus.RequestCancelCapture();
                check("cancel stops the registration check", !calibrator.Registration.Sampling);

                // Never erase the developer's saved tip; check whichever case this machine is in.
                check("controller capture defaults to the ray", calibrator.ControllerMethod == CaptureMethod.ControllerRay);
                PaperCalibrationStatus.RequestCaptureMethod(CaptureMethod.ControllerTip);
                check("tip capture is used only once a tip has been measured",
                    calibrator.ControllerMethod == (ControllerTip.Known ? CaptureMethod.ControllerTip : CaptureMethod.ControllerRay));
                PaperCalibrationStatus.RequestPivotCalibration();
                check("pivot calibration pauses writing", calibrator.IsCapturing && calibrator.PivotActive);
                PaperCalibrationStatus.RequestCancelCapture();
                check("pivot calibration can be cancelled", !calibrator.PivotActive);
            }
            finally
            {
                Object.DestroyImmediate(go);
                PaperCalibrationStatus.Reset();
            }
        }
    }
}
