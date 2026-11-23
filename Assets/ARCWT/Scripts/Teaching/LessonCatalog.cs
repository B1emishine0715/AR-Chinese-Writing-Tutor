using System;
using System.Collections.Generic;
using UnityEngine;

namespace ARCWT.Teaching
{
    /// <summary>One character inside a picture lesson, with the story that makes it memorable.</summary>
    public sealed class LessonCharacter
    {
        public LessonCharacter(string glyph, string story, bool isChallenge = false)
        {
            Glyph = glyph;
            Story = story;
            IsChallenge = isChallenge;
        }

        public string Glyph { get; }

        /// <summary>One short sentence linking the picture to the character's shape.</summary>
        public string Story { get; }

        /// <summary>Optional, harder follow-up (for example the everyday word after the pictograph).</summary>
        public bool IsChallenge { get; }
    }

    /// <summary>
    /// A themed picture lesson: the learner chooses the picture (a tree, a dog), then writes the
    /// pictograph it became, and optionally the everyday word that grew out of it.
    /// </summary>
    public sealed class LessonDefinition
    {
        public LessonDefinition(string id, string title, string subtitle, Color accent,
            IReadOnlyList<Vector2[]> picture, params LessonCharacter[] characters)
        {
            Id = id;
            Title = title;
            Subtitle = subtitle;
            Accent = accent;
            Picture = picture ?? Array.Empty<Vector2[]>();
            Characters = characters ?? Array.Empty<LessonCharacter>();
        }

        public string Id { get; }
        public string Title { get; }
        public string Subtitle { get; }
        public Color Accent { get; }

        /// <summary>Line-art polylines in a (0,0)-(1,1) box, y up, drawn on the gallery card.</summary>
        public IReadOnlyList<Vector2[]> Picture { get; }

        public IReadOnlyList<LessonCharacter> Characters { get; }
        public int Count => Characters.Count;

        public int IndexOf(string glyph)
        {
            for (int i = 0; i < Characters.Count; i++)
                if (Characters[i].Glyph == glyph) return i;
            return -1;
        }

        /// <summary>Glyphs in teaching order, used as the X/Y and "next" playlist.</summary>
        public IReadOnlyList<string> Glyphs
        {
            get
            {
                var list = new List<string>(Characters.Count);
                foreach (var c in Characters) list.Add(c.Glyph);
                return list;
            }
        }
    }

    /// <summary>
    /// The picture lessons offered in the gallery. Every glyph here must exist in
    /// <see cref="BuiltInCharacterLibrary"/>; the play-mode suite checks that.
    /// Pictographs first, the challenge word second, so a lab session can stop early and
    /// still have finished something meaningful.
    /// </summary>
    public static class LessonCatalog
    {
        static readonly Color Jade = new Color(0.20f, 0.62f, 0.45f);
        static readonly Color Slate = new Color(0.36f, 0.42f, 0.62f);
        static readonly Color Amber = new Color(0.93f, 0.62f, 0.15f);
        static readonly Color Sky = new Color(0.22f, 0.56f, 0.85f);
        static readonly Color Vermilion = new Color(0.85f, 0.27f, 0.17f);
        static readonly Color Plum = new Color(0.58f, 0.36f, 0.66f);
        static readonly Color Earth = new Color(0.62f, 0.44f, 0.28f);
        static readonly Color Teal = new Color(0.12f, 0.58f, 0.62f);
        static readonly Color Rose = new Color(0.85f, 0.40f, 0.52f);
        static readonly Color Ink = new Color(0.25f, 0.25f, 0.30f);

