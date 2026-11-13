using System;
using System.Reflection;
using System.Collections.Generic;
using UnityEngine.XR.OpenXR.Features.Meta;
using ARCWT.App;
using ARCWT.Teaching;
using ARCWT.XR;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.XR;
using UnityEngine.XR;
using UnityEngine.XR.OpenXR;
using InkDevice = ARCWT.XR.MxInkInteractionProfile.MxInkDevice;
using Object = UnityEngine.Object;

namespace ARCWT.EditorTools
{
    public static class MxInkCheck
    {
        sealed class Pen : ITrackedPenPointer
        {
            public bool IsPen { get; set; } = true;
            public float Pressure => IsPressed && !MiddleOnly ? 0.5f : 0f;
            public bool MiddleOnly { get; set; }
            public string Description => "Test pen";
            public bool IsPressed { get; set; }
            public bool Tracked = true;
            public Vector3 Position;
            public bool TryGetPose(out Vector3 p, out Quaternion q) { p = Position; q = Quaternion.identity; return Tracked; }
        }
        static void Set(object target, string name, object value) => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
        static void Tick(object target) => target.GetType().GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, null);

        public static void Run(Action<string, bool> check)
        {
            var feature = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android).GetFeature<MxInkInteractionProfile>();
            check("Android enables dedicated MX Ink profile", feature != null && feature.enabled);
            check("light touch starts contact", MxInkPointer.Contact(0.09f, 0, false));
            check("pressure hysteresis retains contact", MxInkPointer.Contact(0.05f, 0, true));
            check("same light noise does not start contact", !MxInkPointer.Contact(0.05f, 0, false));
            check("release ends contact", !MxInkPointer.Contact(0.01f, 0, true));
            check("middle squeeze supports tip-position writing", MxInkPointer.Contact(0, 0.5f, false));
            var android = OpenXRSettings.GetSettingsForBuildTargetGroup(BuildTargetGroup.Android);
            check("Android enables Meta Quest occlusion and its session dependency",
                android.GetFeature<AROcclusionFeature>()?.enabled == true && android.GetFeature<ARSessionFeature>()?.enabled == true);
            var shader = Resources.Load<Shader>("PaperDepthLine");
            check("depth line shader is included and compiles", shader != null && !ShaderUtil.ShaderHasError(shader));
            RegistrationChecks(check);
            DeviceChecks(check);
            WritingChecks(check);
            var pass = new StrokeEvaluationResult(true, "", 0, 0, 1, 0, 0, 1, 10);
            var fail = new StrokeEvaluationResult(false, "test", 0, 0, 1, 0, 0, 1, 10);
            check("physical pen PASS routes a cue", MxInkHaptics.CueFor(new AttemptRecord(pass, TeachingPhase.Trace, 0, 1, "一", WritingInputFidelity.PhysicalPenTracking)) == "pass");
            check("physical pen RETRY routes distinct cue", MxInkHaptics.CueFor(new AttemptRecord(fail, TeachingPhase.Trace, 0, 1, "一", WritingInputFidelity.PhysicalPenTracking)) == "retry");
            check("final WRITE avoids duplicate pass and completion cues", MxInkHaptics.CueFor(new AttemptRecord(pass, TeachingPhase.Write, 0, 1, "一", WritingInputFidelity.PhysicalPenTracking)) == null);
            check("controller attempts never buzz the pen", MxInkHaptics.CueFor(new AttemptRecord(pass, TeachingPhase.Trace, 0, 1, "一", WritingInputFidelity.ProxyPointer)) == null);
        }

        static void SetPose(InkDevice device, PoseState pose)
        {
            using (StateEvent.From(device, out var ev))
            {
                device.devicePose.isTracked.WriteValueIntoEvent(pose.isTracked ? 1f : 0f, ev);
                device.devicePose.trackingState.WriteValueIntoEvent((int)pose.trackingState, ev);
                device.devicePose.position.WriteValueIntoEvent(pose.position, ev);
                device.devicePose.rotation.WriteValueIntoEvent(pose.rotation, ev);
                InputState.Change(device, ev);
            }
        }

        static void DeviceChecks(Action<string, bool> check)
        {
            MxInkInteractionProfile.RegisterLayout();
            var device = InputSystem.AddDevice<InkDevice>();
            var go = new GameObject("MX Ink device test");
            var origin = new GameObject("MX Ink test origin");
            try
            {
                origin.transform.SetPositionAndRotation(new Vector3(2, 3, 4), Quaternion.Euler(0, 90, 0));
                var pointer = go.AddComponent<MxInkPointer>();
                Set(pointer, "trackingSpace", origin.transform);
                var pose = new PoseState(true, InputTrackingState.Position | InputTrackingState.Rotation,
                    new Vector3(0.1f, 0.2f, 0.3f), Quaternion.identity, Vector3.zero, Vector3.zero);
                SetPose(device, pose);
                pointer.RefreshDevice();
                check("paired stylus selected", pointer.IsPen);
                using (var output = new InputAction("Test pen haptic", InputActionType.PassThrough, "<MxInkDevice>/haptic"))
                {
                    output.Enable();
                    check("OpenXR haptic action resolves the stylus output", output.controls.Count > 0 && output.controls[0].device == device && output.controls[0].name == "haptic");
                }
                check("registered tip pose reports tracking", pointer.IsTracked);
                check("tip tracking origin transforms into world space", pointer.TryGetPose(out var p, out _) &&
                    Vector3.Distance(p, origin.transform.TransformPoint(pose.position)) < 0.0001f);
                InputState.Change(device.tip, 0.6f);
                check("tip pressure comes from native stylus axis", Mathf.Abs(pointer.Pressure - 0.6f) < 0.001f);
                pose.isTracked = false;
                SetPose(device, pose);
                pointer.RefreshDevice();
                check("temporary tracking loss retains pen ownership", pointer.IsPen && !pointer.TryGetPose(out _, out _));
                check("lost tracking cannot send haptics", !pointer.Pulse(0.5f, 0.1f));
                InputSystem.RemoveDevice(device);
                pointer.RefreshDevice();
                check("removed pen restores controller mode", !pointer.IsPen);
                check("disconnected pen cannot receive haptics", !pointer.Pulse(0.5f, 0.1f));
            }
            finally
            {
                if (device.added) InputSystem.RemoveDevice(device);
                Object.DestroyImmediate(go); Object.DestroyImmediate(origin);
            }
        }

        static void RegistrationChecks(Action<string, bool> check)
        {
            var go = new GameObject("Registration measurement test");
            var paper = go.AddComponent<PaperSurface>();
            try
            {
                go.transform.SetPositionAndRotation(new Vector3(0.2f, 0.9f, 1.3f), Quaternion.Euler(85f, 20f, 0f));
                var fittedCenter = go.transform.position;
                var rows = new List<string>();
                var registration = new PaperRegistrationCheck(rows.Add);
                check("independent baseline starts", registration.Begin(10f, 8f));
                var corners = new[] { new Vector2(0, 1), Vector2.one, Vector2.zero, new Vector2(1, 0) };
                foreach (var corner in corners)
                {
                    var fitted = paper.NormalizedToLocal3(corner);
                    var touch = go.transform.TransformPoint(fitted + new Vector3(-0.003f, 0.004f, 0.002f));
                    registration.Capture(paper, touch, 12f);
                }
                check("measurement keeps fit and exports all four signed offsets",
                    !registration.Sampling && go.transform.position == fittedCenter && rows.Count == 4 &&
                    rows[3].EndsWith(",T0,4.00,BOTTOM RIGHT,3.00,-4.00,2.00,5.00,0.00"));
                check("five minute repeat is gated", !registration.Begin(311f, 8f));
                check("follow-up becomes available", registration.Begin(312f, 8f));
                registration.Capture(paper, paper.NormalizedToWorld(corners[0]), 313f);
                check("follow-up reports per-corner drift against the paired baseline",
                    rows[4].Split(',')[0] == rows[0].Split(',')[0] &&
                    rows[4].Contains(",T5,305.00,TOP LEFT,") && rows[4].EndsWith(",5.39"));
            }
            finally { Object.DestroyImmediate(go); }
        }

        static void WritingChecks(Action<string, bool> check)
        {
            var go = new GameObject("MX Ink writing test");
            go.SetActive(false);
            var paper = go.AddComponent<PaperSurface>();
            paper.transform.SetPositionAndRotation(new Vector3(10, 20, 30), Quaternion.Euler(90, 15, 0));
            var pen = new Pen();
            var source = go.AddComponent<XrWritingInputSource>();
            source.Configure(paper, pen);
            var recorder = go.AddComponent<StrokeRecorder>();
            recorder.SetInputSource(source);
            var calibrator = go.AddComponent<PaperCalibrator>();
            calibrator.SetPointer(pen);
            Set(calibrator, "paper", paper); Set(calibrator, "writingSource", source);
            Set(calibrator, "captureCooldownSeconds", 0f);
            int completed = 0;
            recorder.StrokeCompleted += _ => completed++;
            go.SetActive(true);
            try
            {
                pen.Position = paper.NormalizedToWorld(new Vector2(0.2f, 0.5f));
                PaperCalibrationStatus.Reset();
                check("pen cannot write before calibration", !source.TryResolvePen(pen.Position, out _, out _));
                PaperCalibrationStatus.Calibrated = true;
                check("tracked tip preserves paper coordinates", source.TryResolvePen(pen.Position, out var uv, out _) && Vector2.Distance(uv, new Vector2(0.2f, 0.5f)) < 0.0001f);
                check("far away tip is rejected despite in-bounds projection", !source.TryResolvePen(pen.Position + paper.transform.forward * 0.03f, out _, out _));
                check("out of paper tip is rejected", !source.TryResolvePen(paper.NormalizedToWorld(new Vector2(1.2f, 0.5f)), out _, out _));
                check("nonfinite tracking is rejected", !source.TryResolvePen(new Vector3(float.NaN, 0, 0), out _, out _));
                Tick(source); pen.IsPressed = true; Tick(source);
                pen.Position = paper.NormalizedToWorld(new Vector2(0.4f, 0.5f)); Tick(source);
                check("pen contact records actual tip movement", recorder.IsRecording && recorder.PointCount == 2);
                pen.IsPressed = false; Tick(source);
                check("pen lift submits exactly one stroke", completed == 1 && !recorder.IsRecording);
                check("pen attempt is labelled physical tracking", source.Fidelity == WritingInputFidelity.PhysicalPenTracking);
                pen.IsPressed = true; Tick(source);
                pen.Tracked = false; Tick(source);
                check("lost tracking cancels without grading partial ink", completed == 1 && !recorder.IsRecording && recorder.PointCount == 0);
                pen.Tracked = true; Tick(source);
                check("held tip cannot restart after tracking recovery", !recorder.IsRecording);
                pen.IsPressed = false; Tick(source); pen.IsPressed = true; Tick(source);
                check("release and fresh contact recover writing", recorder.IsRecording);
                source.CancelStroke(); Tick(source);
                check("explicit controls cancel and block held contact", !recorder.IsRecording && completed == 1);
                pen.IsPressed = false; Tick(source);
                pen.IsPressed = true; Tick(source);
                calibrator.StartCalibration(); Tick(source);
                check("calibration cancels in-flight ink without verdict", !recorder.IsRecording && completed == 1);
                pen.IsPressed = false; Tick(calibrator);
                var tl = new Vector3(0, 0.3f, 0); var tr = new Vector3(0.21f, 0.3f, 0); var bl = Vector3.zero;
                pen.Position = tl + Vector3.forward * 0.03f;
                pen.MiddleOnly = true;
                pen.IsPressed = true;
                for (int i = 0; i < 6; i++) Tick(calibrator);
                check("middle button cannot capture a hovering corner", calibrator.CapturedCount == 0);

                pen.MiddleOnly = false;
                Tick(calibrator);
                check("first pressure frame does not capture corner", calibrator.CapturedCount == 0);
                pen.Position = tl;
                for (int i = 0; i < 5; i++) Tick(calibrator);
                check("movement resets sampling and a steady tip captures once", calibrator.CapturedCount == 1);
                for (int i = 0; i < 5; i++) Tick(calibrator);
                check("held tip cannot capture the next corner", calibrator.CapturedCount == 1);
                pen.IsPressed = false;
                Tick(calibrator);
                foreach (var corner in new[] { tr, bl })
                {
                    pen.Position = corner;
                    pen.IsPressed = true;
                    for (int i = 0; i < 5; i++) Tick(calibrator);
                    pen.IsPressed = false;
                    Tick(calibrator);
                }
                check("three physical tip touches calibrate paper", calibrator.Step == CalibrationStep.Calibrated && calibrator.CapturedCount == 3);
                check("tip calibration does not use 0.6m ray fallback", Vector3.Distance(paper.transform.position, new Vector3(0.105f, 0.15f, 0)) < 0.0001f);
                pen.IsPen = false;
                check("controller fallback reports proxy fidelity", source.Fidelity == WritingInputFidelity.ProxyPointer);
            }
            finally { Object.DestroyImmediate(go); PaperCalibrationStatus.Reset(); }
        }
    }
}
