using System;
using System.Collections.Generic;
using UnityEngine;

namespace ARCWT.Teaching
{
    /// <summary>
    /// One stroke: an ordered polyline in CHARACTER BOX coordinates,
    /// (0,0) bottom-left .. (1,1) top-right. No metres, no pixels, no paper aspect ratio.
    /// </summary>
    [Serializable]
    public sealed class StrokeDefinition
    {
        [SerializeField] string name;
        [SerializeField] Vector2[] points;

        public StrokeDefinition(string name, params Vector2[] points)
        {
            this.name = name;
            this.points = points ?? Array.Empty<Vector2>();
        }

        public string Name => name;
        public IReadOnlyList<Vector2> Points => points;
        public int PointCount => points == null ? 0 : points.Length;
        public Vector2 Start => points[0];
        public Vector2 End => points[points.Length - 1];
    }

    /// <summary>An ordered set of strokes making up one character.</summary>
    public sealed class CharacterDefinition
    {
        public CharacterDefinition(string glyph, string pinyin, string meaning,
            IReadOnlyList<StrokeDefinition> strokes)
        {
            Glyph = glyph;
            Pinyin = pinyin;
            Meaning = meaning;
            Strokes = strokes;
        }

        /// <summary>The hanzi itself, e.g. "木".</summary>
        public string Glyph { get; }

        /// <summary>Pinyin with tone marks, e.g. "mù".</summary>
        public string Pinyin { get; }

        /// <summary>Short English meaning, e.g. "wood".</summary>
        public string Meaning { get; }

        public IReadOnlyList<StrokeDefinition> Strokes { get; }
        public int StrokeCount => Strokes?.Count ?? 0;

        public override string ToString() => $"{Glyph} ({Pinyin}, {Meaning}) - {StrokeCount} strokes";
    }

    /// <summary>
    /// Source of character data. Adding characters means adding to a library, never touching
    /// the recorder, the evaluator, the teaching state machine or the renderers.
    /// </summary>
    public interface ICharacterLibrary
    {
        /// <summary>Glyphs in teaching order (simple first).</summary>
        IReadOnlyList<string> Glyphs { get; }

        int Count { get; }

        bool TryGet(string glyph, out CharacterDefinition character);

        /// <summary>Zero-based lookup used by the development selector.</summary>
        bool TryGetAt(int index, out CharacterDefinition character);
    }

    /// <summary>
    /// Teaching characters with ordered median paths from Hanzi Writer Data: the original five
    /// (一 十 大 木 永) followed by the picture-lesson characters.
    /// Provenance and the Arphic Public License are bundled in StreamingAssets/HanziWriterData.
    /// These centerlines teach stroke structure and direction, not brush pressure or outlines.
    /// Coordinates are normalized: (0,0) bottom-left, (1,1) top-right, y up.
    /// </summary>
    public sealed class BuiltInCharacterLibrary : ICharacterLibrary
    {
        public const string Yi = "一";
        public const string Shi = "十";
        public const string Da = "大";
        public const string Mu = "木";
        public const string Yong = "永";
        public const string Ren = "人";
        public const string Shan = "山";
        public const string Ri = "日";
        public const string Yue = "月";
        public const string Shui = "水";
        public const string Huo = "火";
        public const string Lin = "林";
        public const string Sen = "森";
        public const string Quan = "犬";
        public const string Gou = "狗";
        public const string Mao = "猫";
        public const string Yu = "鱼";
        public const string Niao = "鸟";

        readonly Dictionary<string, CharacterDefinition> characters =
            new Dictionary<string, CharacterDefinition>();
        readonly List<string> glyphs = new List<string>();

        public BuiltInCharacterLibrary()
        {
            // Teaching order: fewest strokes first.
            Add(CreateYi());
            Add(CreateShi());
            Add(CreateDa());
            Add(CreateMu());
            Add(CreateYong());

            // Picture lessons. Appended after the original five so the 1-5 development keys
            // and existing lab notes keep their meaning.
            Add(new CharacterDefinition(Ren, "rén", "person", BuiltInStrokeData.Ren()));
            Add(new CharacterDefinition(Shan, "shān", "mountain", BuiltInStrokeData.Shan()));
            Add(new CharacterDefinition(Ri, "rì", "sun", BuiltInStrokeData.Ri()));
            Add(new CharacterDefinition(Yue, "yuè", "moon", BuiltInStrokeData.Yue()));
            Add(new CharacterDefinition(Shui, "shuǐ", "water", BuiltInStrokeData.Shui()));
            Add(new CharacterDefinition(Huo, "huǒ", "fire", BuiltInStrokeData.Huo()));
            Add(new CharacterDefinition(Lin, "lín", "woods", BuiltInStrokeData.Lin()));
            Add(new CharacterDefinition(Sen, "sēn", "forest", BuiltInStrokeData.Sen()));
            Add(new CharacterDefinition(Quan, "quǎn", "dog", BuiltInStrokeData.Quan()));
            Add(new CharacterDefinition(Gou, "gǒu", "dog", BuiltInStrokeData.Gou()));
            Add(new CharacterDefinition(Mao, "māo", "cat", BuiltInStrokeData.Mao()));
            Add(new CharacterDefinition(Yu, "yú", "fish", BuiltInStrokeData.Yu()));
            Add(new CharacterDefinition(Niao, "niǎo", "bird", BuiltInStrokeData.Niao()));
        }

        void Add(CharacterDefinition character)
        {
            characters[character.Glyph] = character;
            if (!glyphs.Contains(character.Glyph)) glyphs.Add(character.Glyph);
        }

        public IReadOnlyList<string> Glyphs => glyphs;
        public int Count => glyphs.Count;

        public bool TryGet(string glyph, out CharacterDefinition character) =>
            characters.TryGetValue(glyph ?? string.Empty, out character);

        public bool TryGetAt(int index, out CharacterDefinition character)
        {
            character = null;
            if (index < 0 || index >= glyphs.Count) return false;
            return characters.TryGetValue(glyphs[index], out character);
        }

        static CharacterDefinition CreateYi() =>
            new CharacterDefinition(Yi, "yī", "one", BuiltInStrokeData.Yi());

        static CharacterDefinition CreateShi() =>
            new CharacterDefinition(Shi, "shí", "ten", BuiltInStrokeData.Shi());

        static CharacterDefinition CreateDa() =>
            new CharacterDefinition(Da, "dà", "big", BuiltInStrokeData.Da());

        static CharacterDefinition CreateMu() =>
            new CharacterDefinition(Mu, "mù", "wood", BuiltInStrokeData.Mu());

        static CharacterDefinition CreateYong() =>
            new CharacterDefinition(Yong, "yǒng", "forever", BuiltInStrokeData.Yong());
    }
}
