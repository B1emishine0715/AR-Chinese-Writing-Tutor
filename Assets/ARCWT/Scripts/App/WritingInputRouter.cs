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

        public static void Reset()
        {
            State = "Idle";
            Detail = "Not calibrated - press A to calibrate";
            Calibrated = false;
            SizeMeters = Vector2.zero;
            Error = null;
            RegistrationDetail = null;
        }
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
