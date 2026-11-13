using System;
using UnityEngine;

namespace ARCWT.Teaching
{
    /// <summary>
    /// The single seam between writing hardware and the teaching system.
    ///
    /// Everything downstream (recorder, evaluator, teaching state) depends only on this.
    /// Implementations may be a mouse on a PC, a tracked pen on a headset, or a scripted
    /// source in a test - the teaching system cannot tell the difference.
    ///
    /// All coordinates are NORMALIZED PAPER coordinates: (0,0) bottom-left .. (1,1) top-right.
    /// Implementations must not report points that fall outside the sheet.
    /// </summary>
    public interface ICancellableWritingInputSource
    {
        event Action PointerCancelled;
    }

    public interface IWritingInputSource
    {
        /// <summary>Human-readable name of the source, for the debug HUD.</summary>
        string SourceName { get; }

        /// <summary>
        /// Whether this source actually measures the physical pen, or only stands in for it.
        /// The HUD and feedback key off
        /// this so a proxy result is never presented as real pen recognition.
        /// </summary>
        WritingInputFidelity Fidelity { get; }

        /// <summary>True while a stroke is being drawn (pointer held down).</summary>
        bool IsWriting { get; }

        /// <summary>True when <see cref="NormalizedPoint"/> refers to a point on the paper this frame.</summary>
        bool HasValidPoint { get; }

        /// <summary>Most recent valid point, in normalized paper coordinates.</summary>
        Vector2 NormalizedPoint { get; }

        /// <summary>A stroke started, at the given normalized paper point.</summary>
        event Action<Vector2> PointerDown;

        /// <summary>The pointer moved to a new valid normalized paper point while writing.</summary>
        event Action<Vector2> PointerMoved;

        /// <summary>The stroke ended.</summary>
        event Action PointerUp;
    }
}
