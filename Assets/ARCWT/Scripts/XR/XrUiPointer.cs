using ARCWT.App;
using UnityEngine;

namespace ARCWT.XR
{
    /// <summary>
    /// Lets the writing pointer (controller or MX Ink) operate the guided-flow cards:
    /// the controller ray with the trigger, or a physical tip (pen tip, measured controller tip)
    /// poking a card. Registered by <see cref="XrWritingInputSource"/> while it is enabled.
    /// </summary>
    public sealed class XrUiPointer : IUiPointerSource
    {
        readonly XrWritingInputSource source;

        public XrUiPointer(XrWritingInputSource source) => this.source = source;

        public string Name => source != null ? source.SourceName : "XR";

        IXrPointer Pointer => source != null ? source.Pointer : null;

        public bool TryGetRay(out Ray ray)
        {
            ray = default;
            var p = Pointer;
            if (p == null || !p.TryGetPose(out var position, out var rotation)) return false;
            ray = new Ray(position, rotation * Vector3.forward);
            return true;
        }

        public bool TryGetTip(out Vector3 tip)
        {
            tip = default;
            var p = Pointer;
            if (p == null || !p.TryGetPose(out var position, out var rotation)) return false;
            if (p is ITrackedPenPointer pen && pen.IsPen)
            {
                tip = position;
                return true;
            }
            if (!ControllerTip.Known) return false;
            tip = ControllerTip.TipWorld(position, rotation);
            return true;
        }

        public bool SelectHeld
        {
            get
            {
                var p = Pointer;
                // While writing on the paper, the same press must not operate a card.
                return p != null && p.IsPressed && (source == null || !source.IsWriting);
            }
        }

        public void Pulse(float amplitude, float seconds)
        {
            var p = Pointer;
            if (p is MxInkPointer ink && ink.IsPen)
            {
                ink.Pulse(amplitude, seconds);
                return;
            }
            var device = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(UnityEngine.XR.XRNode.RightHand);
            if (device.isValid) device.SendHapticImpulse(0, Mathf.Clamp01(amplitude), Mathf.Clamp(seconds, 0.005f, 0.2f));
        }
    }
}
