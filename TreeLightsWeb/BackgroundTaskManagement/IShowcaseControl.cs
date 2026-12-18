namespace TreeLightsWeb.BackgroundTaskManagement;

/// <summary>Interface for controlling the showcase playback (skip next/previous).</summary>
public interface IShowcaseControl
{
    /// <summary>Skips to the next animation in the Showcase, if the Showcase is running.</summary>
    void RequestShowcaseSkip();

    /// <summary>Goes to the previous animation in the Showcase (reverse of next), if the Showcase is running.</summary>
    void RequestPrevious();
}