using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using GMap.NET.MapProviders;
using GMap.NET.Projections;
#if NETFRAMEWORK
using System.Collections.Concurrent;
#endif

namespace GMap.NET.Internals
{
    /// <summary>
    ///     internal map control core
    /// </summary>
    internal sealed class Core : IDisposable
    {
        internal PointLatLng _position;
        private GPoint _positionPixel;

        internal GPoint RenderOffset;
        internal GPoint CenterTileXYLocation;
        private GPoint _centerTileXYLocationLast;
        private GPoint _dragPoint;
        internal GPoint CompensationOffset;

        internal GPoint MouseDown;
        internal GPoint MouseCurrent;
        internal GPoint MouseLastZoom;
        internal GPoint touchCurrent;

        public MouseWheelZoomType MouseWheelZoomType = MouseWheelZoomType.MousePositionAndCenter;
        public bool MouseWheelZoomEnabled = true;

        public PointLatLng? LastLocationInBounds;
        public bool VirtualSizeEnabled = false;

        private GSize _sizeOfMapArea;
        private GSize _minOfTiles;
        private GSize _maxOfTiles;

        internal GRect TileRect;

        internal GRect TileRectBearing;

        //private GRect _currentRegion;
        internal float Bearing = 0;
        public bool IsRotated = false;

        internal bool FillEmptyTiles = true;

        public TileMatrix Matrix = new TileMatrix();

        internal List<DrawTile> TileDrawingList = new List<DrawTile>();
        internal FastReaderWriterLock TileDrawingListLock = new FastReaderWriterLock();

#if !NETFRAMEWORK
        public readonly Stack<LoadTask> TileLoadQueue = new Stack<LoadTask>();
#endif

        static readonly int GThreadPoolSize = 4;

        DateTime _lastTileLoadStart = DateTime.Now;
        DateTime _lastTileLoadEnd = DateTime.Now;
        internal volatile bool IsStarted;
        int _zoom;

        internal double ScaleX = 1;
        internal double ScaleY = 1;

        internal int MaxZoom = 2;
        internal int MinZoom = 2;
        internal int Width;
        internal int Height;

        internal int PxRes100M; // 100 meters
        internal int PxRes1000M; // 1km  
        internal int PxRes10Km; // 10km
        internal int PxRes100Km; // 100km
        internal int PxRes1000Km; // 1000km
        internal int PxRes5000Km; // 5000km

        /// <summary>
        ///     is user dragging map
        /// </summary>
        public bool IsDragging;

        public Core()
        {
            Provider = EmptyProvider.Instance;
        }

        /// <summary>
        ///     map zoom
        /// </summary>
        public int Zoom
        {
            get
            {
                return _zoom;
            }
            set
            {
                if (_zoom != value && !IsDragging)
                {
                    _zoom = value;

                    _minOfTiles = Provider.Projection.GetTileMatrixMinXY(value);
                    _maxOfTiles = Provider.Projection.GetTileMatrixMaxXY(value);

                    _positionPixel = Provider.Projection.FromLatLngToPixel(Position, value);

                    if (IsStarted)
                    {
                        CancelAsyncTasks();

                        Matrix.ClearLevelsBelove(_zoom - LevelsKeepInMemory);
                        Matrix.ClearLevelsAbove(_zoom + LevelsKeepInMemory);

                        lock (FailedLoads)
                        {
                            FailedLoads.Clear();
                            _raiseEmptyTileError = true;
                        }

                        GoToCurrentPositionOnZoom();
                        UpdateBounds();

                        if (OnMapZoomChanged != null)
                        {
                            OnMapZoomChanged();
                        }
                    }
                }
            }
        }

        /// <summary>
        ///     current marker position in pixel coordinates
        /// </summary>
        public GPoint PositionPixel
        {
            get
            {
                return _positionPixel;
            }
        }

        /// <summary>
        ///     current marker position
        /// </summary>
        public PointLatLng Position
        {
            get
            {
                return _position;
            }
            set
            {
                _position = value;
                _positionPixel = Provider.Projection.FromLatLngToPixel(value, Zoom);

                if (IsStarted)
                {
                    if (!IsDragging)
                    {
                        GoToCurrentPosition();
                    }

                    if (OnCurrentPositionChanged != null)
                        OnCurrentPositionChanged(_position);
                }
            }
        }

        private GMapProvider _provider;

        public GMapProvider Provider
        {
            get
            {
                return _provider;
            }
            set
            {
                if (_provider == null || !_provider.Equals(value))
                {
                    bool diffProjection = _provider == null || _provider.Projection != value.Projection;

                    _provider = value;

                    if (!_provider.IsInitialized)
                    {
                        _provider.IsInitialized = true;
                        _provider.OnInitialized();
                    }

                    if (_provider.Projection != null && diffProjection)
                    {
                        TileRect = new GRect(GPoint.Empty, Provider.Projection.TileSize);
                        TileRectBearing = TileRect;
                        if (IsRotated)
                        {
                            TileRectBearing.Inflate(1, 1);
                        }

                        _minOfTiles = Provider.Projection.GetTileMatrixMinXY(Zoom);
                        _maxOfTiles = Provider.Projection.GetTileMatrixMaxXY(Zoom);
                        _positionPixel = Provider.Projection.FromLatLngToPixel(Position, Zoom);
                    }

                    if (IsStarted)
                    {
                        CancelAsyncTasks();
                        if (diffProjection)
                        {
                            OnMapSizeChanged(Width, Height);
                        }

                        ReloadMap();

                        // the zoom range is left alone, as tiles outside the provider's are filled from its nearest
                        // zoom (see AddOutOfRangeImages)

                        //if(provider.MaxZoom.HasValue && maxZoom > provider.MaxZoom)
                        //{
                        //   maxZoom = provider.MaxZoom.Value;
                        //}

                        ZoomToArea = true;

                        if (_provider.Area.HasValue && !_provider.Area.Value.Contains(Position))
                        {
                            SetZoomToFitRect(_provider.Area.Value);
                            ZoomToArea = false;
                        }

                        if (OnMapTypeChanged != null)
                        {
                            OnMapTypeChanged(value);
                        }
                    }
                }
            }
        }

        internal bool ZoomToArea = true;

        /// <summary>
        ///     sets zoom to max to fit rect
        /// </summary>
        /// <param name="rect"></param>
        /// <returns></returns>
        public bool SetZoomToFitRect(RectLatLng rect)
        {
            int mmaxZoom = GetMaxZoomToFitRect(rect);
            if (mmaxZoom > 0)
            {
                var center = new PointLatLng(rect.Lat - rect.HeightLat / 2, rect.Lng + rect.WidthLng / 2);
                Position = center;

                if (mmaxZoom > MaxZoom)
                {
                    mmaxZoom = MaxZoom;
                }

                if (Zoom != mmaxZoom)
                {
                    Zoom = mmaxZoom;
                }

                return true;
            }

            return false;
        }

        /// <summary>
        ///     is polygons enabled
        /// </summary>
        public bool PolygonsEnabled = true;

