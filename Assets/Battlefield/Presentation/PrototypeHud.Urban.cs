using System;

namespace AlphaStrike.Battlefield
{
    internal sealed partial class PrototypeHud
    {
        private Action showUrban, showUrbanFire;

        internal void ConfigureUrban(Action scenario, Action fireScenario)
        {
            showUrban = scenario;
            showUrbanFire = fireScenario;
        }
    }
}
