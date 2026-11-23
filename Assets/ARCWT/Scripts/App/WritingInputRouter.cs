using ARCWT.Teaching;
using UnityEngine;

namespace ARCWT.App
{
    // Published by the XR assembly so the App panel does not require an XR dependency.
    public static class ControllerStatus
    {
        public static string Summary = "Waiting for controllers";
        public static string Buttons = "A:0  B:0  Trigger:0";
        public static bool PenActive;
    }

    /// <summary>
    /// Calibration state published for the HUD.
    ///
    /// The calibrator lives in ARCWT.XR, which references ARCWT.App and not the other way round,
    /// so it pushes a few display strings here instead of the HUD reaching into XR code.
    /// </summary>
    public static class PaperCalibrationStatus
    {
        public static string State = "Idle";
        public static string Detail = "Not calibrated - press A to calibrate";
        public static bool Calibrated;
        public static Vector2 SizeMeters;

        /// <summary>Plain-language reason for the last rejected calibration, or null.</summary>
        public static string Error;
        public static string RegistrationDetail;
        public static string DepthDetail;

        /// <summary>Set once the plane has been shifted onto the surface the pen rests on.</summary>
        public static string HeightDetail;

        /// <summary>
        /// Raised when a calibration solve succeeds and has been applied to the paper.
        ///
        /// The calibrator lives in ARCWT.XR, which may reference ARCWT.App but not the reverse,
        /// so this is how App-side listeners (audio feedback) hear about it without App gaining
        /// an XR dependency. Listeners must unsubscribe in OnDisable: this is static state and
        /// the editor keeps it alive across play sessions when domain reload is disabled.
        /// </summary>
        public static event System.Action<Vector2> CalibrationSucceeded;

        /// <summary>Called by the calibrator only after a solve has been applied.</summary>
        public static void RaiseCalibrationSucceeded(Vector2 sizeMeters) =>
            CalibrationSucceeded?.Invoke(sizeMeters);

        /// <summary>Clear static status at the start of every play session (domain reload is off).</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay()
        {
            Reset();
            ControllerTipKnown = false;
            DepthDetail = null;
        }

        public static void Reset()
        {
            State = "Idle";
            Detail = "Not calibrated - press A to calibrate";
            Calibrated = false;
            SizeMeters = Vector2.zero;
            Error = null;
            RegistrationDetail = null;
            HeightDetail = null;
            CapturedCount = 0;
            Method = CaptureMethod.ControllerRay;
            Pivot = default;
            Registration = default;
        }

        // ---- guided-flow additions (published by the XR calibrator) ----------------------

        /// <summary>Corners captured so far in the current calibration (0..3).</summary>
        public static int CapturedCount;

        /// <summary>How corners are being captured right now.</summary>
        public static CaptureMethod Method = CaptureMethod.ControllerRay;

        /// <summary>True when a controller tip offset has been measured (pivot calibration).</summary>
        public static bool ControllerTipKnown;

        /// <summary>Live state of the controller-tip pivot calibration.</summary>
        public static PivotStatus Pivot;

        /// <summary>Live state of the independent corner-offset (registration) check.</summary>
        public static RegistrationStatus Registration;

        /// <summary>A calibration corner was captured (for audio/haptic ticks).</summary>
        public static event System.Action CornerCaptured;
        public static void RaiseCornerCaptured() => CornerCaptured?.Invoke();

        // Requests from App-side UI to the XR calibrator, which subscribes to them.
        public static event System.Action CalibrationRequested;
        public static event System.Action RegistrationCheckRequested;
        public static event System.Action<CaptureMethod> CaptureMethodRequested;
        public static event System.Action PivotCalibrationRequested;
        public static event System.Action CancelCaptureRequested;

        public static void RequestCalibration() => CalibrationRequested?.Invoke();
        public static void RequestRegistrationCheck() => RegistrationCheckRequested?.Invoke();
        public static void RequestCaptureMethod(CaptureMethod method) => CaptureMethodRequested?.Invoke(method);
        public static void RequestPivotCalibration() => PivotCalibrationRequested?.Invoke();

        /// <summary>Stop any capture in progress, keeping the last good calibration.</summary>
        public static void RequestCancelCapture() => CancelCaptureRequested?.Invoke();

        /// <summary>True while corners, registration touches or pivot samples are being captured.</summary>
        public static bool Capturing =>
            (State != null && State.StartsWith("Capture")) || Registration.Sampling || Pivot.Active;
    }

    /// <summary>How the calibrator turns a press into a world point.</summary>
    public enum CaptureMethod
    {
        /// <summary>Ray from the controller to the first surface hit (the original method).</summary>
        ControllerRay,

        /// <summary>The physical controller tip touching the paper (needs a measured tip offset).</summary>
        ControllerTip,

        /// <summary>The tracked MX Ink tip touching the paper.</summary>
        PenTip
    }