        /// <summary>
        ///     is routes enabled
        /// </summary>
        public bool RoutesEnabled = true;

        /// <summary>
        ///     is markers enabled
        /// </summary>
        public bool MarkersEnabled = true;

        /// <summary>
        ///     can user drag map
        /// </summary>
        public bool CanDragMap = true;

        /// <summary>
        ///     retry count to get tile
        /// </summary>
        public int RetryLoadTile = 0;

        /// <summary>
        ///     pause between tile retries, in milliseconds
        /// </summary>
        internal const int RetryBackoffMs = 400;

        /// <summary>
        ///     how many zoom levels above the provider's highest a tile is stretched from it, after which a single pixel
        ///     of it covers the whole tile
        /// </summary>
        internal const int MaxStretchedZoomLevels = 8;

        /// <summary>
        ///     how many zoom levels below the provider's lowest a tile is shrunk from it, which takes 4 tiles per level
        /// </summary>
        internal const int MaxShrunkZoomLevels = 2;

        /// <summary>
        ///     true for a one-off failure worth retrying, false when the provider is down or the tile doesn't exist
        /// </summary>
        internal bool ShouldRetryTile(Exception ex)
        {
            // empty result, no error - a quick retry might get it
            if (ex == null)
            {
                return true;
            }

            if (ex is WebException webException)
            {
                if (webException.Response is HttpWebResponse httpResponse)
                {
                    switch ((int)httpResponse.StatusCode)
                    {
                        case 429: // busy / rate limited
                        case 500:
                        case 502:
                        case 503:
                        case 504:
                            return true; // server hiccup
                        default:
                            return false; // 404 / 403 etc. - retry won't help
                    }
                }

                // no response - retry a dropped request, but not an unreachable host
                switch (webException.Status)
                {
                    case WebExceptionStatus.Timeout:
                    case WebExceptionStatus.ReceiveFailure:
                    case WebExceptionStatus.SendFailure:
                    case WebExceptionStatus.ConnectionClosed:
                    case WebExceptionStatus.KeepAliveFailure:
                    case WebExceptionStatus.PipelineFailure:
                        return true;
                    default:
                        return false; // can't resolve / connect - provider is down
                }
            }

            return false;
        }

        /// <summary>
        ///     how many levels of tiles are staying decompressed in memory
        /// </summary>
        public int LevelsKeepInMemory = 5;

        /// <summary>
        ///     map render mode
        /// </summary>
        public RenderMode RenderMode = RenderMode.GDI_PLUS;

        /// <summary>
        ///     occurs when current position is changed
        /// </summary>
        public event PositionChanged OnCurrentPositionChanged;

        /// <summary>
        ///     occurs when tile set load is complete
        /// </summary>
        public event TileLoadComplete OnTileLoadComplete;

        /// <summary>
        ///     occurs when tile set is starting to load
        /// </summary>
        public event TileLoadStart OnTileLoadStart;

        /// <summary>
        ///     occurs on empty tile displayed
        /// </summary>
        public event EmptyTileError OnEmptyTileError;

        /// <summary>
        ///     occurs on map drag
        /// </summary>
        public event MapDrag OnMapDrag;

        /// <summary>
        ///     occurs on map zoom changed
        /// </summary>
        public event MapZoomChanged OnMapZoomChanged;

        /// <summary>
        ///     occurs on map type changed
        /// </summary>
        public event MapTypeChanged OnMapTypeChanged;

        readonly List<Thread> _gThreadPool = new List<Thread>();

        // should be only one pool for multiply controls, any ideas how to fix?
        //static readonly List<Thread> GThreadPool = new List<Thread>();
        // windows forms or wpf
        internal string SystemType;

        internal static int Instances;

        BackgroundWorker _invalidator;

        public BackgroundWorker OnMapOpen()
        {
            if (!IsStarted)
            {
                int x = Interlocked.Increment(ref Instances);
                Debug.WriteLine("OnMapOpen: " + x);

                IsStarted = true;

                if (x == 1)
                {
                    GMaps.Instance.NoMapInstances = false;
                }

                GoToCurrentPosition();

                _invalidator = new BackgroundWorker();
                _invalidator.WorkerSupportsCancellation = true;
                _invalidator.WorkerReportsProgress = true;
                _invalidator.DoWork += InvalidatorWatch;
                _invalidator.RunWorkerAsync();

                //if(x == 1)
                //{
                // first control shown
                //}
            }

            return _invalidator;
        }

        public void OnMapClose()
        {
            Dispose();
        }

        internal readonly object InvalidationLock = new object();
        internal DateTime LastInvalidation = DateTime.Now;

        void InvalidatorWatch(object sender, DoWorkEventArgs e)
        {
            var w = sender as BackgroundWorker;

            var span = TimeSpan.FromMilliseconds(111);
            int spanMs = (int)span.TotalMilliseconds;
            bool skiped = false;
            TimeSpan delta;
            DateTime now;

            while (Refresh != null && (!skiped && Refresh.WaitOne() || Refresh.WaitOne(spanMs, false) || true))
            {
                if (w.CancellationPending)
                    break;

                now = DateTime.Now;
                lock (InvalidationLock)
                {
                    delta = now - LastInvalidation;
                }

                if (delta > span)
                {
                    lock (InvalidationLock)
                    {
                        LastInvalidation = now;
                    }

                    skiped = false;

                    w.ReportProgress(1);
                    Debug.WriteLine("Invalidate delta: " + (int)delta.TotalMilliseconds + "ms");
                }
                else
                {
                    skiped = true;
                }
            }
        }

        /// <summary>
        ///     true when the map scrolls east and west without end, through the anti-meridian. it
        ///     always does when the projection's east and west edges meet; a projection covering only
        ///     a region stops at its edges
        /// </summary>
        internal bool CanWrapX
        {
            get
            {
                return Provider != null
                       && Provider.Projection != null
                       && Provider.Projection.WrapsLongitude;
            }
        }

        /// <summary>
        ///     width of the whole world in pixels at the current zoom. the map repeats every this
        ///     many pixels, which is what makes wrapping possible
        /// </summary>
        internal long WorldWidthPixels
        {
            get
            {
                return Provider.Projection.GetTileMatrixSizePixel(Zoom).Width;
            }
        }

        /// <summary>
        ///     height of the whole world in pixels at the current zoom
        /// </summary>
        internal long WorldHeightPixels
        {
            get
            {
                return Provider.Projection.GetTileMatrixSizePixel(Zoom).Height;
            }
        }

        /// <summary>
        ///     brings a longitude back into -180..180, which means the same place.
        ///     <para>
        ///     Worth doing before projecting, because the projection clamps anything outside that range
        ///     to the edge of the world instead of wrapping it. A caller working out a path eastwards
        ///     can easily produce 181 rather than -179, and once it has been clamped the real position
        ///     cannot be recovered - it shows up as a line pinned to the anti-meridian.
        ///     </para>
        /// </summary>
        internal static PointLatLng WrapLongitude(PointLatLng point)
        {
            if (point.Lng >= -180 && point.Lng <= 180)
            {
                return point;
            }

            return new PointLatLng(point.Lat, WrapLongitude(point.Lng));
        }

