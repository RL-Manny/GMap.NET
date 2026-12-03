using GMap.NET;
using GMap.NET.Internals;
using GMap.NET.MapProviders;
using GMap.NET.Projections;

namespace UnitTest.GMap.NET.Core
{
    /// <summary>
    /// The arithmetic behind a map that scrolls east and west without end. At zoom 2 the Mercator world
    /// is 1024 pixels square, 4 tiles of 256 across, which most of these tests use.
    /// </summary>
    [TestClass]
    public class UnitTestContinuousScroll
    {
        private const double Tolerance = 1e-6;

        [TestMethod]
        [DataRow(0.0, 0.0)]
        [DataRow(180.0, 180.0)]
        [DataRow(-180.0, -180.0)]
        [DataRow(181.0, -179.0)]
        [DataRow(-181.0, 179.0)]
        [DataRow(370.0, 10.0)]
        [DataRow(-730.0, -10.0)]
        public void WrapLongitude_BringsLongitudeIntoRange(double lng, double expected)
        {
            Assert.AreEqual(expected, global::GMap.NET.Internals.Core.WrapLongitude(lng), Tolerance);
        }

        [TestMethod]
        public void WrapLongitude_KeepsLatitude()
        {
            var wrapped = global::GMap.NET.Internals.Core.WrapLongitude(new PointLatLng(51.5, 190));

            Assert.AreEqual(51.5, wrapped.Lat, Tolerance);
            Assert.AreEqual(-170, wrapped.Lng, Tolerance);
        }

        [TestMethod]
        [DataRow(0L, 0L)]
        [DataRow(1023L, 1023L)]
        [DataRow(1024L, 0L)]
        [DataRow(2050L, 2L)]
        [DataRow(-1L, 1023L)]
        [DataRow(-2048L, 0L)]
        public void FoldX_BringsXIntoOneWorld(long x, long expected)
        {
            Assert.AreEqual(expected, global::GMap.NET.Internals.Core.FoldX(x, 1024));
        }

        [TestMethod]
        [DataRow(-1L, 3L)]
        [DataRow(0L, 0L)]
        [DataRow(3L, 3L)]
        [DataRow(4L, 0L)]
        [DataRow(9L, 1L)]
        [DataRow(-6L, 2L)]
        public void FoldTileX_FetchesTheRealTileForARepeat(long column, long expected)
        {
            // columns 0 to 3 are the world's own at zoom 2
            Assert.AreEqual(expected, global::GMap.NET.Internals.Core.FoldTileX(column, 0, 3));
        }

        [TestMethod]
        [DataRow(10L, 1000L, 1024L)]
        [DataRow(1000L, 10L, -1024L)]
        [DataRow(500L, 520L, 0L)]
        [DataRow(100L, 5000L, 5120L)]
        public void ShiftToNearestWorld_MovesByWholeWorldsTowardTheCentre(long worldX, long centerX, long expected)
        {
            Assert.AreEqual(expected, global::GMap.NET.Internals.Core.ShiftToNearestWorld(worldX, centerX, 1024));
        }

        [TestMethod]
        public void ZoomToFillView_FindsTheZoomWhereTheWorldIsAsWideAsTheView()
        {
            var world = new GSize(256, 256);

            Assert.AreEqual(2, global::GMap.NET.Internals.Core.ZoomToFillView(1024, 600, world, false), Tolerance);
            Assert.AreEqual(Math.Log(1470 / 256.0, 2), global::GMap.NET.Internals.Core.ZoomToFillView(1470, 800, world, false), Tolerance);
        }

        [TestMethod]
        public void ZoomToFillView_UsesTheHeightWhenAskedAndItNeedsTheCloserZoom()
        {
            var world = new GSize(256, 256);

            // a tall narrow view: 400 wide needs about 0.64, 2048 high needs 3
            Assert.AreEqual(Math.Log(400 / 256.0, 2), global::GMap.NET.Internals.Core.ZoomToFillView(400, 2048, world, false), Tolerance);
            Assert.AreEqual(3, global::GMap.NET.Internals.Core.ZoomToFillView(400, 2048, world, true), Tolerance);
        }

