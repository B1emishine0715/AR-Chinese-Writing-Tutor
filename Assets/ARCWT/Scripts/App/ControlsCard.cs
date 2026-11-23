using UnityEngine;
using UnityEngine.UI;

namespace ARCWT.App
{
    /// <summary>
    /// A standing legend of what each button does.
    ///
    /// The controls are documented in the README, which is of no use to someone already wearing
    /// the headset. The MX Ink and the Touch controller carry completely different verbs, so the
    /// card shows only the set belonging to the device currently in the learner's hand.
    /// </summary>
    public sealed class ControlsCard
    {
        public const float WidthUnits = 560f;
        public const float HeightUnits = 660f;

        const float RowHeight = 76f;

        public RectTransform Root { get; private set; }

        RectTransform rows;
        Text deviceLabel;
        bool? builtForPen;

        static readonly (string Key, string What)[] PenRows =
        {
            ("Tip", "Press on the paper to write"),
            ("Aim", "Point at a card, press the tip to choose"),
            ("Front", "Replay guidance · hold: next character"),
            ("Back", "Retry this phase · hold: re-anchor paper"),
            ("Both", "Accuracy check · hold 2s: depth"),
        };

        static readonly (string Key, string What)[] ControllerRows =
        {
            ("Trigger", "Hold to draw · press to choose a card"),
            ("A", "Start or restart paper anchoring"),
            ("B", "Retry this phase · restart when COMPLETE"),
            ("Stick", "Replay the demonstration"),
            ("X / Y", "Previous / next character"),
            ("Menu", "Back to all pictures"),
        };

        public void Build()
        {
            if (Root != null) return;
            Root = Ui.Canvas("Controls Card (generated)", WidthUnits, HeightUnits, 94);
            Ui.Card(Ui.Fill(Root, "Background"), UiPalette.WithAlpha(UiPalette.Card, 0.96f), 1.2f);

            Ui.Text(Ui.Box(Root, "Title", new Vector2(0.5f, 1f), new Vector2(0f, -56f), new Vector2(480f, 52f)),
                "Controls", 40, UiPalette.Ink, TextAnchor.MiddleCenter, FontStyle.Bold);

            deviceLabel = Ui.Text(
                Ui.Box(Root, "Device", new Vector2(0.5f, 1f), new Vector2(0f, -104f), new Vector2(480f, 40f)),
                "", 26, UiPalette.InkSoft, TextAnchor.MiddleCenter, FontStyle.Italic);

            rows = Ui.Rect(Root, "Rows", Vector2.zero, Vector2.one, new Vector2(28f, 24f), new Vector2(-28f, -130f));
        }

        public void Destroy()
        {
            if (Root != null) Ui.Destroy(Root.gameObject);
            Root = null;
            rows = null;
            deviceLabel = null;
            builtForPen = null;
        }

        /// <summary>Show the set belonging to the device in use. Rebuilt only when that changes.</summary>
        public void Show(bool penInput)
        {
            Build();
            if (builtForPen == penInput) return;
            builtForPen = penInput;

            Ui.Set(deviceLabel, penInput ? "Logitech MX Ink" : "Quest controller");

            for (int i = rows.childCount - 1; i >= 0; i--)
                Ui.Destroy(rows.GetChild(i).gameObject);

            var set = penInput ? PenRows : ControllerRows;
            for (int i = 0; i < set.Length; i++)
            {
                // Anchored to the top-left of the row area, so adding a row never moves the rest.
                float y = -(38f + i * RowHeight);
                var key = Ui.Box(rows, $"Key {i}", new Vector2(0f, 1f), new Vector2(86f, y), new Vector2(156f, 54f));
                Ui.Panel(key, UiPalette.WithAlpha(UiPalette.Sky, 0.14f), 0.7f);
                Ui.Text(Ui.Fill(key, "Label", 6f), set[i].Key, 26, UiPalette.Sky,
                    TextAnchor.MiddleCenter, FontStyle.Bold);

                Ui.Text(Ui.Box(rows, $"What {i}", new Vector2(0f, 1f), new Vector2(326f, y),
                        new Vector2(300f, 62f)),
                    set[i].What, 23, UiPalette.Ink, TextAnchor.MiddleLeft);
            }
        }
    }
}