        /// <summary>
        ///     brings a longitude back into -180..180, which means the same place
        /// </summary>
        internal static double WrapLongitude(double lng)
        {
            if (lng >= -180 && lng <= 180)
            {
                return lng;
            }

            lng = (lng + 180) % 360;

            if (lng < 0)
            {
                lng += 360;
            }

            return lng - 180;
        }

        /// <summary>
        ///     brings an x coordinate back into 0..width, which is the same place on a map that repeats
        ///     every width
        /// </summary>
        internal static long FoldX(long x, long width)
        {
            if (width <= 0)
            {
                return x;
            }

            return (x % width + width) % width;
        }

        /// <summary>
        ///     brings a tile column back into the world's own columns, min to max
        /// </summary>
        internal static long FoldTileX(long x, long minX, long maxX)
        {
            return minX + FoldX(x - minX, maxX - minX + 1);
        }

        /// <summary>
        ///     whole world widths to add to a world x so it lands in the copy of the world nearest the
        ///     given centre
        /// </summary>
        internal static long ShiftToNearestWorld(long worldX, long centerX, long worldWidth)
        {
            if (worldWidth <= 0)
            {
                return 0;
            }

            return (long)Math.Round((centerX - worldX) / (double)worldWidth) * worldWidth;
        }

        /// <summary>
        ///     the zoom at which the world is exactly as wide as the view, and when asked exactly as
        ///     tall too, whichever needs the closer zoom. can be between whole zoom levels
        /// </summary>
        /// <param name="viewWidth">width of the view in pixels</param>
        /// <param name="viewHeight">height of the view in pixels</param>
        /// <param name="worldAtZoomZero">size of the whole world in pixels at zoom 0</param>
        /// <param name="fillHeight">true to fill the height of the view as well as its width</param>
        internal static double ZoomToFillView(double viewWidth, double viewHeight, GSize worldAtZoomZero,
            bool fillHeight)
        {
            double zoom = double.MinValue;

            if (viewWidth > 0 && worldAtZoomZero.Width > 0)
            {
                zoom = Math.Log(viewWidth / worldAtZoomZero.Width, 2);
            }

            if (fillHeight && viewHeight > 0 && worldAtZoomZero.Height > 0)
            {
                zoom = Math.Max(zoom, Math.Log(viewHeight / worldAtZoomZero.Height, 2));
            }

            return zoom;
        }

        /// <summary>
        ///     where the middle of the view can be along one axis so the view stays inside the world.
        ///     the middle of the world when the view is bigger than it
        /// </summary>
        /// <param name="center">middle of the view, in world pixels</param>
        /// <param name="halfView">half the size of the view, in world pixels</param>
        /// <param name="worldSize">size of the world, in pixels</param>
        internal static double ClampCenterToWorld(double center, double halfView, long worldSize)
        {
            if (halfView * 2 >= worldSize)
            {
                return worldSize / 2.0;
            }

            return Math.Max(halfView, Math.Min(worldSize - halfView, center));
        }

        /// <summary>
        ///     finds the narrowest run of longitude holding all the given ones, allowing it to pass
        ///     through the anti-meridian. taking the plain smallest and largest instead would call a
        ///     pair either side of it the whole width of the world apart. returns false when the run
        ///     does not cross, so the plain answer was already the narrowest
        /// </summary>
        internal static bool TryGetWrappedLngSpan(List<double> longitudes, out double left, out double right)
        {
            left = 0;
            right = 0;

            if (longitudes.Count < 2)
            {
                return false;
            }

            var sorted = new List<double>(longitudes);
            sorted.Sort();

            int last = sorted.Count - 1;

            // The run to keep is everything but the widest gap between neighbours. Start with the
            // gap that leaves the east end and comes back in at the west, which is the one the plain
            // smallest-to-largest answer already leaves out.
            double widestGap = sorted[0] + 360 - sorted[last];
            int gapStartsAt = last;

            for (int i = 1; i < sorted.Count; i++)
            {
                double gap = sorted[i] - sorted[i - 1];

                if (gap > widestGap)
                {
                    widestGap = gap;
                    gapStartsAt = i - 1;
                }
            }

            // widest gap is the one that wraps, so the markers do not straddle the anti-meridian and
            // smallest to largest was already the narrowest run
            if (gapStartsAt == last)
            {
                return false;
            }

            // Run starts just east of the gap and carries on through the anti-meridian. Kept as one
            // continuous stretch, so the right edge can read past 180.
            left = sorted[gapStartsAt + 1];
            right = sorted[gapStartsAt] + 360;

            return true;
        }

        /// <summary>
        ///     brings a world x coordinate back into the single real world
        /// </summary>
        internal long WrapWorldX(long x)
        {
            return FoldX(x, WorldWidthPixels);
        }

        /// <summary>
        ///     world x of the middle of the view, in whichever copy of the world the view is on
        /// </summary>
        long ViewCenterWorldX
        {
            get
            {
                return Width / 2 - RenderOffset.X + CompensationOffset.X;
            }
        }

        /// <summary>
        ///     how far a world x coordinate has to move to land in the copy of the world nearest the
        ///     middle of the view. always a whole number of world widths, so it never changes which
        ///     place the coordinate refers to
        /// </summary>
        internal long WorldOffsetNearestView(long worldX)
        {
            if (!CanWrapX)
            {
                return 0;
            }

            return ShiftToNearestWorld(worldX, ViewCenterWorldX, WorldWidthPixels);
        }

        /// <summary>
        ///     folds the render offset back down by whole world widths, so panning east or west for
        ///     ever cannot run it away from the world it is meant to be showing. the map looks
        ///     identical either way, because it repeats every world width
        /// </summary>
        void NormalizeRenderOffset()
        {
            if (!CanWrapX)
            {
                return;
            }

            long centerX = ViewCenterWorldX;
            long shift = centerX - WrapWorldX(centerX);

            if (shift == 0)
            {
                return;
            }

            RenderOffset.X += shift;

            // the drag in progress recomputes the render offset from this each time the mouse
            // moves, so it has to move with it or the next move would undo the fold
            _dragPoint.X += shift;
        }

        /// <summary>
        ///     holds the view inside the world's north and south edges, allowing for a fractional zoom
        ///     scaling the view. unlike the east/west fold this really does refuse to move, so the drag
        ///     point is deliberately left alone - shifting it too would make the map ignore the first
        ///     part of a drag back the other way instead of following the mouse straight away
        /// </summary>
        void ClampRenderOffsetYToWorld()
        {
            if (Provider == null || Provider.Projection == null)
            {
                return;
            }

            long worldHeight = WorldHeightPixels;

            if (worldHeight <= 0)
            {
                return;
            }

            // a fractional zoom draws this zoom scaled about the middle of the view, so the view
            // covers Height * ScaleY world pixels
            double halfView = Height / 2.0 * ScaleY;
            double center = Height / 2.0 - RenderOffset.Y + CompensationOffset.Y;
            double clamped = ClampCenterToWorld(center, halfView, worldHeight);

            if (clamped != center)
            {
                RenderOffset.Y = (long)Math.Round(Height / 2.0 + CompensationOffset.Y - clamped);
            }
        }

