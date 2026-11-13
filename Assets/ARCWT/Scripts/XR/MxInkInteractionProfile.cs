// Implements the public XR_LOGITECH_mx_ink_stylus_interaction contract.
// Paths: https://logitech.github.io/mxink/OpenXR.html
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.Layouts;
using UnityEngine.InputSystem.XR;
using UnityEngine.Scripting;
using UnityEngine.XR;
using UnityEngine.XR.OpenXR.Features;
using UnityEngine.XR.OpenXR.Input;
using PoseControl = UnityEngine.XR.OpenXR.Input.PoseControl;

namespace ARCWT.XR
{
#if UNITY_EDITOR
    [UnityEditor.XR.OpenXR.Features.OpenXRFeature(
        UiName = "ARCWT Logitech MX Ink", Company = "ARCWT",
        Desc = "MX Ink tip pose, pressure, buttons and haptic output.",
        Version = "1.0.0", FeatureId = FeatureId,
        OpenxrExtensionStrings = Extension,
        BuildTargetGroups = new[] { UnityEditor.BuildTargetGroup.Android, UnityEditor.BuildTargetGroup.Standalone },
        Category = UnityEditor.XR.OpenXR.Features.FeatureCategory.Interaction)]
#endif
    public sealed class MxInkInteractionProfile : OpenXRInteractionFeature
    {
        public const string FeatureId = "arcwt.openxr.mxink";
        public const string Extension = "XR_LOGITECH_mx_ink_stylus_interaction";
        public const string Profile = "/interaction_profiles/logitech/mx_ink_stylus_logitech";
        public const string Product = "Logitech MX Ink Stylus";

        [Preserve, InputControlLayout(displayName = Product, commonUsages = new[] { "LeftHand", "RightHand" })]
        public class MxInkDevice : XRControllerWithRumble
        {
            // Overlay the standard XR tracked-device fields with the actual TIP pose.
            [Preserve, InputControl(offset = 0, usage = "Device")]
            public PoseControl devicePose { get; private set; }
            [Preserve, InputControl(offset = 2)] public new ButtonControl isTracked { get; private set; }
            [Preserve, InputControl(offset = 4)] public new IntegerControl trackingState { get; private set; }
            [Preserve, InputControl(offset = 8)] public new Vector3Control devicePosition { get; private set; }
            [Preserve, InputControl(offset = 20)] public new QuaternionControl deviceRotation { get; private set; }
            [Preserve, InputControl(usage = "Tip")] public AxisControl tip { get; private set; }
            [Preserve, InputControl(usage = "Trigger")] public AxisControl middle { get; private set; }
            [Preserve, InputControl(usage = "GripButton")] public ButtonControl front { get; private set; }
            [Preserve, InputControl(usage = "PrimaryButton")] public ButtonControl back { get; private set; }
            [Preserve, InputControl(usage = "Haptic")] public HapticControl haptic { get; private set; }

            protected override void FinishSetup()
            {
                base.FinishSetup();
                devicePose = GetChildControl<PoseControl>("devicePose");
                isTracked = GetChildControl<ButtonControl>("isTracked");
                trackingState = GetChildControl<IntegerControl>("trackingState");
                devicePosition = GetChildControl<Vector3Control>("devicePosition");
                deviceRotation = GetChildControl<QuaternionControl>("deviceRotation");
                tip = GetChildControl<AxisControl>("tip");
                middle = GetChildControl<AxisControl>("middle");
                front = GetChildControl<ButtonControl>("front");
                back = GetChildControl<ButtonControl>("back");
                haptic = GetChildControl<HapticControl>("haptic");
            }
        }

        protected override void RegisterDeviceLayout() => RegisterLayout();
        public static void RegisterLayout() => InputSystem.RegisterLayout<MxInkDevice>(
            matches: new InputDeviceMatcher().WithInterface(XRUtilities.InterfaceMatchAnyVersion).WithProduct(Product));
        protected override void UnregisterDeviceLayout() => InputSystem.RemoveLayout(nameof(MxInkDevice));
        protected override string GetDeviceLayoutName() => nameof(MxInkDevice);

        static ActionConfig Action(string name, ActionType type, string usage, string path) => new ActionConfig
        {
            name = name, localizedName = name, type = type,
            usages = new List<string> { usage },
            bindings = new List<ActionBinding> { new ActionBinding { interactionPath = path, interactionProfileName = Profile } }
        };

        protected override void RegisterActionMapsWithRuntime()
        {
            AddActionMap(new ActionMapConfig
            {
                name = "arcwtmxink", localizedName = Product, manufacturer = "Logitech",
                desiredInteractionProfile = Profile,
                deviceInfos = new List<DeviceConfig>
                {
                    new DeviceConfig { userPath = UserPaths.leftHand, characteristics = InputDeviceCharacteristics.Controller | InputDeviceCharacteristics.TrackedDevice | InputDeviceCharacteristics.HeldInHand | InputDeviceCharacteristics.Left },
                    new DeviceConfig { userPath = UserPaths.rightHand, characteristics = InputDeviceCharacteristics.Controller | InputDeviceCharacteristics.TrackedDevice | InputDeviceCharacteristics.HeldInHand | InputDeviceCharacteristics.Right }
                },
                actions = new List<ActionConfig>
                {
                    Action("devicePose", ActionType.Pose, "Device", "/input/tip_logitech/pose"),
                    Action("tip", ActionType.Axis1D, "Tip", "/input/tip_logitech/force"),
                    Action("middle", ActionType.Axis1D, "Trigger", "/input/cluster_middle_logitech/force"),
                    Action("front", ActionType.Binary, "GripButton", "/input/cluster_front_logitech/click"),
                    Action("back", ActionType.Binary, "PrimaryButton", "/input/cluster_back_logitech/click"),
                    Action("haptic", ActionType.Vibrate, "Haptic", "/output/haptic")
                }
            });
        }
    }
}
