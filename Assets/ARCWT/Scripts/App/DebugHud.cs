using ARCWT.Teaching;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ARCWT.App
{
    /// <summary>
    /// Minimal development HUD plus the retry/restart hotkeys. Deliberately unstyled IMGUI.
    ///
    /// Keys:  R = retry current stroke   T = restart character   N = skip stroke (dev only)
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DebugHud : MonoBehaviour
    {
        [SerializeField] TeachingController controller;
        [SerializeField] StrokeRecorder recorder;
        [SerializeField] MouseWritingInputSource mouseInput;
        [SerializeField] PaperSurface paper;

        [SerializeField] bool showHud = true;
        [SerializeField] int fontSize = 13;

        GUIStyle style;

        void Update()
        {
            var keyboard = Keyboard.current;
            if (keyboard == null || controller == null) return;

            if (keyboard.rKey.wasPressedThisFrame) controller.RetryStroke();
            if (keyboard.tKey.wasPressedThisFrame) controller.RestartCharacter();
            if (keyboard.nKey.wasPressedThisFrame) controller.SkipStroke();
            if (keyboard.f1Key.wasPressedThisFrame) showHud = !showHud;
        }

        void OnGUI()
        {
            if (!showHud) return;

            style ??= new GUIStyle(GUI.skin.label)
            {
                fontSize = fontSize,
                richText = false,
                wordWrap = false
            };
            style.normal.textColor = Color.white;

            const float width = 430f;
            var rect = new Rect(10f, 10f, width, 250f);
            GUI.Box(rect, GUIContent.none);
            GUILayout.BeginArea(new Rect(rect.x + 10f, rect.y + 8f, rect.width - 20f, rect.height - 16f));

            Line($"mode           : {PcDevelopmentMode.Current}");
            Line($"input source   : {(mouseInput != null ? mouseInput.SourceName : "(none)")}");

            if (paper != null)
                Line($"paper          : {paper.WidthMeters:F3} m x {paper.HeightMeters:F3} m");
            else
                Line("paper          : (none)");

            if (controller != null)
            {
                var character = controller.Character;
                Line($"character      : {(character != null ? character.Glyph : "(none)")}" +
                     (character != null ? $"  ({character.Pinyin})" : string.Empty));
                Line($"stroke         : {controller.CurrentStrokeIndex + 1} / {controller.StrokeCount}" +
                     (controller.CurrentStroke != null ? $"  {controller.CurrentStroke.Name}" : string.Empty));
                Line($"state          : {controller.State}");
            }

            if (mouseInput != null)
                Line(mouseInput.HasValidPoint
                    ? $"mouse (norm)   : ({mouseInput.NormalizedPoint.x:F3}, {mouseInput.NormalizedPoint.y:F3})"
                    : "mouse (norm)   : off paper");

            Line($"recorded points: {(recorder != null ? recorder.PointCount : 0)}" +
                 (recorder != null && recorder.IsRecording ? "  (recording)" : string.Empty));

            if (controller != null)
                Line($"last result    : {controller.LastResult}");

            Line("keys           : R retry   T restart   N skip   F1 hide");

            GUILayout.EndArea();
        }

        void Line(string text) => GUILayout.Label(text, style);
    }
}