        /// <summary>
        ///     setting <see cref="Zoom" /> to the level it is already at does nothing, so when only
        ///     <see cref="ScaleX" /> or <see cref="ScaleY" /> change this keeps the view inside the
        ///     world and loads the tiles that the new scale brings into view
        /// </summary>
        internal void OnScaleChanged()
        {
            if (!IsStarted)
            {
                return;
            }

            UpdateCenterTileXYLocation();
            _centerTileXYLocationLast = CenterTileXYLocation;
            UpdateBounds();
        }

        public void UpdateCenterTileXYLocation()
        {
            NormalizeRenderOffset();
            ClampRenderOffsetYToWorld();

            var center = FromLocalToLatLng(Width / 2, Height / 2);
            var centerPixel = Provider.Projection.FromLatLngToPixel(center, Zoom);
            CenterTileXYLocation = Provider.Projection.FromPixelToTileXY(centerPixel);
        }

        internal int VWidth = 800;
        internal int VHeight = 400;

        public void OnMapSizeChanged(int width, int height)
        {
            Width = width;
            Height = height;

            if (IsRotated)
            {
                int diag = (int)Math.Round(
                    Math.Sqrt(Width * Width + Height * Height) / Provider.Projection.TileSize.Width,
                    MidpointRounding.AwayFromZero);
                _sizeOfMapArea.Width = 1 + diag / 2;
                _sizeOfMapArea.Height = 1 + diag / 2;
            }
            else
            {
                _sizeOfMapArea.Width = 1 + Width / Provider.Projection.TileSize.Width / 2;
                _sizeOfMapArea.Height = 1 + Height / Provider.Projection.TileSize.Height / 2;
            }

            Debug.WriteLine("OnMapSizeChanged, w: " + width + ", h: " + height + ", size: " + _sizeOfMapArea);

            if (IsStarted)
            {
                UpdateBounds();
                GoToCurrentPosition();
            }
        }

        /// <summary>
        ///     gets current map view top/left coordinate, width in Lng, height in Lat
        /// </summary>
        /// <returns></returns>
        public RectLatLng ViewArea
        {
            get
            {
                if (Provider.Projection != null && CanWrapX)
                {
                    return WrappedViewArea;
                }

                if (Provider.Projection != null)
                {
                    var p = FromLocalToLatLng(0, 0);
                    var p2 = FromLocalToLatLng(Width, Height);

                    return RectLatLng.FromLTRB(p.Lng, p.Lat, p2.Lng, p2.Lat);
                }

                return RectLatLng.Empty;
            }
        }

        /// <summary>
        ///     the view area on a wrapping map. the west edge is the left of the view, and the east
        ///     edge reads past 180 when the view crosses the anti-meridian, so the rect is never
        ///     inside out. allows for a fractional zoom scaling the view
        /// </summary>
        RectLatLng WrappedViewArea
        {
            get
            {
                double halfWidth = Width / 2.0 * ScaleX;
                double halfHeight = Height / 2.0 * ScaleY;

                var topLeft = FromLocalToWorldPixel((long)Math.Round(Width / 2.0 - halfWidth),
                    (long)Math.Round(Height / 2.0 - halfHeight));
                var bottomRight = FromLocalToWorldPixel((long)Math.Round(Width / 2.0 + halfWidth),
                    (long)Math.Round(Height / 2.0 + halfHeight));

                double widthLng = Math.Min(360, (bottomRight.X - topLeft.X) * 360.0 / WorldWidthPixels);

                var west = Provider.Projection.FromPixelToLatLng(
                    new GPoint(WrapWorldX(topLeft.X), topLeft.Y), Zoom);
                var south = Provider.Projection.FromPixelToLatLng(
                    new GPoint(WrapWorldX(topLeft.X), bottomRight.Y), Zoom);

                return RectLatLng.FromLTRB(west.Lng, west.Lat, west.Lng + widthLng, south.Lat);
            }
        }

        /// <summary>
        ///     gets lat/lng from local control coordinates
        /// </summary>
        /// <param name="x"></param>
        /// <param name="y"></param>
        /// <returns></returns>
        public PointLatLng FromLocalToLatLng(long x, long y)
        {
            var p = new GPoint(x, y);
            p.OffsetNegative(RenderOffset);
            p.Offset(CompensationOffset);

            if (CanWrapX)
            {
                // the point may be in a repeat of the world either side of the real one, and every
                // repeat means the same place
                p.X = WrapWorldX(p.X);
            }

            return Provider.Projection.FromPixelToLatLng(p, Zoom);
        }

        /// <summary>
        ///     world pixel coordinates from local control coordinates, keeping the copy of the world
        ///     the caller is looking at rather than folding back to the real one
        /// </summary>
        internal GPoint FromLocalToWorldPixel(long x, long y)
        {
            var p = new GPoint(x, y);
            p.OffsetNegative(RenderOffset);
            p.Offset(CompensationOffset);

            return p;
        }

        /// <summary>
        ///     return local coordinates from lat/lng
        /// </summary>
        /// <param name="latlng"></param>
        /// <returns></returns>
        public GPoint FromLatLngToLocal(PointLatLng latlng)
        {
            var pLocal = Provider.Projection.FromLatLngToPixel(latlng, Zoom);
            pLocal.Offset(RenderOffset);
            pLocal.OffsetNegative(CompensationOffset);
            return pLocal;
        }

        /// <summary>
        ///     gets max zoom level to fit rectangle
        /// </summary>
        /// <param name="rect"></param>
        /// <returns></returns>
        public int GetMaxZoomToFitRect(RectLatLng rect)
        {
            int zoom = MinZoom;

            if (rect.HeightLat == 0 || rect.WidthLng == 0)
            {
                zoom = MaxZoom / 2;
            }
            else
            {
                for (int i = zoom; i <= MaxZoom; i++)
                {
                    var p1 = Provider.Projection.FromLatLngToPixel(rect.LocationTopLeft, i);
                    var p2 = Provider.Projection.FromLatLngToPixel(rect.LocationRightBottom, i);

                    long widthPx = p2.X - p1.X;

                    // A rect passing through the anti-meridian has a right edge reading past 180,
                    // which the projection would pull back to 180 and make the rect look narrow
                    // enough for any zoom. Take its width from the longitudes instead.
                    if (CanWrapX && rect.WidthLng > 0 && rect.Right > 180)
                    {
                        widthPx = (long)(rect.WidthLng / 360 *
                                         Provider.Projection.GetTileMatrixSizePixel(i).Width);
                    }

                    if (widthPx <= Width + 10 && p2.Y - p1.Y <= Height + 10)
                    {
                        zoom = i;
                    }
                    else
                    {
                        break;
                    }
                }
            }

            return zoom;
        }