        static readonly LessonDefinition[] lessons =
        {
            new LessonDefinition("tree", "Tree & Forest", "One tree, two trees, three trees", Jade,
                Pictograms.Forest(),
                new LessonCharacter(BuiltInCharacterLibrary.Mu,
                    "A tree: a trunk, branches reaching out and roots below."),
                new LessonCharacter(BuiltInCharacterLibrary.Lin,
                    "Two trees side by side make the woods."),
                new LessonCharacter(BuiltInCharacterLibrary.Sen,
                    "Three trees together: a whole forest!", isChallenge: true)),

            new LessonDefinition("mountain", "Mountain", "Three peaks", Slate,
                Pictograms.Mountain(),
                new LessonCharacter(BuiltInCharacterLibrary.Shan,
                    "Three peaks rising from the ground; the middle one is tallest.")),

            new LessonDefinition("sky", "Sun & Moon", "Day and night", Amber,
                Pictograms.SunAndMoon(),
                new LessonCharacter(BuiltInCharacterLibrary.Ri,
                    "Once a round sun with a dot of light. The brush made it square."),
                new LessonCharacter(BuiltInCharacterLibrary.Yue,
                    "A crescent moon standing up, with two beams of light inside.")),

            new LessonDefinition("water", "Water", "A flowing river", Sky,
                Pictograms.Water(),
                new LessonCharacter(BuiltInCharacterLibrary.Shui,
                    "A stream down the middle, splashing out to both sides.")),

            new LessonDefinition("fire", "Fire", "Dancing flames", Vermilion,
                Pictograms.Fire(),
                new LessonCharacter(BuiltInCharacterLibrary.Huo,
                    "Flames leaping up, with a spark jumping off each side.")),

            new LessonDefinition("people", "People", "Small person, big person", Plum,
                Pictograms.Person(),
                new LessonCharacter(BuiltInCharacterLibrary.Ren,
                    "A person walking, seen from the side: two legs."),
                new LessonCharacter(BuiltInCharacterLibrary.Da,
                    "The same person stretching their arms out wide: big!")),

            new LessonDefinition("dog", "Dog", "Woof!", Earth,
                Pictograms.Dog(),
                new LessonCharacter(BuiltInCharacterLibrary.Quan,
                    "A dog standing up tall; the little dot is its ear."),
                new LessonCharacter(BuiltInCharacterLibrary.Gou,
                    "The everyday word: the animal side 犭 plus 句 for the sound gǒu.",
                    isChallenge: true)),

            new LessonDefinition("cat", "Cat", "Meow!", Rose,
                Pictograms.Cat(),
                new LessonCharacter(BuiltInCharacterLibrary.Mao,
                    "Animal side 犭 plus 苗 (miáo). Say māo: it sounds like a meow!",
                    isChallenge: true)),

            new LessonDefinition("fish", "Fish", "Swimming", Teal,
                Pictograms.Fish(),
                new LessonCharacter(BuiltInCharacterLibrary.Yu,
                    "Head on top, a scaly body in the middle, the tail as the last line.")),

            new LessonDefinition("bird", "Bird", "Tweet!", Jade,
                Pictograms.Bird(),
                new LessonCharacter(BuiltInCharacterLibrary.Niao,
                    "A bird's head with a dot for the eye, its body and a tail.")),

            new LessonDefinition("basics", "Brush Basics", "Classic strokes", Ink,
                Pictograms.Brush(),
                new LessonCharacter(BuiltInCharacterLibrary.Yi,
                    "One horizontal line means one."),
                new LessonCharacter(BuiltInCharacterLibrary.Shi,
                    "A cross: one line across and one down means ten."),
                new LessonCharacter(BuiltInCharacterLibrary.Yong,
                    "\"Forever\": calligraphers practise it because it holds the classic strokes.",
                    isChallenge: true)),
        };

        public static IReadOnlyList<LessonDefinition> All => lessons;

        public static bool TryGet(string id, out LessonDefinition lesson)
        {
            foreach (var l in lessons)
                if (l.Id == id) { lesson = l; return true; }
            lesson = null;
            return false;
        }

        /// <summary>The first lesson that teaches <paramref name="glyph"/>, if any.</summary>
        public static LessonDefinition FindByGlyph(string glyph)
        {
            foreach (var l in lessons)
                if (l.IndexOf(glyph) >= 0) return l;
            return null;
        }
    }

    /// <summary>
    /// Hand-drawn line art for the gallery, as polylines in a (0,0)-(1,1) box, y up.
    /// Authored in code rather than imported as images, so the project still ships no
    /// third-party art and every card renders on any device.
    /// </summary>
    public static class Pictograms
    {
        static Vector2 V(float x, float y) => new Vector2(x, y);

