namespace AlphaStrike.Battlefield
{
    internal sealed partial class PrototypeHud
    {
        private StrategicMapView strategicMap;
        internal bool HasOpenStrategicMap => strategicMap?.IsOpen == true;

        private void OpenStrategicMap()
        {
            if (HasOpenStrategicMap) return;
            SetDrawer(Drawer.None);
            ShowHint(null);
            strategicMap = new StrategicMapView(canvasRect, () =>
            {
                strategicMap = null;
                SetDrawer(Drawer.Menu);
            });
        }

        internal void TickStrategicMap(bool input) => strategicMap?.Tick(input);
    }
}