        /// <summary>
        ///     initiates map dragging
        /// </summary>
        /// <param name="pt"></param>
        public void BeginDrag(GPoint pt)
        {
            _dragPoint.X = pt.X - RenderOffset.X;
            _dragPoint.Y = pt.Y - RenderOffset.Y;
            IsDragging = true;
        }

        /// <summary>
        ///     ends map dragging
        /// </summary>
        public void EndDrag()
        {
            IsDragging = false;
            MouseDown = GPoint.Empty;

            Refresh.Set();
        }

        /// <summary>
        ///     reloads map
        /// </summary>
        public void ReloadMap()
        {
            if (IsStarted)
            {
                Debug.WriteLine("------------------");

                _okZoom = 0;
                _skipOverZoom = 0;

                CancelAsyncTasks();

                Matrix.ClearAllLevels();

                lock (FailedLoads)
                {
                    FailedLoads.Clear();
                    _raiseEmptyTileError = true;
                }

                Refresh.Set();

                UpdateBounds();
            }
            else
            {
                throw new Exception("Please, do not call ReloadMap before form is loaded, it's useless");
            }
        }

#if !NETFRAMEWORK
        public Task ReloadMapAsync()
        {
            ReloadMap();
            return Task.Factory.StartNew(() =>
            {
                bool wait;
                do
                {
                    Thread.Sleep(100);
                    Monitor.Enter(TileLoadQueue);
                    try
                    {
                        wait = TileLoadQueue.Any();
                    }
                    finally
                    {
                        Monitor.Exit(TileLoadQueue);
                    }
                } while (wait);
            });
        }
#endif

        /// <summary>
        ///     moves current position into map center
        /// </summary>
        public void GoToCurrentPosition()
        {
            CompensationOffset = _positionPixel; // TODO: fix

            // reset stuff
            RenderOffset = GPoint.Empty;
            _dragPoint = GPoint.Empty;

            //var dd = new GPoint(-(CurrentPositionGPixel.X - Width / 2), -(CurrentPositionGPixel.Y - Height / 2));
            //dd.Offset(compensationOffset);

            var d = new GPoint(Width / 2, Height / 2);

            Drag(d);
        }

        public bool MouseWheelZooming = false;

        /// <summary>
        ///     moves current position into map center
        /// </summary>
        internal void GoToCurrentPositionOnZoom()
        {
            CompensationOffset = _positionPixel; // TODO: fix

            // reset stuff
            RenderOffset = GPoint.Empty;
            _dragPoint = GPoint.Empty;

            // goto location and centering
            if (MouseWheelZooming)
            {
                if (MouseWheelZoomType != MouseWheelZoomType.MousePositionWithoutCenter)
                {
                    var pt = new GPoint(-(_positionPixel.X - Width / 2), -(_positionPixel.Y - Height / 2));
                    pt.Offset(CompensationOffset);
                    RenderOffset.X = pt.X - _dragPoint.X;
                    RenderOffset.Y = pt.Y - _dragPoint.Y;
                }
                else // without centering
                {
                    RenderOffset.X = -_positionPixel.X - _dragPoint.X;
                    RenderOffset.Y = -_positionPixel.Y - _dragPoint.Y;
                    RenderOffset.Offset(MouseLastZoom);
                    RenderOffset.Offset(CompensationOffset);
                }
            }
            else // use current map center
            {
                MouseLastZoom = GPoint.Empty;

                var pt = new GPoint(-(_positionPixel.X - Width / 2), -(_positionPixel.Y - Height / 2));
                pt.Offset(CompensationOffset);
                RenderOffset.X = pt.X - _dragPoint.X;
                RenderOffset.Y = pt.Y - _dragPoint.Y;
            }

            UpdateCenterTileXYLocation();
        }

        public void SmoothOffset(GPoint offset)
        {
            _dragPoint = GPoint.Empty;
            RenderOffset.Offset(offset);

            UpdateCenterTileXYLocation();

            if (CenterTileXYLocation != _centerTileXYLocationLast)
            {
                _centerTileXYLocationLast = CenterTileXYLocation;
                UpdateBounds();
            }
        }

        /// <summary>
        ///     darg map by offset in pixels
        /// </summary>
        /// <param name="offset"></param>
        public void DragOffset(GPoint offset)
        {
            RenderOffset.Offset(offset);

            UpdateCenterTileXYLocation();

            if (CenterTileXYLocation != _centerTileXYLocationLast)
            {
                _centerTileXYLocationLast = CenterTileXYLocation;
                UpdateBounds();
            }

            {
                LastLocationInBounds = Position;

                IsDragging = true;
                Position = FromLocalToLatLng(Width / 2, Height / 2);
                IsDragging = false;
            }

            if (OnMapDrag != null)
            {
                OnMapDrag();
            }
        }

        /// <summary>
        ///     drag map
        /// </summary>
        /// <param name="pt"></param>
        public void Drag(GPoint pt)
        {
            RenderOffset.X = pt.X - _dragPoint.X;
            RenderOffset.Y = pt.Y - _dragPoint.Y;

            UpdateCenterTileXYLocation();

            if (CenterTileXYLocation != _centerTileXYLocationLast)
            {
                _centerTileXYLocationLast = CenterTileXYLocation;
                UpdateBounds();
            }

            if (IsDragging)
            {
                LastLocationInBounds = Position;
                Position = FromLocalToLatLng(Width / 2, Height / 2);

                if (OnMapDrag != null)
                {
                    OnMapDrag();
                }
            }
        }

        /// <summary>
        ///     cancels tile loaders and bounds checker
        /// </summary>
        public void CancelAsyncTasks()
        {
            if (IsStarted)
            {
#if NETFRAMEWORK
                //TODO: clear loading
#else
                Monitor.Enter(TileLoadQueue);
                try
                {
                    TileLoadQueue.Clear();
                }
                finally
                {
                    Monitor.Exit(TileLoadQueue);
                }
#endif
            }
        }

        bool _raiseEmptyTileError;

        internal Dictionary<LoadTask, Exception> FailedLoads =
            new Dictionary<LoadTask, Exception>(new LoadTaskComparer());

        internal static readonly int WaitForTileLoadThreadTimeout = 5 * 1000 * 60; // 5 min.

        volatile int _okZoom;
        volatile int _skipOverZoom;

#if NETFRAMEWORK
        static readonly BlockingCollection<LoadTask> TileLoadQueue4 =
            new BlockingCollection<LoadTask>(new ConcurrentStack<LoadTask>());