        [TestMethod]
        [DataRow(500.0, 200.0, 500.0)]
        [DataRow(100.0, 200.0, 200.0)]
        [DataRow(1000.0, 200.0, 824.0)]
        [DataRow(100.0, 600.0, 512.0)]
        public void ClampCenterToWorld_KeepsTheViewInsideTheWorld(double center, double halfView, double expected)
        {
            Assert.AreEqual(expected, global::GMap.NET.Internals.Core.ClampCenterToWorld(center, halfView, 1024), Tolerance);
        }

        [TestMethod]
        public void TryGetWrappedLngSpan_TakesTheShortWayAcrossTheAntiMeridian()
        {
            bool crosses = global::GMap.NET.Internals.Core.TryGetWrappedLngSpan(new List<double> { 170, -170, 175 }, out double left, out double right);

            Assert.IsTrue(crosses);
            Assert.AreEqual(170, left, Tolerance);
            Assert.AreEqual(190, right, Tolerance);
        }

        [TestMethod]
        public void TryGetWrappedLngSpan_LeavesASpanThatDoesNotCrossAlone()
        {
            Assert.IsFalse(global::GMap.NET.Internals.Core.TryGetWrappedLngSpan(new List<double> { -10, 10, 0 }, out _, out _));
        }

        [TestMethod]
        public void TryGetWrappedLngSpan_DropsTheWidestGapWhereverItIs()
        {
            // the gaps are 170, 170 and 20 (across the anti-meridian), so the span is 0 round to 190
            bool crosses = global::GMap.NET.Internals.Core.TryGetWrappedLngSpan(new List<double> { -170, 0, 170 }, out double left, out double right);

            Assert.IsTrue(crosses);
            Assert.AreEqual(0, left, Tolerance);
            Assert.AreEqual(190, right, Tolerance);
        }

        [TestMethod]
        public void GetAreaTileList_TakesTilesFromBothSidesOfTheAntiMeridian()
        {
            // 170 east round to 170 west, with the east edge reading past 180
            var area = RectLatLng.FromLTRB(170, 10, 190, -10);

            var columns = MercatorProjection.Instance.GetAreaTileList(area, 2, 0).Select(x => x.X).Distinct().OrderBy(x => x).ToList();

            CollectionAssert.AreEqual(new long[] { 0, 3 }, columns);
        }

        [TestMethod]
        public void GetAreaTileList_IsUnchangedForAnAreaInsideTheWorld()
        {
            var area = RectLatLng.FromLTRB(-100, 10, -10, -10);

            var columns = MercatorProjection.Instance.GetAreaTileList(area, 2, 0).Select(x => x.X).Distinct().OrderBy(x => x).ToList();

            CollectionAssert.AreEqual(new long[] { 0, 1 }, columns);
        }

        [TestMethod]
        public void DrawTile_SameTileInTwoRepeatsIsDrawnTwice()
        {
            var tile = new GPoint(1, 1);
            var inWorld = new DrawTile { PosXY = tile, PosPixel = new GPoint(256, 256) };
            var inRepeat = new DrawTile { PosXY = tile, PosPixel = new GPoint(256 + 1024, 256) };

            Assert.IsFalse(inWorld.Equals(inRepeat));
        }

        [TestMethod]
        public void FromLocalToLatLng_ReadsTheSameLongitudeInEveryRepeat()
        {
            var core = CreateCore();
            core.RenderOffset = new GPoint(0, 0);
            var inWorld = core.FromLocalToLatLng(100, 300);

            // the view moved a whole world west, so local 100 is on the copy east of the real one
            core.RenderOffset = new GPoint(-1024, 0);
            var inRepeat = core.FromLocalToLatLng(100, 300);

            Assert.AreEqual(inWorld.Lng, inRepeat.Lng, Tolerance);
            Assert.IsTrue(inRepeat.Lng >= -180 && inRepeat.Lng <= 180);
        }

