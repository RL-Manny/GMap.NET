using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using GMap.NET.Internals;
using GMap.NET.MapProviders;
using GMap.NET.Projections;

namespace GMap.NET.WindowsPresentation
{
    /// <summary>
    ///     GMap.NET control for Windows Presentation
    /// </summary>
    public partial class GMapControl : ItemsControl, Interface, IDisposable
    {
        #region DependencyProperties and related stuff

        /// <summary>
        ///     type of map
        /// </summary>
        [Browsable(false)]
        public GMapProvider MapProvider
        {
            get { return GetValue(MapProviderProperty) as GMapProvider; }
            set { SetValue(MapProviderProperty, value); }
        }

        public Point MapPoint
        {
            get { return (Point)GetValue(MapPointProperty); }
            set { SetValue(MapPointProperty, value); }
        }

        public static readonly DependencyProperty CenterPositionProperty = DependencyProperty.Register("CenterPosition",
            typeof(PointLatLng),
            typeof(GMapControl),
            new UIPropertyMetadata(new PointLatLng(),
                CenterPositionPropertyChanged));

        // Using a DependencyProperty as the backing store for point.  This enables animation, styling, binding, etc...
        public static readonly DependencyProperty MapPointProperty = DependencyProperty.Register("MapPoint",
            typeof(Point),
            typeof(GMapControl),
            new PropertyMetadata(new Point(),
                OnMapPointPropertyChanged));

        private static void OnMapPointPropertyChanged(DependencyObject source,
            DependencyPropertyChangedEventArgs e)
        {
            var temp = (Point)e.NewValue;
            (source as GMapControl).Position = new PointLatLng(temp.X, temp.Y);
        }

        public static readonly DependencyProperty MapProviderProperty = DependencyProperty.Register("MapProvider",
            typeof(GMapProvider),
            typeof(GMapControl),
            new UIPropertyMetadata(EmptyProvider.Instance,
                MapProviderPropertyChanged));


        public static readonly DependencyProperty ZoomProperty = DependencyProperty.Register("Zoom",
            typeof(double),
            typeof(GMapControl),
            new UIPropertyMetadata(0.0,
                ZoomPropertyChanged,
                OnCoerceZoom));

        /// <summary>
        ///     The zoom x property
        /// </summary>
        public static readonly DependencyProperty ZoomXProperty = DependencyProperty.Register("ZoomX",
            typeof(double),
            typeof(GMapControl),
            new UIPropertyMetadata(0.0,
                ZoomXPropertyChanged,
                OnCoerceZoom));

        /// <summary>
        ///     The zoom y property
        /// </summary>
        public static readonly DependencyProperty ZoomYProperty = DependencyProperty.Register("ZoomY",
            typeof(double),
            typeof(GMapControl),
            new UIPropertyMetadata(0.0,
                ZoomYPropertyChanged,
                OnCoerceZoom));

        /// <summary>
        ///     The multi touch enabled property
        /// </summary>
        public static readonly DependencyProperty MultiTouchEnabledProperty = DependencyProperty.Register(
            "MultiTouchEnabled",
            typeof(bool),
            typeof(GMapControl),
            new PropertyMetadata(false, OnMultiTouchEnabledChanged));

        /// <summary>
        ///     The touch enabled property
        /// </summary>
        public static readonly DependencyProperty TouchEnabledProperty = DependencyProperty.Register("TouchEnabled",
            typeof(bool),
            typeof(GMapControl),
            new PropertyMetadata(false));


        /// <summary>
        ///     map zoom
        /// </summary>
        [Category("GMap.NET")]
        public double Zoom
        {
            get { return (double)GetValue(ZoomProperty); }
            set { SetValue(ZoomProperty, value); }
        }

        /// <summary>
        ///     Map Zoom X
        /// </summary>
        [Category("GMap.NET")]
        public double ZoomX
        {
            get { return (double)GetValue(ZoomXProperty); }
            set { SetValue(ZoomXProperty, value); }
        }

        /// <summary>
        ///     Map Zoom Y
        /// </summary>
        [Category("GMap.NET")]
        public double ZoomY
        {
            get { return (double)GetValue(ZoomYProperty); }
            set { SetValue(ZoomYProperty, value); }
        }

        [Category("GMap.NET")]
        public PointLatLng CenterPosition
        {
            get { return (PointLatLng)GetValue(CenterPositionProperty); }
            set { SetValue(CenterPositionProperty, value); }
        }

        /// <summary>
        ///     Specifies, if a floating map scale is displayed using a
        ///     stretched, or a narrowed map.
        ///     If <code>ScaleMode</code> is <code>ScaleDown</code>,
        ///     then a scale of 12.3 is displayed using a map zoom level of 13
        ///     resized to the lower level. If the parameter is <code>ScaleUp</code> ,
        ///     then the same scale is displayed using a zoom level of 12 with an
        ///     enlarged scale. If the value is <code>Dynamic</code>, then until a
        ///     remainder of 0.25 <code>ScaleUp</code> is applied, for bigger
        ///     remainders <code>ScaleDown</code>.
        /// </summary>
        [Category("GMap.NET")]
        [Description("map scale type")]
        public ScaleModes ScaleMode
        {
            get { return _scaleMode; }
            set
            {
                _scaleMode = value;
                InvalidateVisual();
            }
        }

        /// <summary>
        ///     Gets or sets a value indicating whether [multi touch enabled].
        /// </summary>
        /// <value><c>true</c> if [multi touch enabled]; otherwise, <c>false</c>.</value>
        [Category("GMap.NET")]
        [Description("Enable pinch map zoom")]
        public bool MultiTouchEnabled
        {
            get { return (bool)GetValue(MultiTouchEnabledProperty); }
            set { SetValue(MultiTouchEnabledProperty, value); }
        }

        private static object OnCoerceZoom(DependencyObject o, object value)
        {
            var map = o as GMapControl;

            if (map != null)
            {
                double result = (double)value;

                if (result > map.MaxZoom)
                    result = map.MaxZoom;

                double minZoom = map.EffectiveMinZoom;

                if (result < minZoom)
                    result = minZoom;

                return result;
            }
            else
            {
                return value;
            }
        }

        /// <summary>
        ///     Centers the position property changed.
        /// </summary>
        /// <param name="obj">The object.</param>
        /// <param name="e">The <see cref="DependencyPropertyChangedEventArgs" /> instance containing the event data.</param>
        private static void CenterPositionPropertyChanged(DependencyObject obj, DependencyPropertyChangedEventArgs e)
        {
            var gmapControl = obj as GMapControl;

            if (gmapControl != null && e.NewValue is PointLatLng)
            {
                gmapControl.CenterPosition = gmapControl.Position = (PointLatLng)e.NewValue;
            }
        }

        private static void MapProviderPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var map = (GMapControl)d;

            if (map != null && e.NewValue != null)
            {
                Debug.WriteLine("MapType: " + e.OldValue + " -> " + e.NewValue);

                var viewarea = map.SelectedArea;

                if (viewarea != RectLatLng.Empty)
                {
                    map.Position = new PointLatLng(viewarea.Lat - viewarea.HeightLat / 2,
                        viewarea.Lng + viewarea.WidthLng / 2);
                }
                else
                {
                    viewarea = map.ViewArea;
                }

                map._core.Provider = e.NewValue as GMapProvider;

                map._copyright = null;

                if (!string.IsNullOrEmpty(map._core.Provider.Copyright))
                {
                    map._copyright = new FormattedText(map._core.Provider.Copyright,
                        CultureInfo.CurrentUICulture,
                        FlowDirection.LeftToRight,
                        new Typeface("GenericSansSerif"),
                        9,
                        Brushes.Navy);
                }

                if (map._core.IsStarted && map._core.ZoomToArea)
                {
                    // restore zoomrect as close as possible
                    if (viewarea != RectLatLng.Empty && viewarea != map.ViewArea)
                    {
                        int bestZoom = map._core.GetMaxZoomToFitRect(viewarea);

                        if (bestZoom > 0 && map.Zoom != bestZoom)
                            map.Zoom = bestZoom;
                    }
                }
            }
        }

        private static void ZoomPropertyChanged(GMapControl mapControl, double value, double oldValue,
            ZoomMode zoomMode)
        {
            if (mapControl != null && mapControl.MapProvider.Projection != null)
            {
                Debug.WriteLine("Zoom: " + oldValue + " -> " + value);

                double remainder = value % 1;
                int levelBefore = mapControl._core.Zoom;

                if (mapControl.ScaleMode != ScaleModes.Integer && remainder != 0 && mapControl.ActualWidth > 0)
                {
                    bool scaleDown;

                    switch (mapControl.ScaleMode)
                    {
                        case ScaleModes.ScaleDown:
                            scaleDown = true;
                            break;

                        case ScaleModes.Dynamic:
                            scaleDown = remainder > 0.25;
                            break;

                        default:
                            scaleDown = false;
                            break;
                    }

                    if (scaleDown)
                        remainder--;

                    double scaleValue = Math.Pow(2d, remainder);
                    {
                        if (mapControl.MapScaleTransform == null)
                        {
                            mapControl.MapScaleTransform = mapControl._lastScaleTransform;
                        }

                        if (zoomMode == ZoomMode.XY || zoomMode == ZoomMode.X)
                        {
                            mapControl.MapScaleTransform.ScaleX = scaleValue;
                            mapControl._core.ScaleX = 1 / scaleValue;
                            mapControl.MapScaleTransform.CenterX = mapControl.ActualWidth / 2;
                        }

                        if (zoomMode == ZoomMode.XY || zoomMode == ZoomMode.Y)
                        {
                            mapControl.MapScaleTransform.ScaleY = scaleValue;
                            mapControl._core.ScaleY = 1 / scaleValue;
                            mapControl.MapScaleTransform.CenterY = mapControl.ActualHeight / 2;
                        }
                    }

                    mapControl._core.Zoom = Convert.ToInt32(scaleDown ? Math.Ceiling(value) : value - remainder);
                }
                else
                {
                    mapControl.MapScaleTransform = null;

                    if (zoomMode == ZoomMode.XY || zoomMode == ZoomMode.X)
                        mapControl._core.ScaleX = 1;

                    if (zoomMode == ZoomMode.XY || zoomMode == ZoomMode.Y)
                        mapControl._core.ScaleY = 1;

                    mapControl._core.Zoom = (int)Math.Floor(value);
                }

                // e.g. zoom 3 to 2.5 with ScaleDown still draws level 3, just smaller, so the core
                // has not reloaded anything and the tiles now in view at the sides are missing
                if (mapControl._core.Zoom == levelBefore)
                {
                    mapControl._core.OnScaleChanged();
                }

                if (mapControl.IsLoaded)
                {
                    mapControl.ForceUpdateOverlays();
                    mapControl.InvalidateVisual(true);
                }
            }
        }