        public static Vector2[] Circle(float cx, float cy, float r, int segments = 28) =>
            Ellipse(cx, cy, r, r, segments);

        public static Vector2[] Ellipse(float cx, float cy, float rx, float ry, int segments = 28)
        {
            var points = new Vector2[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                points[i] = V(cx + Mathf.Cos(a) * rx, cy + Mathf.Sin(a) * ry);
            }
            return points;
        }

        /// <summary>Arc from <paramref name="fromDeg"/> to <paramref name="toDeg"/>, counter-clockwise.</summary>
        public static Vector2[] Arc(float cx, float cy, float r, float fromDeg, float toDeg, int segments = 16)
        {
            var points = new Vector2[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float a = Mathf.Lerp(fromDeg, toDeg, i / (float)segments) * Mathf.Deg2Rad;
                points[i] = V(cx + Mathf.Cos(a) * r, cy + Mathf.Sin(a) * r);
            }
            return points;
        }

        static void Tree(List<Vector2[]> art, float cx, float ground, float s)
        {
            art.Add(new[] { V(cx, ground), V(cx, ground + 0.42f * s) });                       // trunk
            art.Add(Circle(cx, ground + 0.55f * s, 0.2f * s, 24));                              // crown
            art.Add(new[] { V(cx, ground + 0.34f * s), V(cx - 0.11f * s, ground + 0.46f * s) }); // branch
            art.Add(new[] { V(cx, ground + 0.40f * s), V(cx + 0.11f * s, ground + 0.52f * s) }); // branch
            art.Add(new[] { V(cx, ground), V(cx - 0.09f * s, ground - 0.05f * s) });            // roots
            art.Add(new[] { V(cx, ground), V(cx + 0.09f * s, ground - 0.05f * s) });
        }

        public static IReadOnlyList<Vector2[]> Forest()
        {
            var art = new List<Vector2[]>();
            Tree(art, 0.24f, 0.16f, 0.62f);
            Tree(art, 0.76f, 0.16f, 0.62f);
            Tree(art, 0.50f, 0.22f, 0.95f);
            art.Add(new[] { V(0.05f, 0.1f), V(0.95f, 0.1f) });
            return art;
        }

        public static IReadOnlyList<Vector2[]> Mountain() => new[]
        {
            new[] { V(0.04f, 0.14f), V(0.24f, 0.52f), V(0.36f, 0.36f), V(0.5f, 0.84f),
                    V(0.64f, 0.38f), V(0.75f, 0.56f), V(0.96f, 0.14f) },
            new[] { V(0.43f, 0.6f), V(0.48f, 0.55f), V(0.52f, 0.6f), V(0.57f, 0.56f) },  // snow line
            new[] { V(0.02f, 0.14f), V(0.98f, 0.14f) },
            Circle(0.83f, 0.82f, 0.06f, 16),                                            // little sun
        };

        public static IReadOnlyList<Vector2[]> SunAndMoon()
        {
            var art = new List<Vector2[]> { Circle(0.32f, 0.64f, 0.14f) };
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f;
                var d = V(Mathf.Cos(a), Mathf.Sin(a));
                art.Add(new[] { V(0.32f, 0.64f) + d * 0.19f, V(0.32f, 0.64f) + d * 0.26f });
            }
            art.Add(Arc(0.70f, 0.34f, 0.18f, 60f, 300f, 20));                          // crescent
            art.Add(Arc(0.78f, 0.36f, 0.14f, 85f, 275f, 18));
            art.Add(new[] { V(0.88f, 0.62f), V(0.92f, 0.62f) });                       // twinkles
            art.Add(new[] { V(0.9f, 0.6f), V(0.9f, 0.64f) });
            return art;
        }

