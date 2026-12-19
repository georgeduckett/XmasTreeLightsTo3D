using TreeLightsWeb.BackgroundTaskManagement.Effects;
using TreeLightsWeb.Settings;

namespace TreeLightsWeb.BackgroundTaskManagement
{
    /// <summary>
    /// Singleton coordinator for the Showcase's shuffled order and currently running <see cref="ShowcaseEffect"/>.
    /// Needed because <see cref="TreePatterns"/> is registered as transient.
    /// </summary>
    public sealed class ShowcaseControl
    {
        private readonly TreeSettingsService _settings;
        private readonly ShowcaseOrder _order = new();
        private readonly object _lock = new();
        private ShowcaseEffect? _active;

        public ShowcaseControl(TreeSettingsService settings)
        {
            _settings = settings;
            RebuildOrder();
            _settings.SettingsChanged += RebuildOrder;
        }

        public ShowcaseOrder Order => _order;

        public void Attach(ShowcaseEffect effect)
        {
            lock (_lock) _active = effect;
        }

        public void Detach(ShowcaseEffect effect)
        {
            lock (_lock)
            {
                if (_active == effect) _active = null;
            }
        }

        public async Task<bool> TryStepAsync(bool forward)
        {
            ShowcaseEffect? active;
            lock (_lock) active = _active;
            if (active == null) return false;
            var done = active.RequestStep(forward);
            await Task.WhenAny(done, Task.Delay(TimeSpan.FromSeconds(1)));
            return true;
        }

        public bool SetPaused(bool paused)
        {
            ShowcaseEffect? active;
            lock (_lock) active = _active;
            if (active == null) return false;
            active.SetPaused(paused);
            return true;
        }

        public void RebuildOrder()
        {
            var excluded = _settings.ShowcaseExcluded;
            var included = TreePatterns.ShowcaseEffects.Select(e => e.Name).Where(name => !excluded.Contains(name)).ToList();
            _order.Rebuild(included.Count > 0 ? included : TreePatterns.ShowcaseEffects.Select(e => e.Name).ToList());
        }
    }
}