        /// <summary>
        ///     Zooms the property changed.
        /// </summary>
        /// <param name="d">The d.</param>
        /// <param name="e">The <see cref="DependencyPropertyChangedEventArgs" /> instance containing the event data.</param>
        private static void ZoomPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ZoomPropertyChanged((GMapControl)d, (double)e.NewValue, (double)e.OldValue, ZoomMode.XY);
        }

        /// <summary>
        ///     Zooms the x property changed.
        /// </summary>
        /// <param name="d">The d.</param>
        /// <param name="e">The <see cref="DependencyPropertyChangedEventArgs" /> instance containing the event data.</param>
        private static void ZoomXPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ZoomPropertyChanged((GMapControl)d, (double)e.NewValue, (double)e.OldValue, ZoomMode.X);
        }

        /// <summary>
        ///     Zooms the y property changed.
        /// </summary>
        /// <param name="d">The d.</param>
        /// <param name="e">The <see cref="DependencyPropertyChangedEventArgs" /> instance containing the event data.</param>
        private static void ZoomYPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ZoomPropertyChanged((GMapControl)d, (double)e.NewValue, (double)e.OldValue, ZoomMode.Y);
        }

        /// <summary>
        ///     Handles the <see cref="E:MultiTouchEnabledChanged" /> event.
        /// </summary>
        /// <param name="d">The d.</param>
        /// <param name="e">The <see cref="DependencyPropertyChangedEventArgs" /> instance containing the event data.</param>
        private static void OnMultiTouchEnabledChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var mapControl = (GMapControl)d;
            mapControl.MultiTouchEnabled = (bool)e.NewValue;
            mapControl.IsManipulationEnabled = (bool)e.NewValue;
        }

        /// <summary>
        ///     is touch control enabled
        /// </summary>
        /// <value><c>true</c> if [touch enabled]; otherwise, <c>false</c>.</value>
        [Obsolete("Touch Enabled is deprecated, please use MultiTouchEnabled")]
        public bool TouchEnabled
        {
            get { return (bool)GetValue(TouchEnabledProperty); }
            set { SetValue(TouchEnabledProperty, value); }
        }

        readonly ScaleTransform _lastScaleTransform = new ScaleTransform();

        private ScaleModes _scaleMode = ScaleModes.Integer;

        #endregion

        readonly Core _core = new Core();

        PointLatLng _selectionStart;
        PointLatLng _selectionEnd;

        // where on the control the selection was started, so a wrapping map can tell which way
        // round the world it was dragged
        Point _selectionStartLocal;
        readonly Typeface _tileTypeface = new Typeface("Arial");
        bool _showTileGridLines;

        private FormattedText _copyright;

        /// <summary>
        ///     enables filling empty tiles using lower level images
        /// </summary>
        [Browsable(false)]
        public bool FillEmptyTiles
        {
            get { return _core.FillEmptyTiles; }
            set { _core.FillEmptyTiles = value; }
        }

        /// <summary>
        ///     max zoom
        /// </summary>
        [Category("GMap.NET")]
        [Description("maximum zoom level of map")]
        public int MaxZoom
        {
            get { return _core.MaxZoom; }
            set { _core.MaxZoom = value; }
        }

        /// <summary>
        ///     min zoom
        /// </summary>
        [Category("GMap.NET")]
        [Description("minimum zoom level of map")]
        public int MinZoom
        {
            get { return _core.MinZoom; }
            set { _core.MinZoom = value; }
        }

        /// <summary>
        ///     the lowest zoom the map can be at. when scrolling continuously this also keeps the world
        ///     at least as wide as the control, because a narrower world would repeat across it and
        ///     show the same place twice, and at least as tall, so there is no empty space above or
        ///     below it. the floor can fall between whole zoom levels, so zoomed right out the whole
        ///     world fits the control exactly, unless <see cref="ScaleMode" /> is <c>Integer</c>, which
        ///     can only show whole levels
        /// </summary>
        public double EffectiveMinZoom
        {
            get
            {
                return GetMinZoomForSize(ActualWidth, ActualHeight);
            }
        }

        /// <summary>
        ///     the lowest zoom the map can be at for a control of the given size
        /// </summary>
        double GetMinZoomForSize(double width, double height)
        {
            if (!_core.CanWrapX || width <= 0 || height <= 0)
            {
                return MinZoom;
            }

            double fill = Core.ZoomToFillView(width, height,
                MapProvider.Projection.GetTileMatrixSizePixel(0), true);

            if (_scaleMode == ScaleModes.Integer)
            {
                // the small allowance stops a floor that is a whole level in all but rounding
                // from going up a level
                fill = Math.Ceiling(fill - 1e-9);
            }

            return Math.Max(MinZoom, Math.Min(MaxZoom, fill));
        }

        /// <summary>
        ///     pen for empty tile borders
        /// </summary>
        public Pen EmptyTileBorders = new Pen(Brushes.White, 1.0);

        /// <summary>
        ///     pen for Selection
        /// </summary>
        public Pen SelectionPen = new Pen(Brushes.Blue, 2.0);

        /// <summary>
        ///     background of selected area
        /// </summary>
        public Brush SelectedAreaFill =
            new SolidColorBrush(Color.FromArgb(33, Colors.RoyalBlue.R, Colors.RoyalBlue.G, Colors.RoyalBlue.B));

        /// <summary>
        ///     pen for empty tile background
        /// </summary>
        public Brush EmptyTileBrush = Brushes.Navy;

        /// <summary>
        ///     text on empty tiles
        /// </summary>        
        public FormattedText EmptyTileText =
            new FormattedText("We are sorry, but we don't\nhave imagery at this zoom\n     level for this region.",
                CultureInfo.CurrentUICulture,
                FlowDirection.LeftToRight,
                new Typeface("Arial"),
                16,
                Brushes.Blue);

        /// <summary>
        ///     map zooming type for mouse wheel
        /// </summary>
        [Category("GMap.NET")]
        [Description("map zooming type for mouse wheel")]
        public MouseWheelZoomType MouseWheelZoomType
        {
            get { return _core.MouseWheelZoomType; }
            set { _core.MouseWheelZoomType = value; }
        }

        /// <summary>
        ///     enable map zoom on mouse wheel
        /// </summary>
        [Category("GMap.NET")]
        [Description("enable map zoom on mouse wheel")]
        public bool MouseWheelZoomEnabled
        {
            get { return _core.MouseWheelZoomEnabled; }
            set { _core.MouseWheelZoomEnabled = value; }
        }

        /// <summary>
        ///     map dragg button
        /// </summary>
        [Category("GMap.NET")] public MouseButton[] DragButton = new[] { MouseButton.Right };

        /// <summary>
        ///     use circle for selection
        /// </summary>
        public bool SelectionUseCircle = false;

        /// <summary>
        ///     shows tile gridlines
        /// </summary>
        [Category("GMap.NET")]
        public bool ShowTileGridLines
        {
            get { return _showTileGridLines; }
            set
            {
                _showTileGridLines = value;
                InvalidateVisual();
            }
        }

        /// <summary>
        ///     retry count to get tile
        /// </summary>
        [Browsable(false)]
        public int RetryLoadTile
        {
            get { return _core.RetryLoadTile; }
            set { _core.RetryLoadTile = value; }
        }

        /// <summary>
        ///     how many levels of tiles are staying decompresed in memory
        /// </summary>
        [Browsable(false)]
        public int LevelsKeepInMemory
        {
            get { return _core.LevelsKeepInMemory; }
            set { _core.LevelsKeepInMemory = value; }
        }

        /// <summary>
        ///     current selected area in map
        /// </summary>
        private RectLatLng _selectedArea;

        [Browsable(false)]
        public RectLatLng SelectedArea
        {
            get { return _selectedArea; }
            set
            {
                _selectedArea = value;
                InvalidateVisual();
            }
        }

        /// <summary>
        ///     map boundaries
        /// </summary>
        public RectLatLng? BoundsOfMap = null;

        /// <summary>
        ///     occurs when mouse selection is changed
        /// </summary>
        public event SelectionChange OnSelectionChange;

        private static readonly DependencyPropertyKey MarkersKey
            = DependencyProperty.RegisterReadOnly("Markers",
                typeof(ObservableCollection<GMapMarker>),
                typeof(GMapControl),
                new FrameworkPropertyMetadata(null,
                    FrameworkPropertyMetadataOptions.None,
                    OnMarkersPropChanged));

        public static readonly DependencyProperty MarkersProperty = MarkersKey.DependencyProperty;

        /// <summary>
        ///     List of markers
        /// </summary>
        public ObservableCollection<GMapMarker> Markers
        {
            get { return (ObservableCollection<GMapMarker>)GetValue(MarkersProperty); }
            private set { SetValue(MarkersKey, value); }
        }

        private static void OnMarkersPropChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            ((GMapControl)d).OnMarkersPropChanged(e);
        }

        private void OnMarkersPropChanged(DependencyPropertyChangedEventArgs e)
        {
        }

        /// <summary>
        ///     current markers overlay offset
        /// </summary>
        internal readonly TranslateTransform MapTranslateTransform = new TranslateTransform();

        internal readonly TranslateTransform MapOverlayTranslateTransform = new TranslateTransform();

        internal ScaleTransform MapScaleTransform = new ScaleTransform();
        internal RotateTransform MapRotateTransform = new RotateTransform();

        protected bool DesignModeInConstruct
        {
            get { return DesignerProperties.GetIsInDesignMode(this); }
        }

        Canvas _mapCanvas;

        /// <summary>
        ///     markers overlay
        /// </summary>
        internal Canvas MapCanvas
        {
            get
            {
                if (_mapCanvas == null)
                {
                    if (VisualChildrenCount > 0)
                    {
                        var border = VisualTreeHelper.GetChild(this, 0) as Border;
                        var items = border.Child as ItemsPresenter;
                        var target = VisualTreeHelper.GetChild(items, 0);
                        _mapCanvas = target as Canvas;

                        _mapCanvas.RenderTransform = MapTranslateTransform;
                    }
                }

                return _mapCanvas;
            }
        }

        public GMaps Manager
        {
            get { return GMaps.Instance; }
        }

        static DataTemplate _dataTemplateInstance;
        static ItemsPanelTemplate _itemsPanelTemplateInstance;
        static Style _styleInstance;

        public GMapControl()
        {
            if (!DesignModeInConstruct)
            {
                #region -- templates --

                #region -- xaml --

                //  <ItemsControl Name="figures">
                //    <ItemsControl.ItemTemplate>
                //        <DataTemplate>
                //            <ContentPresenter Content="{Binding Path=Shape}" />
                //        </DataTemplate>
                //    </ItemsControl.ItemTemplate>
                //    <ItemsControl.ItemsPanel>
                //        <ItemsPanelTemplate>
                //            <Canvas />
                //        </ItemsPanelTemplate>
                //    </ItemsControl.ItemsPanel>
                //    <ItemsControl.ItemContainerStyle>
                //        <Style>
                //            <Setter Property="Canvas.Left" Value="{Binding Path=LocalPositionX}"/>
                //            <Setter Property="Canvas.Top" Value="{Binding Path=LocalPositionY}"/>
                //        </Style>
                //    </ItemsControl.ItemContainerStyle>
                //</ItemsControl> 

                #endregion

                if (_dataTemplateInstance == null)
                {
                    _dataTemplateInstance = new DataTemplate(typeof(GMapMarker));
                    {
                        var fef = new FrameworkElementFactory(typeof(ContentPresenter));
                        fef.SetBinding(ContentPresenter.ContentProperty, new Binding("Shape"));
                        _dataTemplateInstance.VisualTree = fef;
                    }
                }

                ItemTemplate = _dataTemplateInstance;

                if (_itemsPanelTemplateInstance == null)
                {
                    var factoryPanel = new FrameworkElementFactory(typeof(Canvas));
                    {
                        factoryPanel.SetValue(Panel.IsItemsHostProperty, true);

                        _itemsPanelTemplateInstance = new ItemsPanelTemplate();
                        {
                            _itemsPanelTemplateInstance.VisualTree = factoryPanel;
                        }
                    }
                }

                ItemsPanel = _itemsPanelTemplateInstance;

                if (_styleInstance == null)
                {
                    _styleInstance = new Style();
                    {
                        _styleInstance.Setters.Add(new Setter(Canvas.LeftProperty, new Binding("LocalPositionX")));
                        _styleInstance.Setters.Add(new Setter(Canvas.TopProperty, new Binding("LocalPositionY")));
                        _styleInstance.Setters.Add(new Setter(Panel.ZIndexProperty, new Binding("ZIndex")));
                    }
                }

                ItemContainerStyle = _styleInstance;

                #endregion

                Markers = new ObservableCollection<GMapMarker>();

                ClipToBounds = true;
                SnapsToDevicePixels = true;

                _core.SystemType = "WindowsPresentation";

                _core.RenderMode = RenderMode.WPF;

                _core.OnMapZoomChanged += ForceUpdateOverlays;
                _core.OnCurrentPositionChanged += CoreOnCurrentPositionChanged;
                Loaded += GMapControl_Loaded;
                Dispatcher.ShutdownStarted += Dispatcher_ShutdownStarted;
                SizeChanged += GMapControl_SizeChanged;

                // by default its internal property, feel free to use your own
                if (ItemsSource == null)
                    ItemsSource = Markers;

                _core.Zoom = (int)(double)ZoomProperty.DefaultMetadata.DefaultValue;
            }
        }

        private void CoreOnCurrentPositionChanged(PointLatLng pointLatLng)
        {
            Position = pointLatLng;
        }

        static GMapControl()
        {
            GMapImageProxy.Enable();
            GMaps.Instance.SQLitePing();
        }

        void InvalidatorEngage(object sender, ProgressChangedEventArgs e)
        {
            base.InvalidateVisual();
        }

        /// <summary>
        ///     enque built-in thread safe invalidation
        /// </summary>
        public new void InvalidateVisual()
        {
            if (_core.Refresh != null)
                _core.Refresh.Set();
        }

        /// <summary>
        ///     Invalidates the rendering of the element, and forces a complete new layout
        ///     pass. System.Windows.UIElement.OnRender(System.Windows.Media.DrawingContext)
        ///     is called after the layout cycle is completed. If not forced enques built-in thread safe invalidation
        /// </summary>
        /// <param name="forced"></param>
        public void InvalidateVisual(bool forced)
        {
            if (forced)
            {
                lock (_core.InvalidationLock)
                {
                    _core.LastInvalidation = DateTime.Now;
                }

                base.InvalidateVisual();
            }
            else
            {
                InvalidateVisual();
            }
        }

        protected override void OnItemsChanged(System.Collections.Specialized.NotifyCollectionChangedEventArgs e)
        {
            base.OnItemsChanged(e);

            if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Add)
            {
                ForceUpdateOverlays(e.NewItems);
            }
            else
            {
                InvalidateVisual();
            }
        }

        public void InitializeForBackgroundRendering(int width, int height)
        {
            Width = width;
            Height = height;

            if (!_core.IsStarted)
            {
                if (_lazyEvents)
                {
                    _lazyEvents = false;

                    if (_lazySetZoomToFitRect.HasValue)
                    {
                        SetZoomToFitRect(_lazySetZoomToFitRect.Value);
                        _lazySetZoomToFitRect = null;
                    }
                }

                _core.OnMapOpen();
                ForceUpdateOverlays();
            }

            _core.OnMapSizeChanged(width, height);

            if (_core.IsStarted)
            {
                if (IsRotated)
                {
                    UpdateRotationMatrix();
                }

                ForceUpdateOverlays();
            }

            UpdateLayout();
        }

        /// <summary>
        ///     inits core system
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        void GMapControl_Loaded(object sender, RoutedEventArgs e)
        {
            if (!_core.IsStarted)
            {
                if (_lazyEvents)
                {
                    _lazyEvents = false;

                    if (_lazySetZoomToFitRect.HasValue)
                    {
                        SetZoomToFitRect(_lazySetZoomToFitRect.Value);
                        _lazySetZoomToFitRect = null;
                    }
                }

                _core.OnMapOpen().ProgressChanged += InvalidatorEngage;
                ForceUpdateOverlays();

                if (Application.Current != null)
                {
                    _loadedApp = Application.Current;

                    _loadedApp.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle,
                        new Action(delegate()
                            {
                                _loadedApp.SessionEnding += Current_SessionEnding;
                            }
                        ));
                }
            }
        }

        Application _loadedApp;

        void Current_SessionEnding(object sender, SessionEndingCancelEventArgs e)
        {
            GMaps.Instance.CancelTileCaching();
        }

        void Dispatcher_ShutdownStarted(object sender, EventArgs e)
        {
            Dispose();
        }

        /// <summary>
        ///     recalculates size
        /// </summary>
        /// <param name="sender"></param>
        /// <param name="e"></param>
        void GMapControl_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            var constraint = e.NewSize;

            // 50px outside control
            //region = new GRect(-50, -50, (int)constraint.Width + 100, (int)constraint.Height + 100);

            // zoomed right out showing the whole world, so stay that way at the new size
            bool wasAtFloor = _core.CanWrapX
                              && Math.Abs(Zoom - GetMinZoomForSize(e.PreviousSize.Width, e.PreviousSize.Height)) < 1e-9;

            _core.OnMapSizeChanged((int)constraint.Width, (int)constraint.Height);

            if (_core.CanWrapX)
            {
                if (wasAtFloor)
                {
                    Zoom = EffectiveMinZoom;
                }

                // a bigger control needs a closer zoom to keep the world filling it
                CoerceValue(ZoomProperty);

                // a fractional zoom is scaled about the middle of the control, which has moved
                if (MapScaleTransform != null)
                {
                    MapScaleTransform.CenterX = constraint.Width / 2;
                    MapScaleTransform.CenterY = constraint.Height / 2;
                }
            }

            if (_core.IsStarted)
            {
                if (IsRotated)
                {
                    UpdateRotationMatrix();
                }

                ForceUpdateOverlays();
            }
        }

        void ForceUpdateOverlays()
        {
            ForceUpdateOverlays(ItemsSource);
        }

        /// <summary>
        ///     regenerates shape of route
        /// </summary>
        public virtual void RegenerateShape(IShapable s)
        {
            var marker = s as GMapMarker;

            if (s.Points == null || s.Points.Count <= 1)
            {
                marker.Shape = null;
                return;
            }

            // Routes are clipped to the visible area first. Local coordinates grow with zoom, and
            // WPF stops drawing a Path once they get too large, so a long route would vanish at
            // high zoom.
            if (s is GMapRoute gMapRoute && TryRegenerateClippedRoute(gMapRoute, marker))
            {
                return;
            }

            // Polygons, and routes before the control has been laid out, use the unclipped path
            marker.Position = s.Points[0];
            var localPath = new List<Point>(s.Points.Count);
            var offset = FromLatLngToLocal(s.Points[0]);

            if (_core.CanWrapX)
            {
                // Each point is taken in the copy of the world nearest the point before it, so the
                // shape follows round through the anti-meridian instead of jumping back across the
                // map. The first point is in the copy nearest the view, matching the offset.
                var projection = MapProvider.Projection;
                long worldWidth = _core.WorldWidthPixels;
                long lastX = 0;

                for (int i = 0; i < s.Points.Count; i++)
                {
                    var world = projection.FromLatLngToPixel(Core.WrapLongitude(s.Points[i]), _core.Zoom);

                    world.X += i == 0
                        ? _core.WorldOffsetNearestView(world.X)
                        : Core.ShiftToNearestWorld(world.X, lastX, worldWidth);
                    lastX = world.X;

                    var p = FromWorldPixelToLocal(world);
                    localPath.Add(new Point(p.X - offset.X, p.Y - offset.Y));
                }
            }
            else
            {
                foreach (var i in s.Points)
                {
                    var p = FromLatLngToLocal(i);
                    localPath.Add(new Point(p.X - offset.X, p.Y - offset.Y));
                }
            }

            var shape = s.CreatePath(localPath, true);

            if (marker.Shape is Path)
            {
                (marker.Shape as Path).Data = shape.Data;
            }
            else
            {
                marker.Shape = shape;
            }
        }

        /// <summary>
        ///     builds a route's shape from just the part of it near the visible area, thinning out
        ///     detail too small to see. returns false if the route cannot be clipped yet, so the
        ///     caller can fall back to the unclipped path
        /// </summary>
        bool TryRegenerateClippedRoute(GMapRoute route, GMapMarker marker)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0)
            {
                return false;
            }

            if (route.Points.Count < 2 || MapProvider == null || MapProvider.Projection == null)
            {
                return false;
            }

            int zoom = _core.Zoom;
            var projection = MapProvider.Projection;

            // One world pixel is 1/scale local pixels, so distances need converting to match
            double scale = MapScaleTransform != null ? Math.Max(MapScaleTransform.ScaleX, 1e-6) : 1.0;

            // Visible area in world pixels, from the four screen corners. Taken straight from the
            // map's own offsets rather than by way of lat/lng, because a view straddling the
            // anti-meridian would otherwise fold back into the world and turn the box inside out.
            double viewMinX = double.MaxValue, viewMinY = double.MaxValue;
            double viewMaxX = double.MinValue, viewMaxY = double.MinValue;
            var corners = new[]
            {
                new Point(0, 0),
                new Point(w, 0),
                new Point(0, h),
                new Point(w, h)
            };

            foreach (var c in corners)
            {
                var local = c;

                if (MapScaleTransform != null)
                {
                    local = MapScaleTransform.Inverse.Transform(local);
                }

                local = ApplyRotationInversion(local.X, local.Y);

                var pc = _core.FromLocalToWorldPixel((long)local.X, (long)local.Y);

                if (pc.X < viewMinX) viewMinX = pc.X;
                if (pc.X > viewMaxX) viewMaxX = pc.X;
                if (pc.Y < viewMinY) viewMinY = pc.Y;
                if (pc.Y > viewMaxY) viewMaxY = pc.Y;
            }

            // The existing shape already holds everything inside the box it was clipped to, so
            // while the view stays in that box it is still correct and only the marker's canvas
            // position needs to move. This is what makes panning a dense route cheap.
            if (route.GeometryValid
                && route.CacheZoom == zoom
                && route.CacheCount == route.Points.Count
                && route.GeometryScale == scale
                && route.GeometryRotated == IsRotated
                && viewMinX >= route.ClipMinX && viewMaxX <= route.ClipMaxX
                && viewMinY >= route.ClipMinY && viewMaxY <= route.ClipMaxY
                && (!_core.CanWrapX
                    || _core.WorldOffsetNearestView((long)route.GeometryAnchorWorldX)
                    == route.GeometryWorldOffset))
            {
                marker.Position = route.GeometryAnchor;
                return true;
            }

            EnsureRouteCache(route, zoom);

            // Clip to a box one screen larger than the view, so it can be panned a whole screen
            // before the geometry needs rebuilding
            double margin = Math.Max(w, h) / scale;
            double minX = viewMinX - margin;
            double minY = viewMinY - margin;
            double maxX = viewMaxX + margin;
            double maxY = viewMaxY + margin;

            // Raise the tolerance if the result is still too detailed to draw smoothly. Laps of a
            // circuit retrace the same pixels, so distance alone cannot thin a multi-lap route.
            double toleranceSquared = RouteSimplifyToleranceSquared / (scale * scale);
            List<List<Point>> figures;
            int total = 0;

            // Which repeats of the world the route has to be clipped against. Just the one it is
            // stored in for an ordinary map, but a wrapping map can be showing the route's own copy
            // and a neighbouring one at the same time, either side of the anti-meridian.
            var worldShifts = GetWorldShifts(route, minX, maxX);

            for (int attempt = 0; ; attempt++)
            {
                figures = ClipRouteAcrossWorlds(route, worldShifts,
                    minX, minY, maxX, maxY, toleranceSquared);

                total = 0;
                foreach (var fig in figures)
                {
                    total += fig.Count;
                }

                if (total <= RouteMaxRenderedPoints || attempt >= 3)
                {
                    break;
                }

                // Point count scales with 1/distance, and the tolerance is a squared distance
                double factor = (double)total / RouteMaxRenderedPoints;
                toleranceSquared *= factor * factor;
            }

            // Remember the box this shape covers, so pans within it need no work
            route.ClipMinX = minX;
            route.ClipMinY = minY;
            route.ClipMaxX = maxX;
            route.ClipMaxY = maxY;
            route.GeometryScale = scale;
            route.GeometryRotated = IsRotated;
            route.GeometryValid = true;

            if (figures.Count == 0)
            {
                // Route is outside the box. Empty the geometry rather than dropping the Path,
                // which carries the styling applied when the route was added.
                if (marker.Shape is Path offscreenPath)
                {
                    offscreenPath.Data = null;
                }
                else
                {
                    marker.Shape = null;
                }

                return true;
            }

            // Anchor on the centre of the clip box. It has to be a fixed location rather than the
            // centre of the view, or marker.Position would change on every pan and force a
            // rebuild. The anchor cancels out on screen because the geometry offset and the
            // shape's canvas position both come from marker.Position.
            long anchorX = (long)((minX + maxX) / 2);

            if (_core.CanWrapX)
            {
                // the clip box can sit outside the world, so name the anchor by the real place it
                // falls on. picking the copy nearest the view puts it straight back where it was,
                // and the shape's canvas position is worked out the same way, so the two still agree
                anchorX = _core.WrapWorldX(anchorX);
            }

            var anchor = projection.FromPixelToLatLng(new GPoint(anchorX, (long)((minY + maxY) / 2)),
                zoom);
            var offset = FromLatLngToLocal(anchor);
            route.GeometryAnchor = anchor;

            // remembered so the cheap path above can tell when the anchor has moved into a different
            // repeat of the world and the geometry is no longer in the right place
            route.GeometryAnchorWorldX = projection.FromLatLngToPixel(anchor, zoom).X;
            route.GeometryWorldOffset = _core.CanWrapX
                ? _core.WorldOffsetNearestView((long)route.GeometryAnchorWorldX)
                : 0;

            // Convert the kept points to local coordinates relative to the anchor. Mirrors
            // FromLatLngToLocal - offset, then scale, then rotation - without the projection.
            double offX = _core.RenderOffset.X - _core.CompensationOffset.X;
            double offY = _core.RenderOffset.Y - _core.CompensationOffset.Y;

            foreach (var fig in figures)
            {
                for (int i = 0; i < fig.Count; i++)
                {
                    var p = new Point(fig[i].X + offX, fig[i].Y + offY);

                    if (MapScaleTransform != null)
                    {
                        p = MapScaleTransform.Transform(p);
                    }

                    if (IsRotated)
                    {
                        p = _rotationMatrix.Transform(p);
                    }

                    fig[i] = new Point(p.X - offset.X, p.Y - offset.Y);
                }
            }

            marker.Position = anchor;

            // Reuse the existing Path, which carries the styling applied when the route was added.
            // Only its geometry changes, so there is no need to build a new Path and blur effect.
            if (marker.Shape is Path existingPath)
            {
                existingPath.Data = BuildPolylineGeometry(figures);
            }
            else
            {
                var shape = route.CreatePath(figures[0], true);

                if (figures.Count > 1)
                {
                    shape.Data = BuildPolylineGeometry(figures);
                }

                marker.Shape = shape;
            }

            return true;
        }

        /// <summary>
        ///     squared distance in local pixels below which a route point is dropped, being too
        ///     close to the last one kept to tell apart at the current zoom
        /// </summary>
        const double RouteSimplifyToleranceSquared = 1.0;

        /// <summary>
        ///     most points a single route's geometry may hold before the tolerance is raised
        /// </summary>
        const int RouteMaxRenderedPoints = 50000;

        /// <summary>
        ///     makes sure the route's cached world pixel coordinates match the given zoom
        /// </summary>
        void EnsureRouteCache(GMapRoute route, int zoom)
        {
            int count = route.Points.Count;
            bool wrap = _core.CanWrapX;

            if (route.CacheZoom == zoom && route.CacheCount == count && route.CacheX != null
                && route.CacheWrapped == wrap)
            {
                return;
            }

            var projection = MapProvider.Projection;
            double[] xs = new double[count];
            double[] ys = new double[count];

            for (int i = 0; i < count; i++)
            {
                var point = route.Points[i];

                if (wrap)
                {
                    // A path worked out eastwards can easily carry on past 180 rather than coming back
                    // in at -180. The projection would clamp those to the edge of the world, which
                    // draws the route pinned to the anti-meridian and loses where it really went.
                    point = Core.WrapLongitude(point);
                }

                var p = projection.FromLatLngToPixel(point, zoom);
                xs[i] = p.X;
                ys[i] = p.Y;
            }

            double worldWidth = wrap ? _core.WorldWidthPixels : 0;

            if (wrap && worldWidth > 0)
            {
                // A leg going east past the anti-meridian comes back as a lat/lng near -180, which
                // in world pixels is right the way back at the other side of the map. Follow it into
                // the next repeat of the world instead, so it is drawn as the short hop it really
                // is. Whole world widths only, so the point still means the same place.
                for (int i = 1; i < count; i++)
                {
                    // measured against the point before it, which has already been followed round,
                    // so a route going the whole way round the world keeps building up
                    double step = xs[i] - xs[i - 1];

                    xs[i] -= Math.Round(step / worldWidth) * worldWidth;
                }
            }

            double minX = double.MaxValue, maxX = double.MinValue;

            for (int i = 0; i < count; i++)
            {
                if (xs[i] < minX) minX = xs[i];
                if (xs[i] > maxX) maxX = xs[i];
            }

            route.CacheX = xs;
            route.CacheY = ys;
            route.CacheCount = count;
            route.CacheZoom = zoom;
            route.CacheMinX = count > 0 ? minX : 0;
            route.CacheMaxX = count > 0 ? maxX : 0;
            route.CacheWrapped = wrap;
        }

        /// <summary>
        ///     most repeats of the world a single route is clipped against, a guard against a
        ///     pathologically wide clip box asking for an unbounded amount of work
        /// </summary>
        const int MaxRouteWorldRepeats = 4;

        /// <summary>
        ///     the whole world widths a route has to be moved by to land in the clip box. one entry
        ///     per repeat of the world the route shows up in, and always just {0} when the map does
        ///     not wrap
        /// </summary>
        List<double> GetWorldShifts(GMapRoute route, double minX, double maxX)
        {
            var shifts = new List<double>(1);

            double worldWidth = _core.CanWrapX ? _core.WorldWidthPixels : 0;

            if (worldWidth <= 0)
            {
                shifts.Add(0);
                return shifts;
            }

            // A shift of n world widths is worth clipping when it puts some part of the route inside
            // the box, so n runs over where the route's own span overlaps it
            long first = (long)Math.Ceiling((minX - route.CacheMaxX) / worldWidth);
            long last = (long)Math.Floor((maxX - route.CacheMinX) / worldWidth);

            if (last < first)
            {
                // route is outside the box in every repeat, but still clip once so the geometry is
                // emptied rather than left showing a stale shape
                shifts.Add(0);
                return shifts;
            }

            if (last - first + 1 > MaxRouteWorldRepeats)
            {
                last = first + MaxRouteWorldRepeats - 1;
            }

            for (long n = first; n <= last; n++)
            {
                shifts.Add(n * worldWidth);
            }

            return shifts;
        }

        /// <summary>
        ///     clips a route against the box once per repeat of the world it appears in, and puts the
        ///     results back into the same coordinates the geometry is built in
        /// </summary>
        List<List<Point>> ClipRouteAcrossWorlds(GMapRoute route, List<double> worldShifts,
            double minX, double minY, double maxX, double maxY, double toleranceSquared)
        {
            if (worldShifts.Count == 1 && worldShifts[0] == 0)
            {
                return ClipAndSimplify(route.CacheX, route.CacheY, route.CacheCount,
                    minX, minY, maxX, maxY, toleranceSquared);
            }

            var figures = new List<List<Point>>();

            foreach (double shift in worldShifts)
            {
                // Move the box rather than the route, so the cached coordinates are never copied,
                // then put the shift back on the few points that survived
                var part = ClipAndSimplify(route.CacheX, route.CacheY, route.CacheCount,
                    minX - shift, minY, maxX - shift, maxY, toleranceSquared);

                if (shift != 0)
                {
                    foreach (var fig in part)
                    {
                        for (int i = 0; i < fig.Count; i++)
                        {
                            fig[i] = new Point(fig[i].X + shift, fig[i].Y);
                        }
                    }
                }

                figures.AddRange(part);
            }

            return figures;
        }

        /// <summary>
        ///     clips a route to a rectangle and drops points closer together than the tolerance,
        ///     in one pass. returns the parts left over as one or more separate lines
        /// </summary>
        static List<List<Point>> ClipAndSimplify(double[] xs, double[] ys, int count,
            double minX, double minY, double maxX, double maxY, double toleranceSquared)
        {
            const double eps = 1e-6;
            var result = new List<List<Point>>();

            if (count < 2)
            {
                return result;
            }

            List<Point> current = null;
            Point lastKept = default;
            Point pending = default;
            bool hasPending = false;

            // Carried over each time round so every point is only classified once
            int code0 = OutCode(xs[0], ys[0], minX, minY, maxX, maxY);

            for (int i = 0; i + 1 < count; i++)
            {
                double x0 = xs[i], y0 = ys[i];
                double x1 = xs[i + 1], y1 = ys[i + 1];
                int code1 = OutCode(x1, y1, minX, minY, maxX, maxY);

                // Both ends past the same edge, so it cannot cross the box
                if ((code0 & code1) != 0)
                {
                    CloseFigure(result, ref current, ref lastKept, ref pending, ref hasPending);
                    code0 = code1;
                    continue;
                }

                // Fully inside, the common case, so skip the clipping maths and just thin it
                if ((code0 | code1) == 0)
                {
                    if (current == null)
                    {
                        current = new List<Point> { new Point(x0, y0) };
                        lastKept = current[0];
                        hasPending = false;
                    }

                    double idx = x1 - lastKept.X;
                    double idy = y1 - lastKept.Y;

                    if (idx * idx + idy * idy >= toleranceSquared)
                    {
                        current.Add(new Point(x1, y1));
                        lastKept = new Point(x1, y1);
                        hasPending = false;
                    }
                    else
                    {
                        pending = new Point(x1, y1);
                        hasPending = true;
                    }

                    code0 = code1;
                    continue;
                }

                code0 = code1;

                double dx = x1 - x0, dy = y1 - y0;
                double t0 = 0.0, t1 = 1.0;

                bool visible =
                    ClipEdge(-dx, x0 - minX, ref t0, ref t1) &&
                    ClipEdge(dx, maxX - x0, ref t0, ref t1) &&
                    ClipEdge(-dy, y0 - minY, ref t0, ref t1) &&
                    ClipEdge(dy, maxY - y0, ref t0, ref t1);

                if (!visible)
                {
                    CloseFigure(result, ref current, ref lastKept, ref pending, ref hasPending);
                    continue;
                }

                var a = new Point(x0 + t0 * dx, y0 + t0 * dy);
                var b = new Point(x1 - (1.0 - t1) * dx, y1 - (1.0 - t1) * dy);

                if (current == null ||
                    Math.Abs(lastKept.X - a.X) > eps || Math.Abs(lastKept.Y - a.Y) > eps)
                {
                    // First segment in view, or it came back into the box somewhere else
                    CloseFigure(result, ref current, ref lastKept, ref pending, ref hasPending);
                    current = new List<Point> { a };
                    lastKept = a;
                }

                bool leavesBox = t1 < 1.0 - eps;

                if (leavesBox)
                {
                    // Keep the exact point it leaves on, then end the line
                    current.Add(b);
                    lastKept = b;
                    hasPending = false;
                    CloseFigure(result, ref current, ref lastKept, ref pending, ref hasPending);
                    continue;
                }

                double ddx = b.X - lastKept.X;
                double ddy = b.Y - lastKept.Y;

                if (ddx * ddx + ddy * ddy >= toleranceSquared)
                {
                    current.Add(b);
                    lastKept = b;
                    hasPending = false;
                }
                else
                {
                    // Too close to see, but hold on to it so the line still ends in the right place
                    pending = b;
                    hasPending = true;
                }
            }

            CloseFigure(result, ref current, ref lastKept, ref pending, ref hasPending);

            return result;
        }

        /// <summary>
        ///     ends the line being built, adding back any point held over by thinning so it
        ///     finishes in the right place
        /// </summary>
        static void CloseFigure(List<List<Point>> result, ref List<Point> current,
            ref Point lastKept, ref Point pending, ref bool hasPending)
        {
            if (current != null)
            {
                if (hasPending)
                {
                    current.Add(pending);
                }

                if (current.Count > 1)
                {
                    result.Add(current);
                }
            }

            current = null;
            hasPending = false;
            lastKept = default(Point);
            pending = default(Point);
        }

        /// <summary>
        ///     builds a geometry holding one open line per clipped part of the route
        /// </summary>
        static StreamGeometry BuildPolylineGeometry(List<List<Point>> figures)
        {
            var geometry = new StreamGeometry();

            using (var ctx = geometry.Open())
            {
                foreach (var fig in figures)
                {
                    if (fig.Count < 2)
                    {
                        continue;
                    }

                    ctx.BeginFigure(fig[0], false, false);
                    ctx.PolyLineTo(fig, true, true);
                }
            }

            geometry.Freeze();
            return geometry;
        }

        /// <summary>
        ///     one bit per edge of the box the point falls outside of, or zero if it is inside
        /// </summary>
        static int OutCode(double x, double y, double minX, double minY, double maxX, double maxY)
        {
            int code = 0;

            if (x < minX) code |= 1;
            else if (x > maxX) code |= 2;

            if (y < minY) code |= 4;
            else if (y > maxY) code |= 8;

            return code;
        }

        /// <summary>
        ///     trims the visible span of a segment against one edge of the box, or returns false if
        ///     it falls entirely outside that edge
        /// </summary>
        static bool ClipEdge(double p, double q, ref double t0, ref double t1)
        {
            if (Math.Abs(p) < 1e-12)
            {
                // Runs parallel to this edge, so only outside if it is on the wrong side
                return q >= 0;
            }

            double r = q / p;

            if (p < 0)
            {
                if (r > t1) return false;
                if (r > t0) t0 = r;
            }
            else
            {
                if (r < t0) return false;
                if (r < t1) t1 = r;
            }

            return true;
        }

        void ForceUpdateOverlays(System.Collections.IEnumerable items)
        {
            using (Dispatcher.DisableProcessing())
            {
                UpdateMarkersOffset();

                foreach (GMapMarker i in items)
                {
                    if (i != null)
                    {
                        i.ForceUpdateLocalPosition(this);

                        if (i is IShapable)
                            RegenerateShape(i as IShapable);
                    }
                }
            }

            InvalidateVisual();
        }

        /// <summary>
        ///     brings overlays back in step after the map has been moved. usually the overlay canvas
        ///     just slides with the map, but a rotated or continuously scrolling map needs each
        ///     overlay's position worked out again - on a wrapping map because the repeat of the
        ///     world an overlay belongs in changes as the view crosses the anti-meridian
        /// </summary>
        void UpdateOverlaysAfterMove()
        {
            if (IsRotated || _core.CanWrapX)
            {
                ForceUpdateOverlays();
            }
            else
            {
                UpdateMarkersOffset();
            }
        }

        /// <summary>
        ///     updates markers overlay offset
        /// </summary>
        void UpdateMarkersOffset()
        {
            if (MapCanvas != null)
            {
                if (MapScaleTransform != null)
                {
                    var tp = MapScaleTransform.Transform(new Point(_core.RenderOffset.X,
                        _core.RenderOffset.Y));
                    MapOverlayTranslateTransform.X = tp.X;
                    MapOverlayTranslateTransform.Y = tp.Y;

                    // map is scaled already
                    MapTranslateTransform.X = _core.RenderOffset.X;
                    MapTranslateTransform.Y = _core.RenderOffset.Y;
                }
                else
                {
                    MapTranslateTransform.X = _core.RenderOffset.X;
                    MapTranslateTransform.Y = _core.RenderOffset.Y;

                    MapOverlayTranslateTransform.X = MapTranslateTransform.X;
                    MapOverlayTranslateTransform.Y = MapTranslateTransform.Y;
                }
            }
        }

        public Brush EmptyMapBackground = Brushes.WhiteSmoke;

        /// <summary>
        ///     render map in WPF
        /// </summary>
        /// <param name="g"></param>
        void DrawMap(DrawingContext g)
        {
            if (MapProvider == EmptyProvider.Instance || MapProvider == null)
            {
                return;
            }

            _core.TileDrawingListLock.AcquireReaderLock();
            _core.Matrix.EnterReadLock();

            try
            {
                foreach (var tilePoint in _core.TileDrawingList)
                {
                    _core.TileRect.Location = tilePoint.PosPixel;
                    _core.TileRect.OffsetNegative(_core.CompensationOffset);

                    //if(region.IntersectsWith(Core.tileRect) || IsRotated)
                    {
                        bool found = false;

                        var t = _core.Matrix.GetTileWithNoLock(_core.Zoom, tilePoint.PosXY);

                        if (t.NotEmpty)
                        {
                            foreach (GMapImage img in t.Overlays)
                            {
                                if (img != null && img.Img != null)
                                {
                                    if (!found)
                                        found = true;

                                    var imgRect = new Rect(_core.TileRect.X + 0.6,
                                        _core.TileRect.Y + 0.6,
                                        _core.TileRect.Width + 0.6,
                                        _core.TileRect.Height + 0.6);

                                    if (img.IsChild)
                                    {
                                        var childImgRect =
                                            new Rect(_core.TileRect.X + _core.TileRect.Width * img.Xoff / (double)img.Ix + 0.6,
                                                _core.TileRect.Y + _core.TileRect.Height * img.Yoff / (double)img.Ix + 0.6,
                                                _core.TileRect.Width / (double)img.Ix + 0.6,
                                                _core.TileRect.Height / (double)img.Ix + 0.6);

                                        g.DrawImage(img.Img, childImgRect);
                                    }
                                    else if (!img.IsParent)
                                    {
                                        g.DrawImage(img.Img, imgRect);
                                    }
                                    else
                                    {
                                        // TODO: move calculations to loader thread
                                        var geometry = new RectangleGeometry(imgRect);
                                        var parentImgRect =
                                            new Rect(_core.TileRect.X - _core.TileRect.Width * img.Xoff + 0.6,
                                                _core.TileRect.Y - _core.TileRect.Height * img.Yoff + 0.6,
                                                _core.TileRect.Width * img.Ix + 0.6,
                                                _core.TileRect.Height * img.Ix + 0.6);

                                        g.PushClip(geometry);
                                        g.DrawImage(img.Img, parentImgRect);
                                        g.Pop();
                                        geometry = null;
                                    }
                                }
                            }
                        }
                        else if (FillEmptyTiles && MapProvider.Projection is MercatorProjection)
                        {
                            #region -- fill empty tiles --

                            int zoomOffset = 1;
                            var parentTile = Tile.Empty;
                            long ix = 0;

                            while (!parentTile.NotEmpty && zoomOffset < _core.Zoom && zoomOffset <= LevelsKeepInMemory)
                            {
                                ix = (long)Math.Pow(2, zoomOffset);
                                parentTile = _core.Matrix.GetTileWithNoLock(_core.Zoom - zoomOffset++,
                                    new GPoint((int)(tilePoint.PosXY.X / ix), (int)(tilePoint.PosXY.Y / ix)));
                            }

                            if (parentTile.NotEmpty)
                            {
                                long xOff = Math.Abs(tilePoint.PosXY.X - parentTile.Pos.X * ix);
                                long yOff = Math.Abs(tilePoint.PosXY.Y - parentTile.Pos.Y * ix);

                                var geometry =
                                    new RectangleGeometry(new Rect(_core.TileRect.X + 0.6,
                                        _core.TileRect.Y + 0.6,
                                        _core.TileRect.Width + 0.6,
                                        _core.TileRect.Height + 0.6));
                                var parentImgRect = new Rect(_core.TileRect.X - _core.TileRect.Width * xOff + 0.6,
                                    _core.TileRect.Y - _core.TileRect.Height * yOff + 0.6,
                                    _core.TileRect.Width * ix + 0.6,
                                    _core.TileRect.Height * ix + 0.6);

                                // render tile 
                                {
                                    foreach (GMapImage img in parentTile.Overlays)
                                    {
                                        if (img != null && img.Img != null && !img.IsParent && !img.IsChild)
                                        {
                                            if (!found)
                                                found = true;

                                            g.PushClip(geometry);
                                            g.DrawImage(img.Img, parentImgRect);
                                            g.DrawRectangle(SelectedAreaFill, null, geometry.Bounds);
                                            g.Pop();
                                        }
                                    }
                                }

                                geometry = null;
                            }

                            #endregion
                        }

                        // add text if tile is missing
                        if (!found)
                        {
                            lock (_core.FailedLoads)
                            {
                                var lt = new LoadTask(tilePoint.PosXY, _core.Zoom);

                                if (_core.FailedLoads.ContainsKey(lt))
                                {
                                    g.DrawRectangle(EmptyTileBrush,
                                        EmptyTileBorders,
                                        new Rect(_core.TileRect.X,
                                            _core.TileRect.Y,
                                            _core.TileRect.Width,
                                            _core.TileRect.Height));

                                    var ex = _core.FailedLoads[lt];

                                    var tileText = new FormattedText("Exception: " + ex.Message,
                                        CultureInfo.CurrentUICulture,
                                        FlowDirection.LeftToRight,
                                        _tileTypeface,
                                        14,
                                        Brushes.Red);

                                    tileText.MaxTextWidth = _core.TileRect.Width - 11;

                                    g.DrawText(tileText, new Point(_core.TileRect.X + 11, _core.TileRect.Y + 11));

                                    g.DrawText(EmptyTileText,
                                        new Point(
                                            _core.TileRect.X + _core.TileRect.Width / 2 - EmptyTileText.Width / 2,
                                            _core.TileRect.Y + _core.TileRect.Height / 2 - EmptyTileText.Height / 2));
                                }
                            }
                        }

                        if (ShowTileGridLines)
                        {
                            g.DrawRectangle(null,
                                EmptyTileBorders,
                                new Rect(_core.TileRect.X,
                                    _core.TileRect.Y,
                                    _core.TileRect.Width,
                                    _core.TileRect.Height));

                            if (tilePoint.PosXY == _core.CenterTileXYLocation)
                            {
                                var tileText = new FormattedText("CENTER:" + tilePoint.ToString(),
                                    CultureInfo.CurrentUICulture,
                                    FlowDirection.LeftToRight,
                                    _tileTypeface,
                                    16,
                                    Brushes.Red);
                                tileText.MaxTextWidth = _core.TileRect.Width;
                                g.DrawText(tileText,
                                    new Point(
                                        _core.TileRect.X + _core.TileRect.Width / 2 - EmptyTileText.Width / 2,
                                        _core.TileRect.Y + _core.TileRect.Height / 2 - tileText.Height / 2));
                            }
                            else
                            {
                                var tileText = new FormattedText("TILE: " + tilePoint.ToString(),
                                    CultureInfo.CurrentUICulture,
                                    FlowDirection.LeftToRight,
                                    _tileTypeface,
                                    16,
                                    Brushes.Red);
                                tileText.MaxTextWidth = _core.TileRect.Width;
                                g.DrawText(tileText,
                                    new Point(
                                        _core.TileRect.X + _core.TileRect.Width / 2 - EmptyTileText.Width / 2,
                                        _core.TileRect.Y + _core.TileRect.Height / 2 - tileText.Height / 2));
                            }
                        }
                    }
                }
            }
            finally
            {
                _core.Matrix.LeaveReadLock();
                _core.TileDrawingListLock.ReleaseReaderLock();
            }
        }

        /// <summary>
        ///     gets image of the current view
        /// </summary>
        /// <returns></returns>
        public ImageSource ToImageSource()
        {
            FrameworkElement obj = this;

            // Save current canvas transform
            var transform = obj.LayoutTransform;
            obj.LayoutTransform = null;

            // fix margin offset as well
            var margin = obj.Margin;
            obj.Margin = new Thickness(0,
                0,
                margin.Right - margin.Left,
                margin.Bottom - margin.Top);

            // Get the size of canvas
            var size = new Size(obj.ActualWidth, obj.ActualHeight);

            // force control to Update
            obj.Measure(size);
            obj.Arrange(new Rect(size));

            var bmp = new RenderTargetBitmap(
                (int)size.Width,
                (int)size.Height,
                96,
                96,
                PixelFormats.Pbgra32);

            bmp.Render(obj);

            if (bmp.CanFreeze)
            {
                bmp.Freeze();
            }

            // return values as they were before
            obj.LayoutTransform = transform;
            obj.Margin = margin;

            return bmp;
        }

        /// <summary>
        ///     sets zoom to max to fit rect
        /// </summary>
        /// <param name="rect">area</param>
        /// <returns></returns>
        public bool SetZoomToFitRect(RectLatLng rect)
        {
            if (_lazyEvents)
            {
                _lazySetZoomToFitRect = rect;
            }
            else
            {
                int maxZoom = _core.GetMaxZoomToFitRect(rect);
                if (maxZoom > 0)
                {
                    double centerLng = rect.Lng + rect.WidthLng / 2;

                    // the middle of a rect passing through the anti-meridian can read past 180, so
                    // bring it back to the longitude that means the same place
                    while (centerLng > 180) centerLng -= 360;
                    while (centerLng < -180) centerLng += 360;

                    var center = new PointLatLng(rect.Lat - rect.HeightLat / 2, centerLng);
                    Position = center;

                    if (maxZoom > MaxZoom)
                    {
                        maxZoom = MaxZoom;
                    }

                    if (_core.Zoom != maxZoom)
                    {
                        Zoom = maxZoom;
                    }

                    return true;
                }
            }

            return false;
        }

        RectLatLng? _lazySetZoomToFitRect;
        bool _lazyEvents = true;

        /// <summary>
        ///     sets to max zoom to fit all markers and centers them in map
        /// </summary>
        /// <param name="zIndex">z index or null to check all</param>
        /// <returns></returns>
        public bool ZoomAndCenterMarkers(int? zIndex)
        {
            var rect = GetRectOfAllMarkers(zIndex);
            if (rect.HasValue)
            {
                return SetZoomToFitRect(rect.Value);
            }

            return false;
        }

        /// <summary>
        ///     gets rectangle with all objects inside
        /// </summary>
        /// <param name="zIndex">z index or null to check all</param>
        /// <returns></returns>
        public RectLatLng? GetRectOfAllMarkers(int? zIndex)
        {
            RectLatLng? ret = null;

            double left = double.MaxValue;
            double top = double.MinValue;
            double right = double.MinValue;
            double bottom = double.MaxValue;
            IEnumerable<GMapMarker> overlays;

            overlays = zIndex.HasValue
                ? ItemsSource.Cast<GMapMarker>().Where(p => p != null && p.ZIndex == zIndex)
                : ItemsSource.Cast<GMapMarker>();

            var longitudes = new List<double>();

            if (overlays != null)
            {
                foreach (var m in overlays)
                {
                    if (m.Shape != null && m.Shape.Visibility == Visibility.Visible)
                    {
                        // left
                        if (m.Position.Lng < left)
                        {
                            left = m.Position.Lng;
                        }

                        // top
                        if (m.Position.Lat > top)
                        {
                            top = m.Position.Lat;
                        }

                        // right
                        if (m.Position.Lng > right)
                        {
                            right = m.Position.Lng;
                        }

                        // bottom
                        if (m.Position.Lat < bottom)
                        {
                            bottom = m.Position.Lat;
                        }

                        longitudes.Add(m.Position.Lng);
                    }
                }
            }

            if (left != double.MaxValue && right != double.MinValue && top != double.MinValue &&
                bottom != double.MaxValue)
            {
                if (_core.CanWrapX && Core.TryGetWrappedLngSpan(longitudes, out double wrappedLeft,
                        out double wrappedRight))
                {
                    left = wrappedLeft;
                    right = wrappedRight;
                }

                ret = RectLatLng.FromLTRB(left, top, right, bottom);
            }

            return ret;
        }


        /// <summary>
        ///     offset position in pixels
        /// </summary>
        /// <param name="x"></param>
        /// <param name="y"></param>
        public void Offset(int x, int y)
        {
            if (IsLoaded)
            {
                if (IsRotated)
                {
                    var p = new Point(x, y);
                    p = _rotationMatrixInvert.Transform(p);
                    x = (int)p.X;
                    y = (int)p.Y;

                    _core.DragOffset(new GPoint(x, y));

                    ForceUpdateOverlays();
                }
                else
                {
                    _core.DragOffset(new GPoint(x, y));

                    UpdateOverlaysAfterMove();
                    InvalidateVisual(true);
                }
            }
        }

        public void SmoothOffset(long x, long y)
        {
            if (IsLoaded)
            {
                if (IsRotated)
                {
                    var p = new Point(x, y);
                    p = _rotationMatrixInvert.Transform(p);
                    x = (int)p.X;
                    y = (int)p.Y;

                    _core.SmoothOffset(new GPoint(x, y));

                    ForceUpdateOverlays();
                }
                else
                {
                    _core.SmoothOffset(new GPoint(x, y));

                    UpdateOverlaysAfterMove();
                    InvalidateVisual(true);
                }
            }
        }

        public void Transform(Point p)
        {
            if (MapScaleTransform != null)
            {
                p = MapScaleTransform.Inverse.Transform(p);
            }

            p = ApplyRotationInversion(p.X, p.Y);

            InvalidateVisual();
        }

        readonly RotateTransform _rotationMatrix = new RotateTransform();
        GeneralTransform _rotationMatrixInvert = new RotateTransform();

        /// <summary>
        ///     updates rotation matrix
        /// </summary>
        void UpdateRotationMatrix()
        {
            var center = new Point(ActualWidth / 2.0, ActualHeight / 2.0);

            _rotationMatrix.Angle = -Bearing;
            _rotationMatrix.CenterY = center.Y;
            _rotationMatrix.CenterX = center.X;

            _rotationMatrixInvert = _rotationMatrix.Inverse;
        }

        /// <summary>
        ///     returs true if map bearing is not zero
        /// </summary>
        public bool IsRotated
        {
            get { return _core.IsRotated; }
        }

        /// <summary>
        ///     bearing for rotation of the map
        /// </summary>
        [Category("GMap.NET")]
        public float Bearing
        {
            get { return _core.Bearing; }
            set
            {
                if (_core.Bearing != value)
                {
                    bool resize = _core.Bearing == 0;
                    _core.Bearing = value;

                    UpdateRotationMatrix();

                    if (value != 0 && value % 360 != 0)
                    {
                        _core.IsRotated = true;

                        if (_core.TileRectBearing.Size == _core.TileRect.Size)
                        {
                            _core.TileRectBearing = _core.TileRect;
                            _core.TileRectBearing.Inflate(1, 1);
                        }
                    }
                    else
                    {
                        _core.IsRotated = false;
                        _core.TileRectBearing = _core.TileRect;
                    }

                    if (resize)
                    {
                        _core.OnMapSizeChanged((int)ActualWidth, (int)ActualHeight);
                    }

                    if (_core.IsStarted)
                    {
                        ForceUpdateOverlays();
                    }
                }
            }
        }

        /// <summary>
        ///     apply transformation if in rotation mode
        /// </summary>
        Point ApplyRotation(double x, double y)
        {
            var ret = new Point(x, y);

            if (IsRotated)
            {
                ret = _rotationMatrix.Transform(ret);
            }

            return ret;
        }

        /// <summary>
        ///     apply transformation if in rotation mode
        /// </summary>
        Point ApplyRotationInversion(double x, double y)
        {
            var ret = new Point(x, y);

            if (IsRotated)
            {
                ret = _rotationMatrixInvert.Transform(ret);
            }

            return ret;
        }

        /// <summary>
        ///     local corners of an area on a wrapping map, both in the same copy of the world, the one
        ///     nearest the view. the east edge can read past 180, so it is placed by the area's width
        ///     from the west edge rather than by its own longitude
        /// </summary>
        void GetWrappedAreaCorners(RectLatLng area, out GPoint topLeft, out GPoint bottomRight)
        {
            var projection = MapProvider.Projection;
            var west = projection.FromLatLngToPixel(Core.WrapLongitude(area.LocationTopLeft), _core.Zoom);
            long south = projection.FromLatLngToPixel(area.Bottom, area.Left, _core.Zoom).Y;
            long width = (long)Math.Round(area.WidthLng / 360 * _core.WorldWidthPixels);

            west.X += _core.WorldOffsetNearestView(west.X + width / 2);

            topLeft = FromWorldPixelToLocal(west);
            bottomRight = FromWorldPixelToLocal(new GPoint(west.X + width, south));
        }

        /// <summary>
        ///     world pixel under a point on the control, in whichever copy of the world is showing
        ///     there rather than folded back to the real one
        /// </summary>
        GPoint LocalToWorldPixel(Point local)
        {
            if (MapScaleTransform != null)
            {
                local = MapScaleTransform.Inverse.Transform(local);
            }

            local = ApplyRotationInversion(local.X, local.Y);

            return _core.FromLocalToWorldPixel((long)local.X, (long)local.Y);
        }

        #region UserControl Events

        protected override void OnRender(DrawingContext drawingContext)
        {
            if (!_core.IsStarted)
                return;

            drawingContext.DrawRectangle(EmptyMapBackground, null, new Rect(RenderSize));

            if (IsRotated)
            {
                drawingContext.PushTransform(_rotationMatrix);

                if (MapScaleTransform != null)
                {
                    drawingContext.PushTransform(MapScaleTransform);
                    drawingContext.PushTransform(MapTranslateTransform);
                    {
                        DrawMap(drawingContext);
                    }
                    drawingContext.Pop();
                    drawingContext.Pop();
                }
                else
                {
                    drawingContext.PushTransform(MapTranslateTransform);
                    {
                        DrawMap(drawingContext);
                    }
                    drawingContext.Pop();
                }

                drawingContext.Pop();
            }
            else
            {
                if (MapScaleTransform != null)
                {
                    drawingContext.PushTransform(MapScaleTransform);
                    drawingContext.PushTransform(MapTranslateTransform);
                    {
                        DrawMap(drawingContext);

#if DEBUG
                        drawingContext.DrawLine(_virtualCenterCrossPen, new Point(-20, 0), new Point(20, 0));
                        drawingContext.DrawLine(_virtualCenterCrossPen, new Point(0, -20), new Point(0, 20));
#endif
                    }
                    drawingContext.Pop();
                    drawingContext.Pop();
                }
                else
                {
                    drawingContext.PushTransform(MapTranslateTransform);
                    {
                        DrawMap(drawingContext);
#if DEBUG
                        drawingContext.DrawLine(_virtualCenterCrossPen, new Point(-20, 0), new Point(20, 0));
                        drawingContext.DrawLine(_virtualCenterCrossPen, new Point(0, -20), new Point(0, 20));
#endif
                    }
                    drawingContext.Pop();
                }
            }

            // selection
            if (!SelectedArea.IsEmpty)
            {
                var p1 = FromLatLngToLocal(SelectedArea.LocationTopLeft);
                var p2 = FromLatLngToLocal(SelectedArea.LocationRightBottom);

                if (_core.CanWrapX)
                {
                    GetWrappedAreaCorners(SelectedArea, out p1, out p2);
                }

                long x1 = p1.X;
                long y1 = p1.Y;
                long x2 = p2.X;
                long y2 = p2.Y;

                if (SelectionUseCircle)
                {
                    drawingContext.DrawEllipse(SelectedAreaFill,
                        SelectionPen,
                        new Point(x1 + (x2 - x1) / 2, y1 + (y2 - y1) / 2),
                        (x2 - x1) / 2,
                        (y2 - y1) / 2);
                }
                else
                {
                    drawingContext.DrawRectangle(SelectedAreaFill,
                        SelectionPen,
                        new Rect(x1, y1, x2 - x1, y2 - y1));
                }
            }

            if (ShowCenter)
            {
                drawingContext.DrawLine(CenterCrossPen,
                    new Point(ActualWidth / 2 - 5, ActualHeight / 2),
                    new Point(ActualWidth / 2 + 5, ActualHeight / 2));
                drawingContext.DrawLine(CenterCrossPen,
                    new Point(ActualWidth / 2, ActualHeight / 2 - 5),
                    new Point(ActualWidth / 2, ActualHeight / 2 + 5));
            }

            if (_renderHelperLine)
            {
                var p = Mouse.GetPosition(this);

                drawingContext.DrawLine(HelperLinePen, new Point(p.X, 0), new Point(p.X, ActualHeight));
                drawingContext.DrawLine(HelperLinePen, new Point(0, p.Y), new Point(ActualWidth, p.Y));
            }

            #region -- copyright --

            if (_copyright != null)
            {
                drawingContext.DrawText(_copyright, new Point(5, ActualHeight - _copyright.Height - 5));
            }

            #endregion

            base.OnRender(drawingContext);
        }

        public Pen CenterCrossPen = new Pen(Brushes.Red, 1);
        public bool ShowCenter = true;

