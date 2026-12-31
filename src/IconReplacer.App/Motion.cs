using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Media.Animation;
using Windows.UI.ViewManagement;

namespace IconReplacer.App;

/// <summary>Each element moves on its own. Starting an animation again takes over from the running one.</summary>
internal static class Motion
{
    private static readonly UISettings Settings = new();

    public static bool Enabled => Settings.AnimationsEnabled;

    /// <summary>Brings a new element in from a short distance, or only fades it when Windows asks for less motion.</summary>
    public static void Enter(UIElement element, float fromY = 8, int delay = 0, float scale = 1)
    {
        ElementCompositionPreview.SetIsTranslationEnabled(element, true);
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        var ease = compositor.CreateCubicBezierEasingFunction(new Vector2(0.2f, 0.8f), new Vector2(0.2f, 1));
        var time = TimeSpan.FromMilliseconds(Enabled ? 190 : 80);
        var wait = TimeSpan.FromMilliseconds(Enabled ? delay : 0);

        var fade = compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0, 0);
        fade.InsertKeyFrame(1, 1, ease);
        fade.Duration = time;
        fade.DelayTime = wait;
        fade.DelayBehavior = Microsoft.UI.Composition.AnimationDelayBehavior.SetInitialValueBeforeDelay;
        visual.StartAnimation("Opacity", fade);
        if (!Enabled)
        {
            return;
        }

        var slide = compositor.CreateVector3KeyFrameAnimation();
        slide.InsertKeyFrame(0, new Vector3(0, fromY, 0));
        slide.InsertKeyFrame(1, Vector3.Zero, ease);
        slide.Duration = time;
        slide.DelayTime = wait;
        slide.DelayBehavior = Microsoft.UI.Composition.AnimationDelayBehavior.SetInitialValueBeforeDelay;
        visual.StartAnimation("Translation", slide);
        if (scale == 1)
        {
            return;
        }

        visual.CenterPoint = new Vector3(element.ActualSize / 2, 0);
        var grow = compositor.CreateVector3KeyFrameAnimation();
        grow.InsertKeyFrame(0, new Vector3(scale, scale, 1));
        grow.InsertKeyFrame(1, Vector3.One, ease);
        grow.Duration = time;
        visual.StartAnimation("Scale", grow);
    }

    public static void Travel(UIElement element, double x, double y, bool outbound = false)
    {
        if (!Enabled || Math.Abs(x) + Math.Abs(y) < 0.5)
        {
            return;
        }

        ElementCompositionPreview.SetIsTranslationEnabled(element, true);
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        var ease = compositor.CreateCubicBezierEasingFunction(new Vector2(0.2f, 0.8f), new Vector2(0.2f, 1));
        var offset = new Vector3((float)x, (float)y, 0);
        var slide = compositor.CreateVector3KeyFrameAnimation();
        if (outbound)
        {
            slide.InsertKeyFrame(0, Vector3.Zero);
        }
        else
        {
            slide.SetVector3Parameter("offset", offset);
            slide.InsertExpressionKeyFrame(0, "this.StartingValue + offset");
        }
        slide.InsertKeyFrame(1, outbound ? offset : Vector3.Zero, ease);
        slide.Duration = TimeSpan.FromMilliseconds(outbound ? 260 : 240);
        visual.StartAnimation("Translation", slide);
        if (outbound)
        {
            var fade = compositor.CreateScalarKeyFrameAnimation();
            fade.InsertKeyFrame(0, 1);
            fade.InsertKeyFrame(1, 0.4f, ease);
            fade.Duration = slide.Duration;
            visual.StartAnimation("Opacity", fade);

            var shrink = compositor.CreateVector3KeyFrameAnimation();
            shrink.InsertKeyFrame(1, new Vector3(0.375f, 0.375f, 1), ease);
            shrink.Duration = slide.Duration;
            visual.StartAnimation("Scale", shrink);
        }
    }

    public static Task LeaveAsync(UIElement element)
    {
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var fade = visual.Compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(1, 0);
        fade.Duration = TimeSpan.FromMilliseconds(Enabled ? 150 : 80);
        visual.StartAnimation("Opacity", fade);
        if (Enabled)
        {
            visual.CenterPoint = new Vector3(element.ActualSize / 2, 0);
            var scale = visual.Compositor.CreateVector3KeyFrameAnimation();
            scale.InsertKeyFrame(1, new Vector3(0.85f, 0.85f, 1));
            scale.Duration = fade.Duration;
            visual.StartAnimation("Scale", scale);
        }

        return Task.Delay(fade.Duration);
    }

    public static void FadeOut(UIElement element)
    {
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var fade = visual.Compositor.CreateScalarKeyFrameAnimation();
        fade.InsertKeyFrame(0, 1);
        fade.InsertKeyFrame(1, 0);
        fade.Duration = TimeSpan.FromMilliseconds(Enabled ? 130 : 80);
        visual.StartAnimation("Opacity", fade);
    }

    /// <summary>Carries the chosen icon from its cell to the folder in the header.</summary>
    public static void Fly(UIElement from, UIElement to)
    {
        if (!Enabled)
        {
            return;
        }

        var animation = ConnectedAnimationService.GetForCurrentView().PrepareToAnimate("icon", from);
        animation.Configuration = new DirectConnectedAnimationConfiguration();
        animation.TryStart(to);
    }
}