        static List<Task> _tileLoadQueue4Tasks;
        static int _loadWaitCount;
        void AddLoadTask(LoadTask t)
        {
            if (_tileLoadQueue4Tasks == null)
            {
                lock (TileLoadQueue4)
                {
                    if (_tileLoadQueue4Tasks == null)
                    {
                        _tileLoadQueue4Tasks = new List<Task>();

                        while (_tileLoadQueue4Tasks.Count < GThreadPoolSize)
                        {
                            Debug.WriteLine("creating ProcessLoadTask: " + _tileLoadQueue4Tasks.Count);

                            _tileLoadQueue4Tasks.Add(Task.Factory.StartNew(delegate()
                                {
                                    string ctid = "ProcessLoadTask[" + Thread.CurrentThread.ManagedThreadId + "]";
                                    Thread.CurrentThread.Name = ctid;

                                    Debug.WriteLine(ctid + ": started");
                                    do
                                    {
                                        if (TileLoadQueue4.Count == 0)
                                        {
                                            Debug.WriteLine(ctid + ": ready");

                                            if (Interlocked.Increment(ref _loadWaitCount) >= GThreadPoolSize)
                                            {
                                                Interlocked.Exchange(ref _loadWaitCount, 0);
                                                OnLoadComplete(ctid);
                                            }
                                        }

                                        ProcessLoadTask(TileLoadQueue4.Take(), ctid);
                                    } while (!TileLoadQueue4.IsAddingCompleted);

                                    Debug.WriteLine(ctid + ": exit");
                                },
                                TaskCreationOptions.LongRunning));
                        }
                    }
                }
            }

            TileLoadQueue4.Add(t);
        }
#else
        byte _loadWaitCount = 0;

        void TileLoadThread()
        {
            LoadTask? task = null;
            bool stop = false;

            var ct = Thread.CurrentThread;
            string ctid = "Thread[" + ct.ManagedThreadId + "]";
            while (!stop && IsStarted)
            {
                task = null;

                Monitor.Enter(TileLoadQueue);
                try
                {
                    while (TileLoadQueue.Count == 0)
                    {
                        Debug.WriteLine(ctid + " - Wait " + _loadWaitCount + " - " + DateTime.Now.TimeOfDay);

                        if (++_loadWaitCount >= GThreadPoolSize)
                        {
                            _loadWaitCount = 0;
                            OnLoadComplete(ctid);
                        }

                        if (!IsStarted || false == Monitor.Wait(TileLoadQueue, WaitForTileLoadThreadTimeout, false) || !IsStarted)
                        {
                            stop = true;
                            break;
                        }
                    }

                    if (IsStarted && !stop || TileLoadQueue.Count > 0)
                    {
                        task = TileLoadQueue.Pop();
                    }
                }
                finally
                {
                    Monitor.Exit(TileLoadQueue);
                }

                if (task.HasValue && IsStarted)
                {
                    ProcessLoadTask(task.Value, ctid);
                }
            }

            Monitor.Enter(TileLoadQueue);
            try
            {
                Debug.WriteLine("Quit - " + ct.Name);
                lock (_gThreadPool)
                {
                    _gThreadPool.Remove(ct);
                }
            }
            finally
            {
                Monitor.Exit(TileLoadQueue);
            }
        }
#endif

        static void ProcessLoadTask(LoadTask task, string ctid)
        {
            try
            {
                #region -- execute --

                var matrix = task.Core.Matrix;
                if (matrix == null)
                {
                    return;
                }

                var m = task.Core.Matrix.GetTileWithReadLock(task.Zoom, task.Pos);
                if (!m.NotEmpty)
                {
                    Debug.WriteLine(ctid + " - try load: " + task);

                    var t = new Tile(task.Zoom, task.Pos);

                    foreach (var tl in task.Core._provider.Overlays)
                    {
                        PureImage img = null;
                        Exception ex = null;

                        if (task.Core.IsOutsideProviderZoom(task.Zoom))
                        {
                            if (!AddOutOfRangeImages(task, tl, ref t, out ex))
                            {
                                AddFailedLoad(task, ex);
                            }

                            continue;
                        }

                        // load the tile, retrying only one-off failures (see ShouldRetryTile)
                        int retry = 0;
                        bool retryable;

                        do
                        {
                            img = null;
                            ex = null;
                            retryable = false;

                            if (task.Zoom >= task.Core._provider.MinZoom &&
                                (!task.Core._provider.MaxZoom.HasValue || task.Zoom <= task.Core._provider.MaxZoom))
                            {
                                if (task.Core._skipOverZoom == 0 || task.Zoom <= task.Core._skipOverZoom)
                                {
                                    // tile number inversion(BottomLeft -> TopLeft)
                                    if (tl.InvertedAxisY)
                                    {
                                        img = GMaps.Instance.GetImageFrom(tl,
                                            new GPoint(task.Pos.X, task.Core._maxOfTiles.Height - task.Pos.Y),
                                            task.Zoom,
                                            out ex);
                                    }
                                    else // ok
                                    {
                                        img = GMaps.Instance.GetImageFrom(tl, task.Pos, task.Zoom, out ex);
                                    }
                                }
                            }

                            if (img != null && ex == null)
                            {
                                if (task.Core._okZoom < task.Zoom)
                                {
                                    task.Core._okZoom = task.Zoom;
                                    task.Core._skipOverZoom = 0;
                                    Debug.WriteLine("skipOverZoom disabled, okZoom: " + task.Core._okZoom);
                                }
                            }
                            else if (ex != null)
                            {
                                if (task.Core._skipOverZoom != task.Core._okZoom && task.Zoom > task.Core._okZoom)
                                {
                                    if (ex.Message.Contains("(404) Not Found"))
                                    {
                                        task.Core._skipOverZoom = task.Core._okZoom;
                                        Debug.WriteLine("skipOverZoom enabled: " + task.Core._skipOverZoom);
                                    }
                                }
                            }

                            // retry only if it's worth it and attempts remain
                            if (img == null)
                            {
                                retryable = task.Core.ShouldRetryTile(ex);

                                if (retryable && retry + 1 < task.Core.RetryLoadTile)
                                {
                                    Debug.WriteLine(ctid + " - ProcessLoadTask: " + task +
                                                    " -> empty tile, transient error, retry " + retry);
                                    Thread.Sleep(RetryBackoffMs);
                                }
                            }
                        } while (img == null && retryable && ++retry < task.Core.RetryLoadTile);

                        // still nothing - fall back to a scaled parent tile
                        if (img == null && task.Core._okZoom > 0 && task.Core.FillEmptyTiles &&
                            task.Core.Provider.Projection is MercatorProjection)
                        {
                            int zoomOffset = task.Zoom > task.Core._okZoom ? task.Zoom - task.Core._okZoom : 1;
                            long ix = 0;
                            var parentTile = GPoint.Empty;

                            while (img == null && zoomOffset < task.Zoom)
                            {
                                ix = (long)Math.Pow(2, zoomOffset);
                                parentTile = new GPoint(task.Pos.X / ix, task.Pos.Y / ix);
                                img = GMaps.Instance.GetImageFrom(tl, parentTile, task.Zoom - zoomOffset++, out ex);
                            }

                            if (img != null)
                            {
                                // offsets in quadrant
                                long xOff = Math.Abs(task.Pos.X - parentTile.X * ix);
                                long yOff = Math.Abs(task.Pos.Y - parentTile.Y * ix);

                                img.IsParent = true;
                                img.Ix = ix;
                                img.Xoff = xOff;
                                img.Yoff = yOff;
                            }
                        }

                        if (img != null)
                        {
                            Debug.WriteLine(ctid + " - tile loaded: " + img.Data.Length / 1024 + "KB, " + task);
                            {
                                t.AddOverlay(img);
                            }
                        }
                        else
                        {
                            AddFailedLoad(task, ex);
                        }
                    }

                    if (t.HasAnyOverlays && task.Core.IsStarted)
                    {
                        task.Core.Matrix.SetTile(t);
                    }
                    else
                    {
                        t.Dispose();
                    }
                }

                #endregion
            }
            catch (Exception ex)
            {
                Debug.WriteLine(ctid + " - ProcessLoadTask: " + ex.ToString());
            }
            finally
            {
                if (task.Core.Refresh != null)
                {
                    task.Core.Refresh.Set();
                }
            }
        }

