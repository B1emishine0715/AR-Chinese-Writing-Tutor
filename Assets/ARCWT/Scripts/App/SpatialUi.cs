using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ARCWT.App
{
    /// <summary>
    /// Anything that can point at world-space UI: a controller ray, a pen or controller tip
    /// (poke), or the mouse. Implemented in the XR assembly for headset input so this assembly
    /// keeps no XR references.
    /// </summary>
    public interface IUiPointerSource
    {
        string Name { get; }

        /// <summary>The aiming ray, when one is available this frame.</summary>
        bool TryGetRay(out Ray ray);

        /// <summary>A physical tip for poking cards (pen tip, measured controller tip).</summary>
        bool TryGetTip(out Vector3 tip);

        /// <summary>Trigger / pen squeeze / mouse button.</summary>
        bool SelectHeld { get; }

        /// <summary>Optional haptic tick on the device that is pointing.</summary>
        void Pulse(float amplitude, float seconds);
    }

    /// <summary>Registry of pointer sources plus the hover state shared with the pointer visuals.</summary>
    public static class UiPointer
    {
        static readonly List<IUiPointerSource> sources = new List<IUiPointerSource>();

        public static IReadOnlyList<IUiPointerSource> Sources => sources;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetOnPlay()
        {
            sources.Clear();
            HasRayHover = false;
        }

        public static void Register(IUiPointerSource source)
        {
            if (source != null && !sources.Contains(source)) sources.Add(source);
        }

        public static void Unregister(IUiPointerSource source) => sources.Remove(source);

        /// <summary>True while a ray is hovering a button this frame (the beam should end there).</summary>
        public static bool HasRayHover;
        public static Vector3 RayHoverPoint;

        /// <summary>Raised after a button is clicked (for audio).</summary>
        public static event Action<SpatialButton> Clicked;
        public static event Action<SpatialButton> HoverEntered;

        internal static void RaiseClicked(SpatialButton b) => Clicked?.Invoke(b);
        internal static void RaiseHover(SpatialButton b) => HoverEntered?.Invoke(b);
    }

    /// <summary>
    /// A world-space button with no physics collider: hit-testing is plain plane/rect maths, so
    /// buttons can never intercept the calibration or writing raycasts.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class SpatialButton : MonoBehaviour
    {
        static readonly List<SpatialButton> active = new List<SpatialButton>();
        public static IReadOnlyList<SpatialButton> Active => active;

        public Action OnClick;
        public bool Interactable = true;
        public Graphic Background;
        public Color Normal = Color.white;
        public Color Hover = new Color(1f, 0.95f, 0.85f);
        public float HoverScale = 1.05f;

        /// <summary>0..1 animated hover amount.</summary>
        public float HoverAmount { get; private set; }
        public bool IsHovered { get; internal set; }

        /// <summary>Brief press flash, 1 at click and decaying.</summary>
        public float PressFlash { get; private set; }

        RectTransform rect;
        Vector3 baseScale = Vector3.one;

        public RectTransform RectTransform => rect != null ? rect : rect = (RectTransform)transform;

        void Awake() => baseScale = transform.localScale;
        void OnEnable() { if (!active.Contains(this)) active.Add(this); }
        void OnDisable()
        {
            active.Remove(this);
            IsHovered = false;
            HoverAmount = 0f;
            transform.localScale = baseScale;
        }

        void Update()
        {
            float dt = Time.unscaledDeltaTime;
            HoverAmount = Ease.Approach(HoverAmount, IsHovered && Interactable ? 1f : 0f, 18f, dt);
            PressFlash = Mathf.Max(0f, PressFlash - dt * 4f);
            float s = Mathf.Lerp(1f, HoverScale, HoverAmount) - PressFlash * 0.04f;
            transform.localScale = baseScale * s;
            if (Background != null)
            {
                var c = Color.Lerp(Normal, Hover, HoverAmount);
                if (!Interactable) c.a *= 0.45f;
                Background.color = c;
            }
        }

        internal void Click()
        {
            PressFlash = 1f;
            UiPointer.RaiseClicked(this);
            OnClick?.Invoke();
        }

        /// <summary>World-space plane of the button (normal points toward the reader).</summary>
        public Plane Plane => new Plane(-transform.forward, transform.position);

        /// <summary>Ray intersection inside the button rectangle.</summary>
        public bool Raycast(Ray ray, out float distance, out Vector3 point)
        {
            point = default;
            distance = 0f;
            if (!isActiveAndEnabled || !gameObject.activeInHierarchy) return false;
            var plane = Plane;
            if (!plane.Raycast(ray, out distance) || distance <= 0f) return false;
            point = ray.GetPoint(distance);
            return Inside(point);
        }

        /// <summary>
        /// Signed distance of a tip in front of the button (positive = in front, toward the
        /// reader), or false when the tip is not over the rectangle.
        /// </summary>
        public bool PokeDepth(Vector3 tip, out float depth)
        {
            depth = 0f;
            if (!isActiveAndEnabled || !gameObject.activeInHierarchy) return false;
            depth = Plane.GetDistanceToPoint(tip);
            return Inside(tip);
        }

        bool Inside(Vector3 world)
        {
            var local = RectTransform.InverseTransformPoint(world);
            return RectTransform.rect.Contains(new Vector2(local.x, local.y));
        }
    }

    /// <summary>
    /// Mouse pointer for PC development: camera ray plus left button. Only active when no XR
    /// source is registered, so a desktop click never competes with the headset.
    /// </summary>
    public sealed class MouseUiPointer : IUiPointerSource
    {
        public Camera Camera;
        public string Name => "Mouse";

        public bool TryGetRay(out Ray ray)
        {
            ray = default;
            var mouse = Mouse.current;
            if (mouse == null || Camera == null || !Camera.isActiveAndEnabled) return false;
            ray = Camera.ScreenPointToRay(mouse.position.ReadValue());
            return true;
        }

        public bool TryGetTip(out Vector3 tip)
        {
            tip = default;
            return false;
        }

        public bool SelectHeld => Mouse.current != null && Mouse.current.leftButton.isPressed;
        public void Pulse(float amplitude, float seconds) { }
    }

    /// <summary>
    /// Per-frame hover and click resolution for <see cref="SpatialButton"/>s.
    ///
    ///   Ray:  hover the nearest button the ray hits; click on a fresh select press.
    ///   Poke: hover when a tip is within 6 cm in front of a button; click when it reaches
    ///         the button plane; re-arm once it pulls back 1.5 cm.
    ///
    /// A press that begins off a button can never click one by sliding onto it.
    /// </summary>
    public sealed class SpatialUiSystem
    {
        sealed class SourceState
        {
            public bool WasHeld;
            public bool PokeArmed = true;
            public SpatialButton LastHover;
        }

        const float PokeHoverMeters = 0.06f;
        const float PokeClickMeters = 0.003f;
        const float PokeRearmMeters = 0.015f;
        const float ClickCooldown = 0.3f;

        readonly Dictionary<IUiPointerSource, SourceState> states = new Dictionary<IUiPointerSource, SourceState>();
        readonly MouseUiPointer mouse = new MouseUiPointer();
        readonly HashSet<SpatialButton> hovered = new HashSet<SpatialButton>();
        float cooldownUntil;

        /// <summary>True when any pointer is over a button this frame.</summary>
        public bool AnyHover { get; private set; }

        /// <summary>Use the mouse when the desktop camera is the one rendering.</summary>
        public void Tick(Camera desktopCamera, bool allowMouse)
        {
            hovered.Clear();
            UiPointer.HasRayHover = false;

            mouse.Camera = desktopCamera;
            if (allowMouse) Process(mouse);
            foreach (var source in UiPointer.Sources) Process(source);

            foreach (var b in SpatialButton.Active) b.IsHovered = hovered.Contains(b);
            AnyHover = hovered.Count > 0;
        }

        void Process(IUiPointerSource source)
        {
            if (!states.TryGetValue(source, out var state)) states[source] = state = new SourceState();
            bool held = source.SelectHeld;
            bool freshPress = held && !state.WasHeld;
            state.WasHeld = held;

            SpatialButton best = null;
            float bestDistance = float.MaxValue;
            Vector3 bestPoint = default;

            // Poke first: a physical touch is the most deliberate signal.
            if (source.TryGetTip(out var tip))
            {
                float bestDepth = float.MaxValue;
                foreach (var b in SpatialButton.Active)
                {
                    if (!b.Interactable || !b.PokeDepth(tip, out float depth)) continue;
                    if (depth > PokeHoverMeters || depth < -0.03f) continue;
                    if (depth < bestDepth) { bestDepth = depth; best = b; }
                }
                if (best != null)
                {
                    if (bestDepth > PokeRearmMeters) state.PokeArmed = true;
                    if (bestDepth <= PokeClickMeters && state.PokeArmed && Time.unscaledTime >= cooldownUntil)
                    {
                        state.PokeArmed = false;
                        Fire(best, source);
                    }
                }
                else state.PokeArmed = true;
            }

            if (best == null && source.TryGetRay(out var ray))
            {
                foreach (var b in SpatialButton.Active)
                {
                    if (!b.Raycast(ray, out float d, out var p)) continue;
                    if (d < bestDistance) { bestDistance = d; best = b; bestPoint = p; }
                }
                if (best != null)
                {
                    UiPointer.HasRayHover = !(source is MouseUiPointer);
                    if (UiPointer.HasRayHover) UiPointer.RayHoverPoint = bestPoint;
                    if (freshPress && best.Interactable && Time.unscaledTime >= cooldownUntil) Fire(best, source);
                }
            }

            if (best != null)
            {
                hovered.Add(best);
                if (state.LastHover != best && best.Interactable)
                {
                    UiPointer.RaiseHover(best);
                    source.Pulse(0.12f, 0.015f);
                }
            }
            state.LastHover = best;
        }

        void Fire(SpatialButton button, IUiPointerSource source)
        {
            cooldownUntil = Time.unscaledTime + ClickCooldown;
            source.Pulse(0.3f, 0.03f);
            Debug.Log($"[ARCWT-UI] click '{button.name}' via {source.Name}");
            button.Click();
        }
    }
}
