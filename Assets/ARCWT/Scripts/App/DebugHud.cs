using ARCWT.Teaching;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ARCWT.App
{
    /// <summary>
    /// Minimal development HUD plus the PC development hotkeys. Deliberately unstyled IMGUI -
    /// this is a course prototype instrument panel, not product UI.
    ///
    /// Keys:  1-5 select character   R retry phase   T restart character
    ///        N skip phase (debug)   F1 toggle HUD
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DebugHud : MonoBehaviour
    {
        [SerializeField] TeachingController controller;
        [SerializeField] StrokeRecorder recorder;
        [SerializeField] MouseWritingInputSource mouseInput;
        [SerializeField] PaperSurface paper;

        [Tooltip("Optional. When present the HUD reports the routed source rather than the mouse.")]
        [SerializeField] WritingInputRouter router;

        [SerializeField] bool showHud = true;
        [SerializeField] int fontSize = 13;

        GUIStyle style;
        GUIStyle bigStyle;

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || controller == null) return;

            if (keyboard.f1Key.wasPressedThisFrame) showHud = !showHud;
            if (keyboard.rKey.wasPressedThisFrame) controller.RetryPhase();
            if (keyboard.tKey.wasPressedThisFrame) controller.RestartCharacter();
            if (keyboard.nKey.wasPressedThisFrame) controller.SkipPhase();
            // G mirrors the right-stick click in XR: replay the demonstration for this stroke.
            if (keyboard.gKey.wasPressedThisFrame) controller.ReplayGuidance();

            // 1-5 pick a character from the library, in teaching order.
            if (keyboard.digit1Key.wasPressedThisFrame) controller.SelectCharacterAt(0);
            if (keyboard.digit2Key.wasPressedThisFrame) controller.SelectCharacterAt(1);
            if (keyboard.digit3Key.wasPressedThisFrame) controller.SelectCharacterAt(2);
            if (keyboard.digit4Key.wasPressedThisFrame) controller.SelectCharacterAt(3);
            if (keyboard.digit5Key.wasPressedThisFrame) controller.SelectCharacterAt(4);
        }

        void OnGUI()
        {
            if (!showHud) return;

            EnsureStyles();

            var rect = new Rect(10f, 10f, 470f, PcDevelopmentMode.EditorXrRequested ? 360f : 285f);
            GUI.Box(rect, GUIContent.none);
            GUILayout.BeginArea(new Rect(rect.x + 10f, rect.y + 8f, rect.width - 20f, rect.height - 16f));

            Line($"mode           : {PcDevelopmentMode.Current}");

            // Only meaningful once Editor XR has been requested; keep it to two compact lines.
            if (PcDevelopmentMode.EditorXrRequested)
            {
                var xr = PcDevelopmentMode.XrStatus;
                Line($"XR loader      : {xr.LoaderLabel}");
                Line($"XR display     : {xr.DisplayLabel}" +
                     (string.IsNullOrEmpty(xr.LoadedDeviceName) ? string.Empty : $"   ({xr.LoadedDeviceName})"));
            }

            Line($"input source   : {ActiveInputSourceName()}");
            // Stated on the PC HUD as well, so a screen recording of a desk demo is no more
            // able to imply pen recognition than the in-headset panel is.
            Line($"input mode     : {(router != null ? router.InputModeLabel : "SIMULATED (proxy pointer)")}");

            if (PcDevelopmentMode.EditorXrRequested)
            {
                Line($"calibration    : {PaperCalibrationStatus.State}");
                Line($"                 {PaperCalibrationStatus.Detail}");
            }
            Line(paper != null
                ? $"paper          : {paper.WidthMeters:F3} m x {paper.HeightMeters:F3} m"
                : "paper          : (none)");

            if (controller != null)
            {
                var character = controller.Character;
                if (character != null)
                {
                    Line($"character      : {character.Glyph}");
                    Line($"pinyin         : {character.Pinyin}");
                    Line($"meaning        : {character.Meaning}");
                    Line($"stroke         : {controller.CurrentStrokeIndex + 1} / {controller.StrokeCount}" +
                         (controller.CurrentStroke != null ? $"   {controller.CurrentStroke.Name}" : string.Empty));
                }
                else Line("character      : (none)");

                Line($"phase          : {controller.Phase.ToString().ToUpperInvariant()}" +
                     (controller.Phase == TeachingPhase.Watch
                         ? $"   {controller.WatchProgress01 * 100f:F0}%"
                         : $"   attempts {controller.AttemptsThisPhase}"));
            }

            Line(mouseInput != null && mouseInput.HasValidPoint
                ? $"mouse (norm)   : ({mouseInput.NormalizedPoint.x:F3}, {mouseInput.NormalizedPoint.y:F3})"
                : "mouse (norm)   : off paper");

            Line($"recorded points: {(recorder != null ? recorder.PointCount : 0)}" +
                 (recorder != null && recorder.IsRecording ? "   (recording)" : string.Empty));

            if (controller != null)
            {
                Line($"last result    : {controller.LastResult}");
                if (controller.LastOutcome == AttemptOutcome.Failed &&
                    controller.LastResult.HasValue)
                    Line($"reason         : {controller.LastResult.FailureReason}");
            }

            Line("keys           : 1-5 character   R retry   G replay   T restart   N skip   F1 hide");

            GUILayout.EndArea();

            if (controller != null && controller.IsComplete) DrawCompletionPanel();
        }

        void DrawCompletionPanel()
        {
            var character = controller.Character;
            if (character == null) return;

            const float w = 300f;
            const float h = 170f;
            var rect = new Rect((Screen.width - w) * 0.5f, 60f, w, h);
            GUI.Box(rect, GUIContent.none);
            GUILayout.BeginArea(new Rect(rect.x + 16f, rect.y + 12f, rect.width - 32f, rect.height - 24f));

            GUILayout.Label("Character Complete!", bigStyle);
            GUILayout.Space(6f);
            GUILayout.Label($"{character.Glyph}   {character.Pinyin}   {character.Meaning}", bigStyle);
            GUILayout.Space(10f);
            GUILayout.Label("Press T to practice again", style);
            GUILayout.Label("Press 1-5 to choose another character", style);

            GUILayout.EndArea();
        }

        void EnsureStyles()
        {
            if (style == null)
            {
                style = new GUIStyle(GUI.skin.label) { fontSize = fontSize, wordWrap = false };
                style.normal.textColor = Color.white;
            }
            if (bigStyle == null)
            {
                bigStyle = new GUIStyle(GUI.skin.label) { fontSize = fontSize + 5, wordWrap = false };
                bigStyle.normal.textColor = Color.white;
            }
        }

        string ActiveInputSourceName()
        {
            if (router != null && router.ActiveSource != null) return router.ActiveSourceName;
            return mouseInput != null ? mouseInput.SourceName : "(none)";
        }

        void Line(string text) => GUILayout.Label(text, style);
    }
}