        /// <summary>
        ///     true if the provider has no tiles of its own at this zoom
        /// </summary>
        bool IsOutsideProviderZoom(int zoom)
        {
            return zoom < _provider.MinZoom || (_provider.MaxZoom.HasValue && zoom > _provider.MaxZoom.Value);
        }

        /// <summary>
        ///     Fill a tile outside the provider's zoom range from the nearest zoom it has. Above the range the tile is
        ///     stretched from part of one at the provider's highest zoom, and below it shrunk from the ones at its lowest.
        /// </summary>
        /// <param name="task">The tile to fill</param>
        /// <param name="provider">The provider, or overlay of it, to take the images from</param>
        /// <param name="tile">The tile to add the images to</param>
        /// <param name="ex">The last error loading an image, if any</param>
        /// <returns>true if any image was added to the tile</returns>
        static bool AddOutOfRangeImages(LoadTask task, GMapProvider provider, ref Tile tile, out Exception ex)
        {
            ex = null;

            var core = task.Core;
            if (!core.FillEmptyTiles || !(core._provider.Projection is MercatorProjection))
            {
                return false;
            }

            int minZoom = core._provider.MinZoom;
            int? maxZoom = core._provider.MaxZoom;

            if (maxZoom.HasValue && task.Zoom > maxZoom.Value)
            {
                int levels = task.Zoom - maxZoom.Value;
                if (levels > MaxStretchedZoomLevels)
                {
                    return false;
                }

                long count = 1L << levels;
                var parentPos = new GPoint(task.Pos.X / count, task.Pos.Y / count);

                var img = GetImageWithRetry(core, provider, parentPos, maxZoom.Value, out ex);
                if (img == null)
                {
                    return false;
                }

                img.IsParent = true;
                img.Ix = count;
                img.Xoff = task.Pos.X - parentPos.X * count;
                img.Yoff = task.Pos.Y - parentPos.Y * count;

                tile.AddOverlay(img);
                return true;
            }
            else
            {
                int levels = minZoom - task.Zoom;
                if (levels > MaxShrunkZoomLevels)
                {
                    return false;
                }

                long count = 1L << levels;
                bool added = false;

                for (long y = 0; y < count; y++)
                {
                    for (long x = 0; x < count; x++)
                    {
                        var childPos = new GPoint(task.Pos.X * count + x, task.Pos.Y * count + y);

                        var img = GetImageWithRetry(core, provider, childPos, minZoom, out var childEx);
                        if (img == null)
                        {
                            ex = childEx ?? ex;
                            continue;
                        }

                        img.IsChild = true;
                        img.Ix = count;
                        img.Xoff = x;
                        img.Yoff = y;

                        tile.AddOverlay(img);
                        added = true;
                    }
                }

                return added;
            }
        }

        /// <summary>
        ///     Get a tile's image at any zoom, retrying only one-off failures (see ShouldRetryTile).
        /// </summary>
        /// <param name="core">The map core</param>
        /// <param name="provider">The provider to take the image from</param>
        /// <param name="pos">The tile's position at the zoom</param>
        /// <param name="zoom">The zoom</param>
        /// <param name="ex">The last error, if the image could not be got</param>
        /// <returns>The image, or null if it could not be got</returns>
        static PureImage GetImageWithRetry(Core core, GMapProvider provider, GPoint pos, int zoom, out Exception ex)
        {
            // tile number inversion(BottomLeft -> TopLeft)
            if (provider.InvertedAxisY)
            {
                pos = new GPoint(pos.X, core._provider.Projection.GetTileMatrixMaxXY(zoom).Height - pos.Y);
            }

            int retry = 0;

            while (true)
            {
                var img = GMaps.Instance.GetImageFrom(provider, pos, zoom, out ex);

                if (img != null || !core.ShouldRetryTile(ex) || ++retry >= core.RetryLoadTile)
                {
                    return img;
                }

                Thread.Sleep(RetryBackoffMs);
            }
        }

        /// <summary>
        ///     Record a tile that failed to load, and raise OnEmptyTileError for the first one.
        /// </summary>
        /// <param name="task">The tile</param>
        /// <param name="ex">The error, or null if there was none to record</param>
        static void AddFailedLoad(LoadTask task, Exception ex)
        {
            if (ex == null || task.Core.FailedLoads == null)
            {
                return;
            }

            lock (task.Core.FailedLoads)
            {
                if (!task.Core.FailedLoads.ContainsKey(task))
                {
                    task.Core.FailedLoads.Add(task, ex);

                    if (task.Core.OnEmptyTileError != null)
                    {
                        if (!task.Core._raiseEmptyTileError)
                        {
                            task.Core._raiseEmptyTileError = true;
                            task.Core.OnEmptyTileError(task.Zoom, task.Pos);
                        }
                    }
                }
            }
        }

        void OnLoadComplete(string ctid)
        {
            _lastTileLoadEnd = DateTime.Now;
            long lastTileLoadTimeMs = (long)(_lastTileLoadEnd - _lastTileLoadStart).TotalMilliseconds;

            #region -- clear stuff--

            if (IsStarted)
            {
                GMaps.Instance.MemoryCache.RemoveOverload();

                TileDrawingListLock.AcquireReaderLock();
                try
                {
                    Matrix.ClearLevelAndPointsNotIn(Zoom, TileDrawingList);
                }
                finally
                {
                    TileDrawingListLock.ReleaseReaderLock();
                }
            }

            #endregion

            UpdateGroundResolution();
#if UseGC
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
#endif
            Debug.WriteLine(ctid + " - OnTileLoadComplete: " + lastTileLoadTimeMs + "ms, MemoryCacheSize: " +
                            GMaps.Instance.MemoryCache.Size + "MB");

            if (OnTileLoadComplete != null)
            {
                OnTileLoadComplete(lastTileLoadTimeMs);
            }
        }

        public AutoResetEvent Refresh = new AutoResetEvent(false);

        public bool UpdatingBounds;

