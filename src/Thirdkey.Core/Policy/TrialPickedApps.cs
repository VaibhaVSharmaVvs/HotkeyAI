namespace Thirdkey.Core.Policy;

/// <summary>
/// The saved list of picked apps, plus any that one test run may start before they are on it.
/// </summary>
/// <remarks>
/// Part of the exception in safety control 4. Saving is still the only thing that adds an app to the
/// list, so an app picked for a draft that is never saved leaves nothing behind.
/// </remarks>
public sealed class TrialPickedApps(IPickedApps saved, IEnumerable<PickedApp>? trial = null) : IPickedApps
{
    private volatile PickedAppList trial = new(trial ?? []);

    /// <summary>The saved app with this name, or one on trial, or null.</summary>
    public PickedApp? Find(string? name) => saved.Find(name) ?? trial.Find(name);

    /// <summary>Let these apps be found until the result is disposed.</summary>
    public IDisposable Allow(IEnumerable<PickedApp> apps)
    {
        trial = new PickedAppList(apps);
        return new Allowance(this);
    }

    private sealed class Allowance(TrialPickedApps owner) : IDisposable
    {
        public void Dispose() => owner.trial = PickedAppList.Empty;
    }
}