        static Vector2[] Wave(float y, float amplitude, float x0, float x1, int segments = 24)
        {
            var points = new Vector2[segments + 1];
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                points[i] = V(Mathf.Lerp(x0, x1, t), y + Mathf.Sin(t * Mathf.PI * 3f) * amplitude);
            }
            return points;
        }

        public static IReadOnlyList<Vector2[]> Water() => new[]
        {
            Wave(0.14f, 0.045f, 0.06f, 0.94f),
            Wave(0.30f, 0.045f, 0.1f, 0.9f),
            Wave(0.46f, 0.045f, 0.16f, 0.84f),
            // A droplet above the waves.
            new[] { V(0.5f, 0.94f), V(0.43f, 0.8f), V(0.42f, 0.74f), V(0.45f, 0.68f), V(0.5f, 0.66f),
                    V(0.55f, 0.68f), V(0.58f, 0.74f), V(0.57f, 0.8f), V(0.5f, 0.94f) },
        };

        public static IReadOnlyList<Vector2[]> Fire() => new[]
        {
            new[] { V(0.5f, 0.1f), V(0.32f, 0.2f), V(0.26f, 0.4f), V(0.34f, 0.6f), V(0.4f, 0.52f),
                    V(0.44f, 0.76f), V(0.5f, 0.92f), V(0.56f, 0.72f), V(0.62f, 0.8f), V(0.7f, 0.58f),
                    V(0.74f, 0.38f), V(0.67f, 0.2f), V(0.5f, 0.1f) },
            new[] { V(0.5f, 0.18f), V(0.42f, 0.28f), V(0.44f, 0.42f), V(0.5f, 0.52f), V(0.56f, 0.42f),
                    V(0.58f, 0.28f), V(0.5f, 0.18f) },
            new[] { V(0.18f, 0.62f), V(0.14f, 0.72f) },                                 // sparks
            new[] { V(0.82f, 0.62f), V(0.86f, 0.72f) },
            new[] { V(0.2f, 0.08f), V(0.8f, 0.08f) },
        };

        public static IReadOnlyList<Vector2[]> Person() => new[]
        {
            Circle(0.36f, 0.8f, 0.07f, 18),
            new[] { V(0.36f, 0.72f), V(0.36f, 0.44f) },
            new[] { V(0.36f, 0.44f), V(0.26f, 0.14f) },
            new[] { V(0.36f, 0.44f), V(0.46f, 0.14f) },
            new[] { V(0.36f, 0.64f), V(0.28f, 0.48f) },
            new[] { V(0.36f, 0.64f), V(0.44f, 0.5f) },
            // Big person: arms wide.
            Circle(0.72f, 0.82f, 0.06f, 18),
            new[] { V(0.72f, 0.75f), V(0.72f, 0.44f) },
            new[] { V(0.56f, 0.64f), V(0.88f, 0.64f) },
            new[] { V(0.72f, 0.44f), V(0.6f, 0.14f) },
            new[] { V(0.72f, 0.44f), V(0.84f, 0.14f) },
        };

        public static IReadOnlyList<Vector2[]> Dog() => new[]
        {
            new[] { V(0.66f, 0.6f), V(0.3f, 0.6f), V(0.25f, 0.5f), V(0.3f, 0.42f), V(0.64f, 0.42f) },
            new[] { V(0.32f, 0.42f), V(0.31f, 0.16f) },
            new[] { V(0.40f, 0.42f), V(0.41f, 0.16f) },
            new[] { V(0.58f, 0.42f), V(0.57f, 0.16f) },
            new[] { V(0.65f, 0.42f), V(0.66f, 0.16f) },
            new[] { V(0.66f, 0.6f), V(0.72f, 0.74f), V(0.84f, 0.75f), V(0.9f, 0.68f), V(0.86f, 0.63f),
                    V(0.76f, 0.62f), V(0.7f, 0.54f), V(0.64f, 0.42f) },
            new[] { V(0.73f, 0.75f), V(0.7f, 0.88f), V(0.79f, 0.77f) },               // ear
            new[] { V(0.27f, 0.58f), V(0.16f, 0.72f), V(0.12f, 0.7f) },               // tail
            Circle(0.8f, 0.7f, 0.012f, 8),
            new[] { V(0.05f, 0.15f), V(0.95f, 0.15f) },
        };

        public static IReadOnlyList<Vector2[]> Cat() => new[]
        {
            Circle(0.5f, 0.64f, 0.16f, 28),
            new[] { V(0.38f, 0.74f), V(0.37f, 0.92f), V(0.47f, 0.8f) },               // ears
            new[] { V(0.53f, 0.8f), V(0.63f, 0.92f), V(0.62f, 0.74f) },
            Circle(0.44f, 0.67f, 0.018f, 8),
            Circle(0.56f, 0.67f, 0.018f, 8),
            new[] { V(0.48f, 0.6f), V(0.5f, 0.58f), V(0.52f, 0.6f) },                 // nose
            new[] { V(0.4f, 0.6f), V(0.24f, 0.63f) },                                 // whiskers
            new[] { V(0.4f, 0.57f), V(0.25f, 0.54f) },
            new[] { V(0.6f, 0.6f), V(0.76f, 0.63f) },
            new[] { V(0.6f, 0.57f), V(0.75f, 0.54f) },
            Arc(0.5f, 0.28f, 0.2f, -10f, 190f, 20),                                    // body
            new[] { V(0.3f, 0.25f), V(0.3f, 0.1f), V(0.7f, 0.1f), V(0.7f, 0.25f) },
            new[] { V(0.7f, 0.14f), V(0.84f, 0.18f), V(0.9f, 0.32f), V(0.86f, 0.42f) }, // tail
        };

        public static IReadOnlyList<Vector2[]> Fish() => new[]
        {
            // Lens-shaped body from (0.15, 0.5) to (0.75, 0.5), 0.16 tall on each side.
            Arc(0.45f, 0.299f, 0.361f, 33.8f, 146.2f, 20),                             // upper body
            Arc(0.45f, 0.701f, 0.361f, 213.8f, 326.2f, 20),                            // lower body
            new[] { V(0.75f, 0.5f), V(0.92f, 0.66f), V(0.9f, 0.34f), V(0.75f, 0.5f) },
            Circle(0.26f, 0.54f, 0.025f, 10),
            Arc(0.2f, 0.5f, 0.14f, -38f, 38f, 8),                                      // gill
            Arc(0.48f, 0.5f, 0.06f, -60f, 60f, 6),                                     // scales
            Arc(0.58f, 0.5f, 0.06f, -60f, 60f, 6),
            Circle(0.12f, 0.72f, 0.025f, 10),                                          // bubbles
            Circle(0.08f, 0.84f, 0.018f, 10),
        };

        public static IReadOnlyList<Vector2[]> Bird() => new[]
        {
            Ellipse(0.46f, 0.46f, 0.2f, 0.13f, 28),
            Circle(0.68f, 0.64f, 0.09f, 20),
            new[] { V(0.76f, 0.67f), V(0.88f, 0.63f), V(0.76f, 0.6f) },
            Circle(0.7f, 0.66f, 0.014f, 8),
            Arc(0.44f, 0.56f, 0.12f, 200f, 330f, 12),                                  // wing
            new[] { V(0.27f, 0.5f), V(0.1f, 0.62f), V(0.13f, 0.48f), V(0.27f, 0.42f) },
            new[] { V(0.44f, 0.33f), V(0.42f, 0.16f) },
            new[] { V(0.52f, 0.33f), V(0.54f, 0.16f) },
            new[] { V(0.3f, 0.14f), V(0.7f, 0.14f) },                                  // branch
        };

        public static IReadOnlyList<Vector2[]> Brush() => new[]
        {
            new[] { V(0.72f, 0.92f), V(0.5f, 0.5f) },                                  // handle
            new[] { V(0.76f, 0.9f), V(0.54f, 0.48f) },
            new[] { V(0.5f, 0.5f), V(0.54f, 0.48f) },
            new[] { V(0.5f, 0.5f), V(0.42f, 0.38f), V(0.4f, 0.3f), V(0.47f, 0.36f), V(0.54f, 0.48f) },
            new[] { V(0.1f, 0.18f), V(0.3f, 0.2f), V(0.55f, 0.22f), V(0.8f, 0.2f), V(0.9f, 0.16f) },
            new[] { V(0.14f, 0.08f), V(0.86f, 0.08f) },
        };
    }
}