#if DEBUG
        readonly Pen _virtualCenterCrossPen = new Pen(Brushes.Blue, 1);
#endif

        HelperLineOptions _helperLineOption = HelperLineOptions.DontShow;

        /// <summary>
        ///     draw lines at the mouse pointer position
        /// </summary>
        [Browsable(false)]
        public HelperLineOptions HelperLineOption
        {
            get { return _helperLineOption; }
            set
            {
                _helperLineOption = value;
                _renderHelperLine = _helperLineOption == HelperLineOptions.ShowAlways;
                if (_core.IsStarted)
                {
                    InvalidateVisual();
                }
            }
        }

        public Pen HelperLinePen = new Pen(Brushes.Blue, 1);
        bool _renderHelperLine;

        protected override void OnKeyUp(KeyEventArgs e)
        {
            base.OnKeyUp(e);

            if (HelperLineOption == HelperLineOptions.ShowOnModifierKey)
            {
                _renderHelperLine = !(e.IsUp && (e.Key == Key.LeftShift || e.SystemKey == Key.LeftAlt));
                if (!_renderHelperLine)
                {
                    InvalidateVisual();
                }
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);

            if (HelperLineOption == HelperLineOptions.ShowOnModifierKey)
            {
                _renderHelperLine = e.IsDown && (e.Key == Key.LeftShift || e.SystemKey == Key.LeftAlt);
                if (_renderHelperLine)
                {
                    InvalidateVisual();
                }
            }
        }

        /// <summary>
        ///     Reverses MouseWheel zooming direction
        /// </summary>
        public static readonly DependencyProperty InvertedMouseWheelZoomingProperty = DependencyProperty.Register(
            "InvertedMouseWheelZooming",
            typeof(bool),
            typeof(GMapControl),
            new PropertyMetadata(false));

        public bool InvertedMouseWheelZooming
        {
            get { return (bool)GetValue(InvertedMouseWheelZoomingProperty); }
            set { SetValue(InvertedMouseWheelZoomingProperty, value); }
        }

        /// <summary>
        ///     Lets you zoom by MouseWheel even when pointer is in area of marker
        /// </summary>
        public static readonly DependencyProperty IgnoreMarkerOnMouseWheelProperty = DependencyProperty.Register(
            "IgnoreMarkerOnMouseWheel",
            typeof(bool),
            typeof(GMapControl),
            new PropertyMetadata(false));

        public bool IgnoreMarkerOnMouseWheel
        {
            get { return (bool)GetValue(IgnoreMarkerOnMouseWheelProperty); }
            set { SetValue(IgnoreMarkerOnMouseWheelProperty, value); }
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);

            if (MouseWheelZoomEnabled && (IsMouseDirectlyOver || IgnoreMarkerOnMouseWheel) && !_core.IsDragging)
            {
                var p = e.GetPosition(this);

                if (MapScaleTransform != null)
                {
                    p = MapScaleTransform.Inverse.Transform(p);
                }

                p = ApplyRotationInversion(p.X, p.Y);

                if (_core.MouseLastZoom.X != (int)p.X && _core.MouseLastZoom.Y != (int)p.Y)
                {
                    if (MouseWheelZoomType == MouseWheelZoomType.MousePositionAndCenter)
                    {
                        Position = FromLocalToLatLng((int)p.X, (int)p.Y);
                    }
                    else if (MouseWheelZoomType == MouseWheelZoomType.ViewCenter)
                    {
                        Position = FromLocalToLatLng((int)ActualWidth / 2, (int)ActualHeight / 2);
                    }
                    else if (MouseWheelZoomType == MouseWheelZoomType.MousePositionWithoutCenter)
                    {
                        Position = FromLocalToLatLng((int)p.X, (int)p.Y);
                    }

                    _core.MouseLastZoom.X = (int)p.X;
                    _core.MouseLastZoom.Y = (int)p.Y;
                }

                // set mouse position to map center
                if (MouseWheelZoomType != MouseWheelZoomType.MousePositionWithoutCenter)
                {
                    var ps =
                        PointToScreen(new Point(ActualWidth / 2, ActualHeight / 2));
                    Stuff.SetCursorPos((int)ps.X, (int)ps.Y);
                }

                _core.MouseWheelZooming = true;

                if (e.Delta > 0)
                {
                    if (!InvertedMouseWheelZooming)
                    {
                        Zoom = (int)Zoom + 1;
                    }
                    else
                    {
                        Zoom = (int)(Zoom + 0.99) - 1;
                    }
                }
                else
                {
                    if (InvertedMouseWheelZooming)
                    {
                        Zoom = (int)Zoom + 1;
                    }
                    else
                    {
                        Zoom = (int)(Zoom + 0.99) - 1;
                    }
                }

                _core.MouseWheelZooming = false;
            }
        }

        bool _isSelected;

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);

            if (CanDragMap && DragButton.Contains(e.ChangedButton))
            {
                var p = e.GetPosition(this);

                if (MapScaleTransform != null)
                {
                    p = MapScaleTransform.Inverse.Transform(p);
                }

                p = ApplyRotationInversion(p.X, p.Y);

                _core.MouseDown.X = (int)p.X;
                _core.MouseDown.Y = (int)p.Y;

                InvalidateVisual();
            }
            else
            {
                ClearSelectedArea();

                if (!_isSelected)
                {
                    var p = e.GetPosition(this);
                    _isSelected = true;
                    _selectionStart = FromLocalToLatLng((int)p.X, (int)p.Y);
                    _selectionStartLocal = p;
                }
            }
        }

        int _onMouseUpTimestamp;

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            base.OnMouseUp(e);

            if (_isSelected)
            {
                _isSelected = false;
            }

            if (_core.IsDragging)
            {
                if (IsDragging)
                {
                    _onMouseUpTimestamp = e.Timestamp & Int32.MaxValue;
                    IsDragging = false;
                    Debug.WriteLine("IsDragging = " + IsDragging);
                    Cursor = _cursorBefore;
                    Mouse.Capture(null);
                }

                _core.EndDrag();

                if (BoundsOfMap.HasValue && !BoundsOfMap.Value.Contains(Position))
                {
                    if (_core.LastLocationInBounds.HasValue)
                    {
                        Position = _core.LastLocationInBounds.Value;
                    }
                }
            }
            else
            {
                if (DragButton.Contains(e.ChangedButton))
                {
                    _core.MouseDown = GPoint.Empty;
                }

                if (!_selectionEnd.IsEmpty && !_selectionStart.IsEmpty)
                {
                    bool zoomtofit = false;

                    if (!SelectedArea.IsEmpty && EnableAutomaticAreaZoom && AreaZoomModifierKeys.All(x => Keyboard.Modifiers.HasFlag(x)))
                    {
                        zoomtofit = SetZoomToFitRect(SelectedArea);
                    }

                    OnSelectionChange?.Invoke(SelectedArea, zoomtofit, _selectionStart, _selectionEnd);

                    if (zoomtofit)
                    {
                        ClearSelectedArea();
                    }
                }
                else
                {
                    InvalidateVisual();
                }
            }
        }

        Cursor _cursorBefore = Cursors.Arrow;

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);

            Debug.WriteLine("OnMouseMove: " + e.GetPosition(this));

            // wpf generates to many events if mouse is over some visual
            // and OnMouseUp is fired, wtf, anyway...
            // http://greatmaps.codeplex.com/workitem/16013
            if ((e.Timestamp & Int32.MaxValue) - _onMouseUpTimestamp < 55)
            {
                Debug.WriteLine("OnMouseMove skipped: " + ((e.Timestamp & Int32.MaxValue) - _onMouseUpTimestamp) + "ms");
                return;
            }

            if (!_core.IsDragging && !_core.MouseDown.IsEmpty)
            {
                var p = e.GetPosition(this);

                if (MapScaleTransform != null)
                {
                    p = MapScaleTransform.Inverse.Transform(p);
                }

                p = ApplyRotationInversion(p.X, p.Y);

                // cursor has moved beyond drag tolerance
                if (e.LeftButton == MouseButtonState.Pressed && DragButton.Contains(MouseButton.Left) ||
                    e.RightButton == MouseButtonState.Pressed && DragButton.Contains(MouseButton.Right))
                {
                    if (Math.Abs(p.X - _core.MouseDown.X) * 2 >= SystemParameters.MinimumHorizontalDragDistance ||
                        Math.Abs(p.Y - _core.MouseDown.Y) * 2 >= SystemParameters.MinimumVerticalDragDistance)
                    {
                        _core.BeginDrag(_core.MouseDown);
                    }
                }
            }

            if (_core.IsDragging)
            {
                if (!IsDragging)
                {
                    IsDragging = true;
                    Debug.WriteLine("IsDragging = " + IsDragging);
                    _cursorBefore = Cursor;
                    Cursor = Cursors.SizeAll;
                    Mouse.Capture(this);
                }

                if (BoundsOfMap.HasValue && !BoundsOfMap.Value.Contains(Position))
                {
                    // ...
                }
                else
                {
                    var p = e.GetPosition(this);

                    if (MapScaleTransform != null)
                    {
                        p = MapScaleTransform.Inverse.Transform(p);
                    }

                    p = ApplyRotationInversion(p.X, p.Y);

                    _core.MouseCurrent.X = (int)p.X;
                    _core.MouseCurrent.Y = (int)p.Y;
                    {
                        _core.Drag(_core.MouseCurrent);
                    }

                    if (_scaleMode != ScaleModes.Integer)
                    {
                        ForceUpdateOverlays();
                    }
                    else
                    {
                        UpdateOverlaysAfterMove();
                    }
                }

                InvalidateVisual(true);
            }
            else
            {
                if (_isSelected && !_selectionStart.IsEmpty &&
                    (AllowAreaSelectionWithNonDragMouseButton && ((e.LeftButton == MouseButtonState.Pressed && !DragButton.Contains(MouseButton.Left)) || (e.RightButton == MouseButtonState.Pressed && !DragButton.Contains(MouseButton.Right))) ||
                    (EnableAutomaticAreaSelection && AreaSelectionModifierKeys.All(x => Keyboard.Modifiers.HasFlag(x))) ||
                    (EnableAutomaticAreaZoom && AreaZoomModifierKeys.All(x => Keyboard.Modifiers.HasFlag(x)))))
                {
                    var p = e.GetPosition(this);
                    _selectionEnd = FromLocalToLatLng((int)p.X, (int)p.Y);
                    {
                        var p1 = _selectionStart;
                        var p2 = _selectionEnd;

                        double x1 = Math.Min(p1.Lng, p2.Lng);
                        double y1 = Math.Max(p1.Lat, p2.Lat);
                        double x2 = Math.Max(p1.Lng, p2.Lng);
                        double y2 = Math.Min(p1.Lat, p2.Lat);

                        if (_core.CanWrapX)
                        {
                            // west is whichever end is further left in the world, and the width is
                            // what lies between on screen, so an area dragged across the
                            // anti-meridian is not taken the long way round. its east edge then
                            // reads past 180
                            long startX = LocalToWorldPixel(_selectionStartLocal).X;
                            long endX = LocalToWorldPixel(p).X;
                            long westX = Math.Min(startX, endX);

                            x1 = MapProvider.Projection.FromPixelToLatLng(
                                new GPoint(_core.WrapWorldX(westX), 0), _core.Zoom).Lng;
                            x2 = x1 + Math.Min(360, Math.Abs(endX - startX) * 360.0 / _core.WorldWidthPixels);
                        }

                        SelectedArea = new RectLatLng(y1, x1, x2 - x1, y1 - y2);
                    }
                }

                if (_renderHelperLine)
                {
                    InvalidateVisual(true);
                }
            }
        }

        public bool EnableAutomaticAreaSelection = true;
        public ModifierKeys[] AreaSelectionModifierKeys = new[] { ModifierKeys.Alt };

        public bool EnableAutomaticAreaZoom = true;
        public ModifierKeys[] AreaZoomModifierKeys = new[] { ModifierKeys.Shift };

        public bool AllowAreaSelectionWithNonDragMouseButton = false;

        protected override void OnStylusDown(StylusDownEventArgs e)
        {
            base.OnStylusDown(e);

            if (TouchEnabled && CanDragMap && !e.InAir)
            {
                var p = e.GetPosition(this);

                if (MapScaleTransform != null)
                {
                    p = MapScaleTransform.Inverse.Transform(p);
                }

                p = ApplyRotationInversion(p.X, p.Y);

                _core.MouseDown.X = (int)p.X;
                _core.MouseDown.Y = (int)p.Y;

                InvalidateVisual();
            }
        }

        protected override void OnStylusUp(StylusEventArgs e)
        {
            base.OnStylusUp(e);

            if (TouchEnabled)
            {
                if (_isSelected)
                {
                    _isSelected = false;
                }

                if (_core.IsDragging)
                {
                    if (IsDragging)
                    {
                        _onMouseUpTimestamp = e.Timestamp & Int32.MaxValue;
                        IsDragging = false;
                        Debug.WriteLine("IsDragging = " + IsDragging);
                        Cursor = _cursorBefore;
                        Mouse.Capture(null);
                    }

                    _core.EndDrag();

                    if (BoundsOfMap.HasValue && !BoundsOfMap.Value.Contains(Position))
                    {
                        if (_core.LastLocationInBounds.HasValue)
                        {
                            Position = _core.LastLocationInBounds.Value;
                        }
                    }
                }
                else
                {
                    _core.MouseDown = GPoint.Empty;
                    InvalidateVisual();
                }
            }
        }

        protected override void OnStylusMove(StylusEventArgs e)
        {
            base.OnStylusMove(e);

            if (TouchEnabled)
            {
                // wpf generates to many events if mouse is over some visual
                // and OnMouseUp is fired, wtf, anyway...
                // http://greatmaps.codeplex.com/workitem/16013
                if ((e.Timestamp & Int32.MaxValue) - _onMouseUpTimestamp < 55)
                {
                    Debug.WriteLine("OnMouseMove skipped: " + ((e.Timestamp & Int32.MaxValue) - _onMouseUpTimestamp) +
                                    "ms");
                    return;
                }

                if (!_core.IsDragging && !_core.MouseDown.IsEmpty)
                {
                    var p = e.GetPosition(this);

                    if (MapScaleTransform != null)
                    {
                        p = MapScaleTransform.Inverse.Transform(p);
                    }

                    p = ApplyRotationInversion(p.X, p.Y);

                    // cursor has moved beyond drag tolerance
                    if (Math.Abs(p.X - _core.MouseDown.X) * 2 >= SystemParameters.MinimumHorizontalDragDistance ||
                        Math.Abs(p.Y - _core.MouseDown.Y) * 2 >= SystemParameters.MinimumVerticalDragDistance)
                    {
                        _core.BeginDrag(_core.MouseDown);
                    }
                }

                if (_core.IsDragging)
                {
                    if (!IsDragging)
                    {
                        IsDragging = true;
                        Debug.WriteLine("IsDragging = " + IsDragging);
                        _cursorBefore = Cursor;
                        Cursor = Cursors.SizeAll;
                        Mouse.Capture(this);
                    }

                    if (BoundsOfMap.HasValue && !BoundsOfMap.Value.Contains(Position))
                    {
                        // ...
                    }
                    else
                    {
                        var p = e.GetPosition(this);

                        if (MapScaleTransform != null)
                        {
                            p = MapScaleTransform.Inverse.Transform(p);
                        }

                        p = ApplyRotationInversion(p.X, p.Y);

                        _core.MouseCurrent.X = (int)p.X;
                        _core.MouseCurrent.Y = (int)p.Y;
                        {
                            _core.Drag(_core.MouseCurrent);
                        }

                        UpdateOverlaysAfterMove();
                    }

                    InvalidateVisual();
                }
            }
        }

        /// <summary>
        ///     Called when the <see cref="E:System.Windows.UIElement.ManipulationDelta" /> event occurs.
        /// </summary>
        /// <param name="e">The data for the event.</param>
        protected override void OnManipulationDelta(ManipulationDeltaEventArgs e)
        {
            base.OnManipulationDelta(e);

            if (MultiTouchEnabled && !TouchEnabled)
            {
                var touchPoints = e.Manipulators.ToArray();
                var element = e.Source as FrameworkElement;

                if (element != null)
                {
                    var delta = e.DeltaManipulation;

                    if (touchPoints.Length == 1)
                    {
                        SingleTouchPanMap(new Point(delta.Translation.X, delta.Translation.Y));
                    }
                    else if (touchPoints.Length >= 2)
                    {
                        var centerOfTouchPoints = e.ManipulationOrigin;
                        ZoomX *= delta.Scale.X;
                        ZoomY *= delta.Scale.Y;
                    }

                    e.Handled = true;
                }
            }
        }

        protected override void OnManipulationStarted(ManipulationStartedEventArgs e)
        {
            base.OnManipulationStarted(e);

            if (MultiTouchEnabled && !TouchEnabled)
            {
                _core.MouseDown.X = 0;
                _core.MouseDown.Y = 0;
                _core.touchCurrent.X = 0;
                _core.touchCurrent.Y = 0;
            }
        }

        /// <summary>
        ///     Singles the touch pan map.
        /// </summary>
        /// <param name="deltaPoint">The delta point.</param>
        protected virtual void SingleTouchPanMap(Point deltaPoint)
        {
            if (MultiTouchEnabled && !TouchEnabled) // redundent check in case this is invoked outside of the manipulation events
            {
                deltaPoint = ApplyRotationInversion(deltaPoint.X, deltaPoint.Y);

                _core.touchCurrent.X += (int)deltaPoint.X;
                _core.touchCurrent.Y += (int)deltaPoint.Y;

                if (!_core.IsDragging)
                {
                    // cursor has moved beyond drag tolerance
                    if (Math.Abs(deltaPoint.X - _core.MouseDown.X) * 2 >=
                        SystemParameters.MinimumHorizontalDragDistance ||
                        Math.Abs(deltaPoint.Y - _core.MouseDown.Y) * 2 >= SystemParameters.MinimumVerticalDragDistance)
                    {
                        _core.BeginDrag(_core.MouseDown);
                    }
                }
                else if (_core.IsDragging)
                {
                    if (!IsDragging)
                    {
                        IsDragging = true;
                        Debug.WriteLine("IsDragging = " + IsDragging);
                        _cursorBefore = Cursor;
                        Cursor = Cursors.SizeAll;
                        Mouse.Capture(this);
                    }

                    if (BoundsOfMap.HasValue && !BoundsOfMap.Value.Contains(Position))
                    {
                        // ...
                    }
                    else
                    {
                        _core.Drag(_core.touchCurrent);

                        UpdateOverlaysAfterMove();
                    }

                    InvalidateVisual();
                }
            }
        }

        /// <summary>
        ///     Called when the <see cref="E:System.Windows.UIElement.ManipulationCompleted" /> event occurs.
        /// </summary>
        /// <param name="e">The data for the event.</param>
        protected override void OnManipulationCompleted(ManipulationCompletedEventArgs e)
        {
            base.OnManipulationCompleted(e);

            if (MultiTouchEnabled && !TouchEnabled)
            {
                var touchPoints = e.Manipulators.ToArray();
                if (true)
                {
                    // add bool to starting for single touch vs multi touch
                    if (_isSelected)
                    {
                        _isSelected = false;
                    }

                    if (_core.IsDragging)
                    {
                        if (IsDragging)
                        {
                            _onMouseUpTimestamp = e.Timestamp & Int32.MaxValue;
                            IsDragging = false;
                            Debug.WriteLine("IsDragging = " + IsDragging);
                            Cursor = _cursorBefore;
                            Mouse.Capture(null);
                        }

                        _core.EndDrag();

                        if (BoundsOfMap.HasValue && !BoundsOfMap.Value.Contains(Position))
                        {
                            if (_core.LastLocationInBounds.HasValue)
                            {
                                Position = _core.LastLocationInBounds.Value;
                            }
                        }
                    }
                    else
                    {
                        _core.MouseDown = GPoint.Empty;
                        InvalidateVisual();
                    }
                }
            }
        }

        int _change;
        private Dictionary<int, Point> movingPoints = new Dictionary<int, Point>();

        private double calcdist(double x1, double y1, double x2, double y2)
        {
            return Math.Sqrt(Math.Pow(x1 - x2, 2) + Math.Pow(y1 - y2, 2));
        }

        protected override void OnTouchDown(TouchEventArgs e)
        {
            base.OnTouchDown(e);

            if (MultiTouchEnabled)
            {
                var touchpoint = e.GetTouchPoint(this);
                var point = new Point();
                point.X = touchpoint.Position.X;
                point.Y = touchpoint.Position.Y;
                movingPoints[e.TouchDevice.Id] = point;

                if (movingPoints.Count == 0)
                {
                    if (MapScaleTransform != null)
                    {
                        point = MapScaleTransform.Inverse.Transform(point);
                    }

                    point = ApplyRotationInversion(point.X, point.Y);
                    _core.MouseDown.X = (int)point.X;
                    _core.MouseDown.Y = (int)point.Y;
                    InvalidateVisual();
                }
            }
        }

        protected override void OnTouchMove(TouchEventArgs e)
        {
            base.OnTouchMove(e);

            if (MultiTouchEnabled)
            {
                if (movingPoints.Count == 1)
                {
                    if (movingPoints.Keys.Contains(e.TouchDevice.Id))
                    {
                        if ((e.Timestamp & Int32.MaxValue) - _onMouseUpTimestamp < 55)
                        {
                            Debug.WriteLine("OnMouseMove skipped: " +
                                            ((e.Timestamp & Int32.MaxValue) - _onMouseUpTimestamp) + "ms");
                            return;
                        }

                        if (!_core.IsDragging)
                        {
                            var touchpoint = e.GetTouchPoint(this);
                            var p = new Point();
                            p.X = touchpoint.Position.X;
                            p.Y = touchpoint.Position.Y;

                            if (MapScaleTransform != null)
                            {
                                p = MapScaleTransform.Inverse.Transform(p);
                            }

                            p = ApplyRotationInversion(p.X, p.Y);

                            // cursor has moved beyond drag tolerance
                            if (Math.Abs(p.X - movingPoints[e.TouchDevice.Id].X) * 2 >=
                                SystemParameters.MinimumHorizontalDragDistance ||
                                Math.Abs(p.Y - movingPoints[e.TouchDevice.Id].Y) * 2 >=
                                SystemParameters.MinimumVerticalDragDistance)
                            {
                                var gp = new GPoint();
                                gp.X = (int)movingPoints[e.TouchDevice.Id].X;
                                gp.Y = (int)movingPoints[e.TouchDevice.Id].Y;
                                _core.BeginDrag(gp);
                            }
                        }

                        if (_core.IsDragging)
                        {
                            if (!IsDragging)
                            {
                                IsDragging = true;
                                Debug.WriteLine("IsDragging = " + IsDragging);
                                _cursorBefore = Cursor;
                                Cursor = Cursors.SizeAll;
                                Mouse.Capture(this);
                            }

                            if (BoundsOfMap.HasValue && !BoundsOfMap.Value.Contains(Position))
                            {
                                // ...
                            }
                            else
                            {
                                var touchpoint = e.GetTouchPoint(this);
                                var p = new Point();
                                p.X = touchpoint.Position.X;
                                p.Y = touchpoint.Position.Y;

                                if (MapScaleTransform != null)
                                {
                                    p = MapScaleTransform.Inverse.Transform(p);
                                }

                                p = ApplyRotationInversion(p.X, p.Y);

                                _core.MouseCurrent.X = (int)p.X;
                                _core.MouseCurrent.Y = (int)p.Y;
                                {
                                    _core.Drag(_core.MouseCurrent);
                                }

                                UpdateOverlaysAfterMove();
                            }

                            InvalidateVisual();
                        }
                    }
                }
                else if (movingPoints.Count == 2)
                {
                    if (movingPoints.Keys.Contains(e.TouchDevice.Id))
                    {
                        var point1 = new Point();
                        var point2 = new Point();
                        double nowdistance = 0;
                        double predistance = 0;
                        int count = 0;

                        foreach (var item in movingPoints)
                        {
                            if (count == 0)
                                point1 = item.Value;
                            else
                                point2 = item.Value;
                            count++;
                        }

                        predistance = calcdist(point1.X, point1.Y, point2.X, point2.Y);
                        var touchpoint = e.GetTouchPoint(this);
                        var npoint = new Point();
                        npoint.X = touchpoint.Position.X;
                        npoint.Y = touchpoint.Position.Y;

                        if (movingPoints[e.TouchDevice.Id] == point1)
                        {
                            nowdistance = calcdist(npoint.X, npoint.Y, point2.X, point2.Y);
                        }
                        else
                        {
                            nowdistance = calcdist(npoint.X, npoint.Y, point1.X, point1.Y);
                        }

                        //movingPoints[e.TouchDevice.Id] = npoint;
                        if (_change <= 2)
                        {
                            if (nowdistance - predistance > 10)
                            {
                                Zoom += 0.5;
                                _change++;
                            }
                            else if (nowdistance - predistance < -10)
                            {
                                Zoom -= 0.5;
                                _change++;
                            }
                        }
                    }
                }
            }
        }

        protected override void OnTouchUp(TouchEventArgs e)
        {
            base.OnTouchUp(e);

            if (MultiTouchEnabled && !TouchEnabled)
            {
                _change = 0;
                movingPoints.Remove(e.TouchDevice.Id);

                if (true) // add bool to starting for single touch vs multi touch
                {
                    if (_isSelected)
                    {
                        _isSelected = false;
                    }

                    if (_core.IsDragging)
                    {
                        if (IsDragging)
                        {
                            _onMouseUpTimestamp = e.Timestamp & Int32.MaxValue;
                            IsDragging = false;
                            Debug.WriteLine("IsDragging = " + IsDragging);
                            Cursor = _cursorBefore;
                            Mouse.Capture(null);
                        }

                        _core.EndDrag();

                        if (BoundsOfMap.HasValue && !BoundsOfMap.Value.Contains(Position))
                        {
                            if (_core.LastLocationInBounds.HasValue)
                            {
                                Position = _core.LastLocationInBounds.Value;
                            }
                        }
                    }
                    else
                    {
                        _core.MouseDown = GPoint.Empty;
                        InvalidateVisual();
                    }
                }
            }
        }

        #endregion

        #region IGControl Members

        /// <summary>
        ///     Call it to empty tile cache & reload tiles
        /// </summary>
        public void ReloadMap()
        {
            _core.ReloadMap();
        }