        /// <summary>
        ///     updates map bounds
        /// </summary>
        void UpdateBounds()
        {
            if (!IsStarted || Provider.Equals(EmptyProvider.Instance))
            {
                return;
            }

            UpdatingBounds = true;

            TileDrawingListLock.AcquireWriterLock();
            try
            {
                #region -- find tiles around --

                TileDrawingList.Clear();

                for (long i = (int)Math.Floor(-_sizeOfMapArea.Width * ScaleX),
                    countI = (int)Math.Ceiling(_sizeOfMapArea.Width * ScaleX);
                    i <= countI;
                    i++)
                {
                    for (long j = (int)Math.Floor(-_sizeOfMapArea.Height * ScaleY),
                        countJ = (int)Math.Ceiling(_sizeOfMapArea.Height * ScaleY);
                        j <= countJ;
                        j++)
                    {
                        var p = CenterTileXYLocation;
                        p.X += i;
                        p.Y += j;

                        bool wrapX = CanWrapX;

                        // when wrapping, a tile east or west of the world is a repeat of one inside
                        // it, so only the north/south edges are a real limit
                        if (p.Y < _minOfTiles.Height || p.Y > _maxOfTiles.Height)
                        {
                            continue;
                        }

                        if (!wrapX && (p.X < _minOfTiles.Width || p.X > _maxOfTiles.Width))
                        {
                            continue;
                        }

                        // which tile to fetch and cache, folded back into the real world, so every
                        // repeat on screen shares the one download
                        var posXY = p;

                        if (wrapX)
                        {
                            posXY.X = FoldTileX(p.X, _minOfTiles.Width, _maxOfTiles.Width);
                        }

                        var dt = new DrawTile()
                        {
                            PosXY = posXY,

                            // where to draw it, left unfolded so the tile appears in the repeat of
                            // the world the user has scrolled to
                            PosPixel = new GPoint(p.X * TileRect.Width, p.Y * TileRect.Height),
                            DistanceSqr = (CenterTileXYLocation.X - p.X) * (CenterTileXYLocation.X - p.X) +
                                          (CenterTileXYLocation.Y - p.Y) * (CenterTileXYLocation.Y - p.Y)
                        };

                        if (!TileDrawingList.Contains(dt))
                        {
                            TileDrawingList.Add(dt);
                        }
                    }
                }

                if (GMaps.Instance.ShuffleTilesOnLoad)
                {
                    Stuff.Shuffle(TileDrawingList);
                }
                else
                {
                    TileDrawingList.Sort();
                }

                #endregion
            }
            finally
            {
                TileDrawingListLock.ReleaseWriterLock();
            }

#if NETFRAMEWORK
            Interlocked.Exchange(ref _loadWaitCount, 0);
#else
            Monitor.Enter(TileLoadQueue);
            try
            {
#endif
            TileDrawingListLock.AcquireReaderLock();
            try
            {
                foreach (var p in TileDrawingList)
                {
                    var task = new LoadTask(p.PosXY, Zoom, this);
#if NETFRAMEWORK
                    AddLoadTask(task);
#else
                        {
                            if (!TileLoadQueue.Contains(task))
                            {
                                TileLoadQueue.Push(task);
                            }
                        }
#endif
                }
            }
            finally
            {
                TileDrawingListLock.ReleaseReaderLock();
            }

#if !NETFRAMEWORK
            #region -- starts loader threads if needed --

                lock (_gThreadPool)
                {
                    while (_gThreadPool.Count < GThreadPoolSize)
                    {
                        var t = new Thread(TileLoadThread);
                        {
                            t.Name = "TileLoader: " + _gThreadPool.Count;
                            t.IsBackground = true;
                            t.Priority = ThreadPriority.BelowNormal;
                        }

                        _gThreadPool.Add(t);

                        Debug.WriteLine("add " + t.Name + " to GThreadPool");

                        t.Start();
                    }
                }
            #endregion
#endif
            {
                _lastTileLoadStart = DateTime.Now;
                Debug.WriteLine("OnTileLoadStart - at zoom " + Zoom + ", time: " + _lastTileLoadStart.TimeOfDay);
            }
#if !NETFRAMEWORK
                _loadWaitCount = 0;
                Monitor.PulseAll(TileLoadQueue);
            }
            finally
            {
                Monitor.Exit(TileLoadQueue);
            }
#endif
            UpdatingBounds = false;

            if (OnTileLoadStart != null)
            {
                OnTileLoadStart();
            }
        }

        /// <summary>
        ///     updates ground resolution info
        /// </summary>
        void UpdateGroundResolution()
        {
            double rez = Provider.Projection.GetGroundResolution(Zoom, Position.Lat);
            PxRes100M = (int)(100.0 / rez); // 100 meters
            PxRes1000M = (int)(1000.0 / rez); // 1km  
            PxRes10Km = (int)(10000.0 / rez); // 10km
            PxRes100Km = (int)(100000.0 / rez); // 100km
            PxRes1000Km = (int)(1000000.0 / rez); // 1000km
            PxRes5000Km = (int)(5000000.0 / rez); // 5000km
        }

        #region IDisposable Members

        ~Core()
        {
            Dispose(false);
        }

        void Dispose(bool disposing)
        {
            if (IsStarted)
            {
                if (_invalidator != null)
                {
                    _invalidator.CancelAsync();
                    _invalidator.DoWork -= InvalidatorWatch;
                    _invalidator.Dispose();
                    _invalidator = null;
                }

                if (Refresh != null)
                {
                    Refresh.Set();
                    Refresh.Close();
                    Refresh = null;
                }

                int x = Interlocked.Decrement(ref Instances);
                Debug.WriteLine("OnMapClose: " + x);

                CancelAsyncTasks();
                IsStarted = false;

                if (Matrix != null)
                {
                    Matrix.Dispose();
                    Matrix = null;
                }

                if (FailedLoads != null)
                {
                    lock (FailedLoads)
                    {
                        FailedLoads.Clear();
                        _raiseEmptyTileError = false;
                    }

                    FailedLoads = null;
                }

                TileDrawingListLock.AcquireWriterLock();
                try
                {
                    TileDrawingList.Clear();
                }
                finally
                {
                    TileDrawingListLock.ReleaseWriterLock();
                }

#if NETFRAMEWORK
                //TODO: maybe
#else
                // cancel waiting loaders
                Monitor.Enter(TileLoadQueue);
                try
                {
                    Monitor.PulseAll(TileLoadQueue);
                }
                finally
                {
                    Monitor.Exit(TileLoadQueue);
                }
#endif

                if (TileDrawingListLock != null)
                {
                    TileDrawingListLock.Dispose();
                    TileDrawingListLock = null;
                    TileDrawingList = null;
                }

                if (x == 0)
                {
#if DEBUG
                    GMaps.Instance.CancelTileCaching();
#endif
                    GMaps.Instance.NoMapInstances = true;
                    GMaps.Instance.WaitForCache.Set();
                    if (disposing)
                    {
                        GMaps.Instance.MemoryCache.Clear();
                    }
                }
            }
        }

        public void Dispose()
        {
            Dispose(true);
            GC.SuppressFinalize(this);
        }

        #endregion
    }
}
