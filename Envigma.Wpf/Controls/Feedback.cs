using System.Windows;
using System.Windows.Media.Animation;

namespace Envigma.Wpf.Controls;

/// <summary>
/// A button's short answer after a click ("Cleared", a check after Copy). The button holds both states in
/// one cell, so its size never changes: the idle content goes at once, the answer fades in quickly, stays,
/// then fades back. A quiet change with no movement; clicking again restarts it.
/// </summary>
internal static class Feedback
{
    public static void Play(UIElement idle, UIElement answer, double holdSeconds = 1.9)
    {
        idle.BeginAnimation(UIElement.OpacityProperty, Steps((0, 0), (holdSeconds, 0), (holdSeconds + 0.4, 1)));
        answer.BeginAnimation(UIElement.OpacityProperty, Steps((0, 0), (0.15, 1), (holdSeconds, 1), (holdSeconds + 0.3, 0)));
    }

    /// <summary>An opacity timeline: jumps to the first value, then moves in straight lines to the others.</summary>
    private static DoubleAnimationUsingKeyFrames Steps(params (double Seconds, double Opacity)[] steps)
    {
        var animation = new DoubleAnimationUsingKeyFrames();
        animation.KeyFrames.Add(new DiscreteDoubleKeyFrame(steps[0].Opacity, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(steps[0].Seconds))));
        foreach (var (seconds, opacity) in steps.Skip(1))
            animation.KeyFrames.Add(new LinearDoubleKeyFrame(opacity, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(seconds))));
        return animation;
    }
}
