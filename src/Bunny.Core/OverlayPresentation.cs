namespace Bunny.Core;

public enum OverlayMode
{
    Hidden,
    Transient,
    Persistent
}

public sealed class OverlayPresentation
{
    public OverlayMode Mode { get; private set; }
    public bool IsVisible => Mode != OverlayMode.Hidden;
    public bool NeedsOverlayShortcuts(bool settingsActive) => IsVisible && !settingsActive;

    public void ShowPersistent() => Mode = OverlayMode.Persistent;

    public void Begin(OverlayMode requested)
    {
        if (requested is not (OverlayMode.Transient or OverlayMode.Persistent))
            throw new ArgumentException("A session must request visible presentation.", nameof(requested));
        if (Mode != OverlayMode.Persistent)
            Mode = requested;
    }

    public void Complete()
    {
        if (Mode == OverlayMode.Transient)
            Mode = OverlayMode.Hidden;
    }

    public void Hide() => Mode = OverlayMode.Hidden;
}