#if !NETFRAMEWORK
        public Task ReloadMapAsync()
        {
            return _core.ReloadMapAsync();
        }
#endif

        /// <summary>
        ///     sets position using geocoder
        /// </summary>
        /// <param name="keys"></param>
        /// <returns></returns>
        public GeoCoderStatusCode SetPositionByKeywords(string keys)
        {
            var status = GeoCoderStatusCode.UNKNOWN_ERROR;

            var gp = MapProvider as GeocodingProvider;
            if (gp == null)
            {
                gp = GMapProviders.OpenStreetMap as GeocodingProvider;
            }

            if (gp != null)
            {
                var pt = gp.GetPoint(keys, out status);
                if (status == GeoCoderStatusCode.OK && pt.HasValue)
                {
                    Position = pt.Value;
                }
            }

            return status;
        }

        /// <summary>
        ///     clears the currently selected area
        /// </summary>
        public void ClearSelectedArea()
        {
            SelectedArea = RectLatLng.Empty;
            _selectionStart = PointLatLng.Empty;
            _selectionEnd = PointLatLng.Empty;
        }

        /// <summary>
        ///     gets position using geocoder
        /// </summary>
        /// <param name="keys"></param>
        /// <returns></returns>
        public PointLatLng GetPositionByKeywords(string keys)
        {
            var status = GeoCoderStatusCode.UNKNOWN_ERROR;

            var gp = MapProvider as GeocodingProvider;
            if (gp == null)
            {
                gp = GMapProviders.OpenStreetMap as GeocodingProvider;
            }

            if (gp != null)
            {
                var pt = gp.GetPoint(keys, out status);
                if (status == GeoCoderStatusCode.OK && pt.HasValue)
                {
                    return pt.Value;
                }
            }

            return new PointLatLng();
        }

        public PointLatLng FromLocalToLatLng(int x, int y)
        {
            if (MapScaleTransform != null)
            {
                var tp = MapScaleTransform.Inverse.Transform(new Point(x, y));
                x = (int)tp.X;
                y = (int)tp.Y;
            }

            if (IsRotated)
            {
                var f = _rotationMatrixInvert.Transform(new Point(x, y));

                x = (int)f.X;
                y = (int)f.Y;
            }

            return _core.FromLocalToLatLng(x, y);
        }

        /// <summary>
        ///     local coordinates of a place. on a continuously scrolling map this is in whichever
        ///     repeat of the world is nearest the middle of the view, so an overlay follows the map
        ///     through the anti-meridian without ever being duplicated
        /// </summary>
        public GPoint FromLatLngToLocal(PointLatLng point)
        {
            if (_core.CanWrapX)
            {
                // a longitude past 180 means the same place as one inside the range, but the projection
                // would clamp it to the edge of the world instead of wrapping it round
                point = Core.WrapLongitude(point);
            }

            var ret = _core.FromLatLngToLocal(point);

            if (_core.CanWrapX)
            {
                long worldX = MapProvider.Projection.FromLatLngToPixel(point, _core.Zoom).X;
                ret.X += _core.WorldOffsetNearestView(worldX);
            }

            return ApplyMapTransforms(ret);
        }

        /// <summary>
        ///     local coordinates of a world pixel, in whichever copy of the world it names
        /// </summary>
        GPoint FromWorldPixelToLocal(GPoint world)
        {
            world.Offset(_core.RenderOffset);
            world.OffsetNegative(_core.CompensationOffset);

            return ApplyMapTransforms(world);
        }

        GPoint ApplyMapTransforms(GPoint ret)
        {
            if (MapScaleTransform != null)
            {
                var tp = MapScaleTransform.Transform(new Point(ret.X, ret.Y));
                ret.X = (int)tp.X;
                ret.Y = (int)tp.Y;
            }

            if (IsRotated)
            {
                var f = _rotationMatrix.Transform(new Point(ret.X, ret.Y));

                ret.X = (int)f.X;
                ret.Y = (int)f.Y;
            }

            return ret;
        }

        public bool ShowExportDialog()
        {
            var dlg = new Microsoft.Win32.SaveFileDialog();
            {
                dlg.CheckPathExists = true;
                dlg.CheckFileExists = false;
                dlg.AddExtension = true;
                dlg.DefaultExt = "gmdb";
                dlg.ValidateNames = true;
                dlg.Title = "GMap.NET: Export map to db, if file exsist only new data will be added";
                dlg.FileName = "DataExp";
                dlg.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                dlg.Filter = "GMap.NET DB files (*.gmdb)|*.gmdb";
                dlg.FilterIndex = 1;
                dlg.RestoreDirectory = true;

                if (dlg.ShowDialog() == true)
                {
                    bool ok = GMaps.Instance.ExportToGMDB(dlg.FileName);
                    if (ok)
                    {
                        MessageBox.Show("Complete!", "GMap.NET", MessageBoxButton.OK, MessageBoxImage.Information);
                    }
                    else
                    {
                        MessageBox.Show("  Failed!", "GMap.NET", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }

                    return ok;
                }
            }

            return false;
        }

        public bool ShowImportDialog()
        {
            var dlg = new Microsoft.Win32.OpenFileDialog();
            {
                dlg.CheckPathExists = true;
                dlg.CheckFileExists = false;
                dlg.AddExtension = true;
                dlg.DefaultExt = "gmdb";
                dlg.ValidateNames = true;
                dlg.Title = "GMap.NET: Import to db, only new data will be added";
                dlg.FileName = "DataImport";
                dlg.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                dlg.Filter = "GMap.NET DB files (*.gmdb)|*.gmdb";
                dlg.FilterIndex = 1;
                dlg.RestoreDirectory = true;

                if (dlg.ShowDialog() == true)
                {
                    Cursor = Cursors.Wait;

                    bool ok = GMaps.Instance.ImportFromGMDB(dlg.FileName);
                    if (ok)
                    {
                        MessageBox.Show("Complete!", "GMap.NET", MessageBoxButton.OK, MessageBoxImage.Information);
                        ReloadMap();
                    }
                    else
                    {
                        MessageBox.Show("  Failed!", "GMap.NET", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }

                    Cursor = Cursors.Arrow;

                    return ok;
                }
            }

            return false;
        }

        public static readonly DependencyProperty PositionProperty = DependencyProperty.Register(
            "Position",
            typeof(PointLatLng),
            typeof(GMapControl),
            new FrameworkPropertyMetadata(default(PointLatLng),
                FrameworkPropertyMetadataOptions.BindsTwoWayByDefault,
                PositionChangedCallBack));

        /// <summary>
        ///     Current coordinates of the map center
        /// </summary>
        [Browsable(false)]
        public PointLatLng Position
        {
            get { return (PointLatLng)GetValue(PositionProperty); }
            set { SetValue(PositionProperty, value); }
        }

        private static void PositionChangedCallBack(DependencyObject source,
            DependencyPropertyChangedEventArgs e)
        {
            ((GMapControl)source).PositionChanged(e);
        }

        private void PositionChanged(DependencyPropertyChangedEventArgs e)
        {
            _core.Position = Position;
            if (_core.IsStarted)
            {
                ForceUpdateOverlays();
            }
        }

        [Browsable(false)]
        public GPoint PositionPixel
        {
            get { return _core.PositionPixel; }
        }

        [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
        [Browsable(false)]
        public string CacheLocation
        {
            get { return CacheLocator.Location; }
            set { CacheLocator.Location = value; }
        }

        [Browsable(false)] public bool IsDragging { get; private set; }

        [Browsable(false)]
        public RectLatLng ViewArea
        {
            get
            {
                if (!IsRotated)
                {
                    return _core.ViewArea;
                }
                else if (_core.Provider.Projection != null)
                {
                    var p = FromLocalToLatLng(0, 0);
                    var p2 = FromLocalToLatLng((int)Width, (int)Height);

                    return RectLatLng.FromLTRB(p.Lng, p.Lat, p2.Lng, p2.Lat);
                }

                return RectLatLng.Empty;
            }
        }

        [Category("GMap.NET")]
        public bool CanDragMap
        {
            get { return _core.CanDragMap; }
            set { _core.CanDragMap = value; }
        }

        public RenderMode RenderMode
        {
            get { return RenderMode.WPF; }
        }

        #endregion

        #region IGControl event Members

        public event PositionChanged OnPositionChanged
        {
            add { _core.OnCurrentPositionChanged += value; }
            remove { _core.OnCurrentPositionChanged -= value; }
        }

        public event TileLoadComplete OnTileLoadComplete
        {
            add { _core.OnTileLoadComplete += value; }
            remove { _core.OnTileLoadComplete -= value; }
        }

        public event TileLoadStart OnTileLoadStart
        {
            add { _core.OnTileLoadStart += value; }
            remove { _core.OnTileLoadStart -= value; }
        }

        public event MapDrag OnMapDrag
        {
            add { _core.OnMapDrag += value; }
            remove { _core.OnMapDrag -= value; }
        }

        public event MapZoomChanged OnMapZoomChanged
        {
            add { _core.OnMapZoomChanged += value; }
            remove { _core.OnMapZoomChanged -= value; }
        }

        /// <summary>
        ///     occures on map type changed
        /// </summary>
        public event MapTypeChanged OnMapTypeChanged
        {
            add { _core.OnMapTypeChanged += value; }
            remove { _core.OnMapTypeChanged -= value; }
        }

        /// <summary>
        ///     occurs on empty tile displayed
        /// </summary>
        public event EmptyTileError OnEmptyTileError
        {
            add { _core.OnEmptyTileError += value; }
            remove { _core.OnEmptyTileError -= value; }
        }

        #endregion

        #region IDisposable Members

        public virtual void Dispose()
        {
            if (_core.IsStarted)
            {
                _core.OnMapZoomChanged -= ForceUpdateOverlays;
                _core.OnCurrentPositionChanged -= CoreOnCurrentPositionChanged;
                Loaded -= GMapControl_Loaded;
                Dispatcher.ShutdownStarted -= Dispatcher_ShutdownStarted;
                SizeChanged -= GMapControl_SizeChanged;
                if (_loadedApp != null)
                {
                    _loadedApp.SessionEnding -= Current_SessionEnding;
                }

                _core.OnMapClose();
            }
        }

        #endregion
    }

    public enum HelperLineOptions
    {
        DontShow = 0,
        ShowAlways = 1,
        ShowOnModifierKey = 2
    }

    public enum ScaleModes
    {
        /// <summary>
        ///     no scaling
        /// </summary>
        Integer,

        /// <summary>
        ///     scales to fractional level using a stretched tiles, any issues -> http://greatmaps.codeplex.com/workitem/16046
        /// </summary>
        ScaleUp,

        /// <summary>
        ///     scales to fractional level using a narrowed tiles, any issues -> http://greatmaps.codeplex.com/workitem/16046
        /// </summary>
        ScaleDown,

        /// <summary>
        ///     scales to fractional level using a combination both stretched and narrowed tiles, any issues ->
        ///     http://greatmaps.codeplex.com/workitem/16046
        /// </summary>
        Dynamic
    }

    /// <summary>
    ///     Enum ZoomMode
    /// </summary>
    public enum ZoomMode
    {
        /// <summary>
        ///     Only update X coordinates
        /// </summary>
        X,

        /// <summary>
        ///     Only update Y coordinates
        /// </summary>
        Y,

        /// <summary>
        ///     Updates both the X and Y coordinates
        /// </summary>
        XY
    }

    public delegate void SelectionChange(RectLatLng selection, bool zoomToFit, PointLatLng selectionStart, PointLatLng selectionEnd);
}
