using ARCWT.Teaching;
using UnityEngine;

namespace ARCWT.App
{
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

        public static void Reset()
        {
            State = "Idle";
            Detail = "Not calibrated - press A to calibrate";
            Calibrated = false;
            SizeMeters = Vector2.zero;
            Error = null;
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
