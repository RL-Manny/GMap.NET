using System;

namespace GMap.NET.Internals
{
    /// <summary>
    ///     struct for drawing tile
    /// </summary>
    internal struct DrawTile : IEquatable<DrawTile>, IComparable<DrawTile>
    {
        public GPoint PosXY;
        public GPoint PosPixel;
        public double DistanceSqr;

        public override string ToString()
        {
            return PosXY + ", px: " + PosPixel;
        }

        #region IEquatable<DrawTile> Members

        public bool Equals(DrawTile other)
        {
            // where it is drawn counts as well as which tile it is, because on a wrapping map the
            // same tile appears once in every repeat of the world that is on screen
            return PosXY == other.PosXY && PosPixel == other.PosPixel;
        }

        #endregion

        #region IComparable<DrawTile> Members

        public int CompareTo(DrawTile other)
        {
            return other.DistanceSqr.CompareTo(DistanceSqr);
        }

        #endregion
    }
}
