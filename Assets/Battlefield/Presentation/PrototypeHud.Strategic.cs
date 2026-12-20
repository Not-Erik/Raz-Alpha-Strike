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
            var covered = new System.Collections.Generic.List<UnityEngine.GameObject>();
            foreach (UnityEngine.Transform child in canvasRect)
            {
                if (!child.gameObject.activeSelf) continue;
                covered.Add(child.gameObject);
                child.gameObject.SetActive(false);
            }
            strategicMap = new StrategicMapView(canvasRect, () =>
            {
                strategicMap = null;
                foreach (var child in covered)
                    if (child != null) child.SetActive(true);
                SetDrawer(Drawer.Menu);
            });
        }

        internal void TickStrategicMap(bool input) => strategicMap?.Tick(input);
    }
}
