using UnityEngine;

namespace ARCWT.Teaching
{
    /// <summary>
    /// Maps the character box - the unit square character data is authored in - onto the paper.
    ///
    /// The box is placed as a SQUARE IN METRES (side = fill * min(paperWidth, paperHeight)),
    /// which is why arbitrary paper rectangles never distort the glyph. Because the two paper
    /// axes have different physical scale, a square in metres is NOT a square in normalized
    /// paper units, so the half-extents are computed per axis.
    ///
    /// Character data therefore stays in the character box, and everything physical is derived.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class CharacterPlacement : MonoBehaviour
    {
        [SerializeField] PaperSurface paper;

        [Tooltip("Fraction of the paper's shorter side occupied by the character box.")]
        [Range(0.05f, 1f)]
        [SerializeField] float fill = 0.8f;

        [Tooltip("Where the character box is centred, in normalized paper coordinates.")]
        [SerializeField] Vector2 centerNormalized = new Vector2(0.5f, 0.5f);

        public PaperSurface Paper
        {
            get
            {
                if (paper == null) paper = GetComponentInParent<PaperSurface>();
                return paper;
            }
        }

        public float Fill => fill;
        public Vector2 CenterNormalized => centerNormalized;

        /// <summary>Side of the character box in metres.</summary>
        public float SideMeters
        {
            get
            {
                var p = Paper;
                if (p == null) return 0f;
                return fill * Mathf.Min(p.WidthMeters, p.HeightMeters);
            }
        }

        bool TryHalfExtents(out Vector2 half)
        {
            half = Vector2.zero;
            var p = Paper;
            if (p == null) return false;
            var halfSide = SideMeters * 0.5f;
            half = new Vector2(halfSide / p.WidthMeters, halfSide / p.HeightMeters);
            return true;
        }

        /// <summary>Character box (0..1) -> normalized paper (0..1).</summary>
        public Vector2 CharacterToPaper(Vector2 character)
        {
            if (!TryHalfExtents(out var half)) return character;
            return new Vector2(
                centerNormalized.x + (character.x - 0.5f) * 2f * half.x,
                centerNormalized.y + (character.y - 0.5f) * 2f * half.y);
        }

        /// <summary>Normalized paper (0..1) -> character box (0..1). Values may fall outside 0..1.</summary>
        public Vector2 PaperToCharacter(Vector2 paperNormalized)
        {
            if (!TryHalfExtents(out var half)) return paperNormalized;
            if (half.x <= Mathf.Epsilon || half.y <= Mathf.Epsilon) return paperNormalized;
            return new Vector2(
                (paperNormalized.x - centerNormalized.x) / (2f * half.x) + 0.5f,
                (paperNormalized.y - centerNormalized.y) / (2f * half.y) + 0.5f);
        }

        public Vector3 CharacterToLocal3(Vector2 character, float liftMeters = 0f)
        {
            var p = Paper;
            return p == null
                ? Vector3.zero
                : p.NormalizedToLocal3(CharacterToPaper(character), liftMeters);
        }

        public Vector3 CharacterToWorld(Vector2 character, float liftMeters = 0f)
        {
            var p = Paper;
            return p == null
                ? Vector3.zero
                : p.NormalizedToWorld(CharacterToPaper(character), liftMeters);
        }
    }
}
