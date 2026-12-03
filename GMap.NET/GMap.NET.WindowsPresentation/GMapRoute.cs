using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace GMap.NET.WindowsPresentation
{
    public interface IShapable
    {
        List<PointLatLng> Points
        {
            get;
            set;
        }

        Path CreatePath(List<Point> localPath, bool addBlurEffect);
    }

    public class GMapRoute : GMapMarker, IShapable
    {
        public List<PointLatLng> Points { get; set; }

        #region -- render cache --

        // World pixel coordinates of Points at CacheZoom. They only depend on the zoom, as panning
        // just shifts them, so they are worked out once per zoom and reused - converting lat/lng
        // costs a Sin and a Log per point, far too much to redo on every pan.
        internal int CacheZoom = int.MinValue;
        internal int CacheCount = -1;
        internal double[] CacheX;
        internal double[] CacheY;

        // How far east and west the cached coordinates reach. On a wrapping map they can fall
        // outside the world, because a route crossing the anti-meridian is kept as one continuous
        // run rather than jumping back across the map. Used to work out which repeats of the world
        // the route could show up in.
        internal double CacheMinX;
        internal double CacheMaxX;
        internal bool CacheWrapped;

        // The box the geometry was clipped to. The shape holds every part of the route inside it,
        // so it stays correct until the view leaves the box or the zoom changes.
        internal bool GeometryValid;
        internal double ClipMinX;
        internal double ClipMinY;
        internal double ClipMaxX;
        internal double ClipMaxY;
        internal double GeometryScale;
        internal bool GeometryRotated;
        internal PointLatLng GeometryAnchor;

        // Which repeat of the world the geometry was built for, and the anchor's world x it was
        // worked out from. The shape's position on the canvas comes from the anchor, so if the view
        // moves far enough that the anchor belongs in a different repeat, the geometry has to be
        // rebuilt or it would jump a whole world sideways.
        internal double GeometryWorldOffset;
        internal double GeometryAnchorWorldX;

        /// <summary>
        ///     throws away the cached coordinates and geometry so they are rebuilt on the next
        ///     render. call after changing <see cref="Points" />
        /// </summary>
        public void InvalidateCache()
        {
            CacheZoom = int.MinValue;
            CacheCount = -1;
            CacheX = null;
            CacheY = null;
            GeometryValid = false;
        }

        #endregion

        public GMapRoute(IEnumerable<PointLatLng> points)
        {
            Points = new List<PointLatLng>(points);
        }

        public override void Clear()
        {
            base.Clear();
            Points.Clear();
            InvalidateCache();
        }

        /// <summary>
        ///     creates path from list of points, for performance set addBlurEffect to false
        /// </summary>
        /// <returns></returns>
        public virtual Path CreatePath(List<Point> localPath, bool addBlurEffect)
        {
            // Create a StreamGeometry to use to specify myPath.
            var geometry = new StreamGeometry();

            using (var ctx = geometry.Open())
            {
                ctx.BeginFigure(localPath[0], false, false);
                // Draw a line to the next specified point.
                ctx.PolyLineTo(localPath, true, true);
            }

            // Freeze the geometry (make it unmodifiable)
            // for additional performance benefits.
            geometry.Freeze();
            // Create a path to draw a geometry with.
            var myPath = new Path();
            {
                // Specify the shape of the Path using the StreamGeometry.
                myPath.Data = geometry;

                if (addBlurEffect)
                {
                    var ef = new BlurEffect();
                    {
                        ef.KernelType = KernelType.Gaussian;
                        ef.Radius = 3.0;
                        ef.RenderingBias = RenderingBias.Performance;
                    }
                    myPath.Effect = ef;
                }

                myPath.Stroke = Brushes.Navy;
                myPath.StrokeThickness = 5;
                myPath.StrokeLineJoin = PenLineJoin.Round;
                myPath.StrokeStartLineCap = PenLineCap.Triangle;
                myPath.StrokeEndLineCap = PenLineCap.Square;
                myPath.Opacity = 0.6;
                myPath.IsHitTestVisible = false;
            }
            return myPath;
        }
    }
}