        [TestMethod]
        public void WrapsLongitude_OnlyForProjectionsCoveringTheWholeGlobe()
        {
            Assert.IsTrue(MercatorProjection.Instance.WrapsLongitude);
            Assert.IsTrue(PlateCarreeProjection.Instance.WrapsLongitude);

            // regional maps stop at their own edges
            Assert.IsFalse(SwissTopoProjection.Instance.WrapsLongitude);
            Assert.IsFalse(MapyCZProjection.Instance.WrapsLongitude);
        }

        [TestMethod]
        public void CanWrapX_AlwaysForAWholeGlobeMap()
        {
            Assert.IsTrue(CreateCore().CanWrapX);
        }

        [TestMethod]
        public void UpdateCenterTileXYLocation_FoldsTheViewBackWithoutMovingIt()
        {
            var core = CreateCore();
            core.RenderOffset = new GPoint(-5000, 0);
            var before = core.FromLocalToLatLng(400, 300);

            core.UpdateCenterTileXYLocation();

            var after = core.FromLocalToLatLng(400, 300);
            Assert.AreEqual(before.Lng, after.Lng, Tolerance);
            Assert.AreEqual(before.Lat, after.Lat, Tolerance);

            // the middle of the view is now in the real world, 0 to 1024
            long centerX = 400 - core.RenderOffset.X;
            Assert.IsTrue(centerX >= 0 && centerX < 1024, centerX.ToString());
        }

        [TestMethod]
        public void UpdateCenterTileXYLocation_StopsAtTheNorthEdgeAllowingForScale()
        {
            var core = CreateCore();

            // a zoom of 2.585 draws zoom 2 scaled 1.5 times, so the 600 high view covers 400 world pixels
            core.ScaleY = 1 / 1.5;

            // dragged a long way south, which would show 500 pixels of nothing above the world
            core.RenderOffset = new GPoint(0, 500);

            core.UpdateCenterTileXYLocation();

            // top of the view is the middle less half of 400, and sits on the top of the world
            double topOfView = 300 - core.RenderOffset.Y - 300 * core.ScaleY;
            Assert.AreEqual(0, topOfView, 0.5);
        }

        [TestMethod]
        public void UpdateCenterTileXYLocation_LeavesTheViewAloneWhenItIsInsideTheWorld()
        {
            var core = CreateCore();
            core.RenderOffset = new GPoint(0, -200);

            core.UpdateCenterTileXYLocation();

            Assert.AreEqual(-200, core.RenderOffset.Y);
        }

        [TestMethod]
        public void ViewArea_ReadsPast180WhenTheViewCrossesTheAntiMeridian()
        {
            var core = CreateCore();

            // left of the view is world x 700, and the view is 800 wide, so it runs to 1500
            core.RenderOffset = new GPoint(-700, -200);

            var area = core.ViewArea;

            Assert.AreEqual(700 / 1024.0 * 360 - 180, area.Left, Tolerance);
            Assert.AreEqual(800 / 1024.0 * 360, area.WidthLng, Tolerance);
            Assert.IsTrue(area.Right > 180);
        }

        [TestMethod]
        public void ViewArea_IsTheWholeWorldAtTheFloor()
        {
            var core = CreateCore(width: 1024);
            core.RenderOffset = new GPoint(-512, -200);

            var area = core.ViewArea;

            Assert.AreEqual(0, area.Left, Tolerance);
            Assert.AreEqual(360, area.WidthLng, Tolerance);
        }

        private static global::GMap.NET.Internals.Core CreateCore(int width = 800, int height = 600)
        {
            var core = new global::GMap.NET.Internals.Core
            {
                Provider = EmptyProvider.Instance
            };

            core.Zoom = 2;
            core.OnMapSizeChanged(width, height);

            return core;
        }
    }
}