    /// <summary>Controller-tip pivot calibration progress, for the anchoring guide.</summary>
    public struct PivotStatus
    {
        public bool Active;
        public bool Recording;
        public int Samples;
        /// <summary>0..1 coverage of the tilt needed for a good solve.</summary>
        public float Progress;
        public bool HasResult;
        public bool Accepted;
        public float RmsMillimetres;
        public string Message;
    }

    /// <summary>Independent corner-touch registration check, for the coach card and anchoring guide.</summary>
    public struct RegistrationStatus
    {
        public bool Sampling;
        public bool FollowUp;
        public int Corner;
        public string CornerName;
        public bool BaselineDone;
        public float BaselineMaxMm;
        public bool FollowUpReady;
        public float SecondsUntilFollowUp;
        public bool FollowUpDone;
        public float FollowUpMaxMm;
        public float MaxDriftMm;
        /// <summary>Planar offsets of the most recent set, TL/TR/BL/BR; negative = not sampled.</summary>
        public float[] LastPlanarMm;
    }

    /// <summary>App-wide navigation requests from hardware buttons in the XR assembly.</summary>
    public static class LessonNavigation
    {
        public static event System.Action HomeRequested;
        public static void RequestHome() => HomeRequested?.Invoke();
    }

    /// <summary>
    /// Decides which writing adapter feeds the StrokeRecorder, and guarantees only one does.
    ///
    ///   PcDevelopment                  -> the PC source (mouse)
    ///   EditorXrStarting / EditorXr    -> the XR source
    ///   DeviceXr                       -> the XR source
    ///
    /// Both sources are held as plain MonoBehaviour/IWritingInputSource references, so this
    /// assembly needs no XR package reference and never names an XR type. The inactive source is
    /// disabled outright, which is what prevents two adapters recording the same stroke.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(-500)]
    public sealed class WritingInputRouter : MonoBehaviour
    {
        [SerializeField] StrokeRecorder recorder;

        [Tooltip("Component implementing IWritingInputSource used in PC development (mouse).")]
        [SerializeField] MonoBehaviour pcSourceBehaviour;

        [Tooltip("Component implementing IWritingInputSource used in XR modes.")]
        [SerializeField] MonoBehaviour xrSourceBehaviour;

        [Tooltip("Development escape hatch: keep using the mouse even in Editor XR.")]
        [SerializeField] bool forceMouseInXr;

        IWritingInputSource active;

        public IWritingInputSource ActiveSource => active;

        public string ActiveSourceName => active != null ? active.SourceName : "(none)";

        /// <summary>
        /// Fidelity of the routed source, defaulting to proxy when nothing is routed so the
        /// honest answer is also the fallback answer.
        /// </summary>
        public WritingInputFidelity ActiveFidelity =>
            active != null ? active.Fidelity : WritingInputFidelity.ProxyPointer;

        /// <summary>
        /// One line stating plainly what the writing input actually is. Shown in the headset so
        /// an observer can never mistake a proxy demonstration for pen recognition.
        /// </summary>
        public string InputModeLabel => ActiveFidelity == WritingInputFidelity.PhysicalPenTracking
            ? "MX INK - TRACKED PEN TIP (not ink recognition)"
            : "SIMULATED (controller ray) - not pen tracking";

        void OnEnable() => Apply();

        void Update()
        {
            // Execution mode can settle a few frames after startup (XR comes up asynchronously),
            // so keep the routing in step with it rather than deciding once in Awake.
            Apply();
        }

        void Apply()
        {
            var wanted = Choose();
            if (ReferenceEquals(wanted, active) && active != null) return;

            active = wanted;

            // Exactly one source may be live: disabling the other stops its Update from
            // emitting pointer events at all.
            SetSourceEnabled(pcSourceBehaviour, ReferenceEquals(pcSourceBehaviour, active as MonoBehaviour));
            SetSourceEnabled(xrSourceBehaviour, ReferenceEquals(xrSourceBehaviour, active as MonoBehaviour));

            if (recorder != null && active != null) recorder.SetInputSource(active);
        }

        IWritingInputSource Choose()
        {
            var pc = pcSourceBehaviour as IWritingInputSource;
            var xr = xrSourceBehaviour as IWritingInputSource;

            bool xrMode = PcDevelopmentMode.Current == ExecutionMode.EditorXr ||
                          PcDevelopmentMode.Current == ExecutionMode.EditorXrStarting ||
                          PcDevelopmentMode.Current == ExecutionMode.DeviceXr;

            if (xrMode && !forceMouseInXr && xr != null) return xr;
            if (pc != null) return pc;
            return xr;
        }

        static void SetSourceEnabled(MonoBehaviour source, bool enabled)
        {
            if (source != null && source.enabled != enabled) source.enabled = enabled;
        }
    }
}
