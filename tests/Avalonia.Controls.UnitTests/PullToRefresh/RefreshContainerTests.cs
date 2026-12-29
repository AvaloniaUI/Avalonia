using System;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Rendering.Composition;
using Avalonia.Styling;
using Avalonia.UnitTests;
using Xunit;

namespace Avalonia.Controls.UnitTests.PullToRefresh;

public class RefreshContainerTests : ScopedTestBase
{
    [Fact]
    public void RequestRefresh_Moves_Content_On_First_Show()
    {
        using var services = CreateServices();
        var content = new Border { Height = 1000 };
        var target = CreateTarget(content);
        target.RefreshRequested += (_, e) => e.GetDeferral();

        services.TopLevel.Content = target;
        services.RunJobs();
        target.RequestRefresh();
        services.RunJobs();

        Assert.Equal(RefreshContainer.DefaultPullDimensionSize, GetOffsetY(content));
        Assert.Equal(RefreshContainer.DefaultPullDimensionSize, GetOffsetY(target.Visualizer!));
    }

    [Fact]
    public void RequestRefresh_Moves_Content_After_Container_Is_Reattached()
    {
        using var services = CreateServices();
        var content = new Border { Height = 1000 };
        var target = CreateTarget(content);
        target.RefreshRequested += (_, e) => e.GetDeferral();

        services.TopLevel.Content = target;
        services.RunJobs();
        Reattach(services, target);
        target.RequestRefresh();
        services.RunJobs();

        Assert.Equal(RefreshContainer.DefaultPullDimensionSize, GetOffsetY(content));
        Assert.Equal(RefreshContainer.DefaultPullDimensionSize, GetOffsetY(target.Visualizer!));
    }

    [Fact]
    public void RequestRefresh_Moves_Content_When_Called_As_Container_Is_Reattached()
    {
        using var services = CreateServices();
        var content = new Border { Height = 1000 };
        var target = CreateTarget(content);
        target.RefreshRequested += (_, e) => e.GetDeferral();

        services.TopLevel.Content = target;
        services.RunJobs();
        services.TopLevel.Content = null;
        services.RunJobs();
        services.TopLevel.Content = target;
        target.RequestRefresh();
        services.RunJobs();

        Assert.Equal(RefreshContainer.DefaultPullDimensionSize, GetOffsetY(content));
        Assert.Equal(RefreshContainer.DefaultPullDimensionSize, GetOffsetY(target.Visualizer!));
    }

    [Fact]
    public void Refresh_In_Progress_Moves_Content_After_Container_Is_Reattached()
    {
        using var services = CreateServices();
        var content = new Border { Height = 1000 };
        var target = CreateTarget(content);
        RefreshCompletionDeferral? deferral = null;
        target.RefreshRequested += (_, e) => deferral = e.GetDeferral();

        services.TopLevel.Content = target;
        services.RunJobs();
        target.RequestRefresh();
        services.RunJobs();
        Reattach(services, target);

        Assert.Equal(RefreshContainer.DefaultPullDimensionSize, GetOffsetY(content));
        Assert.Equal(RefreshContainer.DefaultPullDimensionSize, GetOffsetY(target.Visualizer!));

        deferral!.Complete();
        services.RunJobs();

        Assert.Equal(0, GetOffsetY(content));
        Assert.Equal(0, GetOffsetY(target.Visualizer!));
    }

    [Fact]
    public void Refresh_Completed_While_Container_Is_Detached_Moves_Content_On_Next_Refresh()
    {
        using var services = CreateServices();
        var content = new Border { Height = 1000 };
        var target = CreateTarget(content);
        RefreshCompletionDeferral? deferral = null;
        target.RefreshRequested += (_, e) => deferral = e.GetDeferral();

        services.TopLevel.Content = target;
        services.RunJobs();
        target.RequestRefresh();
        services.RunJobs();
        services.TopLevel.Content = null;
        services.RunJobs();
        deferral!.Complete();
        services.RunJobs();
        services.TopLevel.Content = target;
        services.RunJobs();

        Assert.Equal(0, GetOffsetY(content));
        Assert.Equal(0, GetOffsetY(target.Visualizer!));

        target.RequestRefresh();
        services.RunJobs();

        Assert.Equal(RefreshContainer.DefaultPullDimensionSize, GetOffsetY(content));
        Assert.Equal(RefreshContainer.DefaultPullDimensionSize, GetOffsetY(target.Visualizer!));
    }

    [Fact]
    public void Reattached_Idle_Container_Keeps_Scrolled_Content_In_Place()
    {
        using var services = CreateServices();
        var content = new Border { Height = 1000 };
        var target = CreateTarget(content);
        target.Visualizer = new RefreshVisualizer { Width = 60, Height = 100 };
        var scrollViewer = (ScrollViewer)target.Content!;

        services.TopLevel.Content = target;
        services.RunJobs();
        scrollViewer.Offset = new Vector(0, 200);
        services.RunJobs();
        Reattach(services, target);

        Assert.Equal(-200, GetOffsetY(content));
    }

    [Fact]
    public void User_Implicit_Animations_Survive_Reattach_And_Get_Offset_Animation()
    {
        using var services = CreateServices();
        var target = CreateTarget(new Border { Height = 1000 });
        var scrollViewer = (ScrollViewer)target.Content!;
        scrollViewer.Loaded += (_, _) =>
        {
            var visual = ElementComposition.GetElementVisual(scrollViewer)!;
            var animation = visual.Compositor.CreateScalarKeyFrameAnimation();
            animation.Target = "Opacity";
            animation.InsertExpressionKeyFrame(1.0f, "this.FinalValue");
            animation.Duration = TimeSpan.FromMilliseconds(100);
            var animations = visual.Compositor.CreateImplicitAnimationCollection();
            animations["Opacity"] = animation;
            visual.ImplicitAnimations = animations;
        };

        services.TopLevel.Content = target;
        services.RunJobs();
        Reattach(services, target);

        Assert.True(ElementComposition.GetElementVisual(scrollViewer)!.ImplicitAnimations?.ContainsKey("Opacity"));
        Assert.True(HasOffsetAnimation(scrollViewer));
    }

    [Fact]
    public void Offset_Animations_Are_Restored_Before_Reattached_Container_Raises_Loaded()
    {
        using var services = CreateServices();
        var target = CreateTarget(new Border { Height = 1000 });
        var scrollViewer = (ScrollViewer)target.Content!;

        services.TopLevel.Content = target;
        services.RunJobs();

        bool? hasAnimations = null;
        target.Loaded += (_, _) => hasAnimations =
            HasOffsetAnimation(target.Visualizer!) && HasOffsetAnimation(scrollViewer);
        Reattach(services, target);

        Assert.True(hasAnimations);
    }

    [Fact]
    public void Pull_Moves_Content_And_Raises_RefreshRequested_Once_After_Several_Reattaches()
    {
        using var services = CreateServices();
        var content = new Border { Height = 1000 };
        var target = CreateTarget(content);
        var scrollViewer = (ScrollViewer)target.Content!;
        var raised = 0;
        target.RefreshRequested += (_, _) => raised++;

        services.TopLevel.Content = target;
        services.RunJobs();

        for (var i = 0; i < 3; i++)
        {
            Reattach(services, target);
        }

        var touch = new TouchTestHelper();
        touch.Down(scrollViewer, new Point(50, 10));
        touch.Move(scrollViewer, new Point(50, 200));
        services.RunJobs();

        Assert.Equal(RefreshContainer.DefaultPullDimensionSize, GetOffsetY(content));

        touch.Up(scrollViewer, new Point(50, 200));
        services.RunJobs();

        Assert.Equal(1, raised);
    }

    [Fact]
    public void RequestRefresh_Moves_Current_Content_Of_ScrollViewer_Only()
    {
        using var services = CreateServices();
        var oldContent = new Border { Height = 1000 };
        var newContent = new Border { Height = 1000 };
        var target = CreateTarget(oldContent);
        var panel = new Panel { Children = { target } };
        target.RefreshRequested += (_, e) => e.GetDeferral();

        services.TopLevel.Content = panel;
        services.RunJobs();
        ((ScrollViewer)target.Content!).Content = newContent;
        panel.Children.Add(oldContent);
        services.RunJobs();
        var oldContentOffset = GetOffsetY(oldContent);
        target.RequestRefresh();
        services.RunJobs();

        Assert.Equal(oldContentOffset, GetOffsetY(oldContent));
        Assert.Equal(RefreshContainer.DefaultPullDimensionSize, GetOffsetY(newContent));
        Assert.Equal(RefreshContainer.DefaultPullDimensionSize, GetOffsetY(target.Visualizer!));
    }

    [Fact]
    public void RequestRefresh_Does_Not_Move_ScrollViewer_Moved_Out_Of_Container()
    {
        using var services = CreateServices();
        var oldContent = new Border { Height = 1000 };
        var target = CreateTarget(oldContent);
        var oldScrollViewer = (ScrollViewer)target.Content!;
        var holder = new Panel();
        target.RefreshRequested += (_, e) => e.GetDeferral();

        services.TopLevel.Content = new StackPanel { Children = { target, holder } };
        services.RunJobs();
        target.Content = CreateScrollViewer(new Border { Height = 1000 });
        holder.Children.Add(oldScrollViewer);
        services.RunJobs();
        var oldContentOffset = GetOffsetY(oldContent);
        target.RequestRefresh();
        services.RunJobs();

        Assert.Equal(oldContentOffset, GetOffsetY(oldContent));
    }

    [Fact]
    public void Content_Replaced_During_Refresh_Is_At_Its_Layout_Position_After_Completion()
    {
        using var services = CreateServices();
        var target = CreateTarget(new Border { Height = 1000 });
        var scrollViewer = (ScrollViewer)target.Content!;
        var newContent = new Border { Height = 1000, Margin = new Thickness(0, 20, 0, 0) };
        RefreshCompletionDeferral? deferral = null;
        target.RefreshRequested += (_, e) => deferral = e.GetDeferral();

        services.TopLevel.Content = target;
        services.RunJobs();
        target.RequestRefresh();
        services.RunJobs();
        scrollViewer.Content = newContent;
        services.RunJobs();
        deferral!.Complete();
        services.RunJobs();

        Assert.Equal(newContent.Bounds.Top, GetOffsetY(newContent));
    }

    private static void Reattach(CompositorTestServices services, RefreshContainer target)
    {
        services.TopLevel.Content = null;
        services.RunJobs();
        services.TopLevel.Content = target;
        services.RunJobs();
    }

    private static CompositorTestServices CreateServices()
    {
        var services = new CompositorTestServices(new Size(400, 400));

        services.TopLevel.Resources[typeof(RefreshVisualizer)] = new ControlTheme(typeof(RefreshVisualizer))
        {
            Setters =
            {
                new Setter(TemplatedControl.TemplateProperty,
                    new FuncControlTemplate<RefreshVisualizer>((_, scope) =>
                        new Grid { Name = "PART_Root" }.RegisterInNameScope(scope))),
                new Setter(ContentControl.ContentProperty,
                    new FuncTemplate<Control>(() => new Border { Width = 20, Height = 20 })),
            }
        };

        return services;
    }

    private static RefreshContainer CreateTarget(Control content)
    {
        return new RefreshContainer
        {
            Template = new FuncControlTemplate<RefreshContainer>((parent, scope) => new Grid
            {
                Children =
                {
                    new ContentPresenter
                    {
                        Name = "PART_ContentPresenter",
                        [~ContentPresenter.ContentProperty] = parent[~ContentControl.ContentProperty],
                    }.RegisterInNameScope(scope),
                    new Grid { Name = "PART_RefreshVisualizerPresenter" }.RegisterInNameScope(scope),
                }
            }),
            Content = CreateScrollViewer(content),
        };
    }

    private static ScrollViewer CreateScrollViewer(Control content)
    {
        return new ScrollViewer
        {
            Template = new FuncControlTemplate<ScrollViewer>(ScrollViewerTests.CreateTemplate),
            Content = content,
        };
    }

    private static double GetOffsetY(Visual visual) => ElementComposition.GetElementVisual(visual)!.Offset.Y;

    private static bool HasOffsetAnimation(Visual visual) =>
        ElementComposition.GetElementVisual(visual)!.ImplicitAnimations?.ContainsKey("Offset") == true;
}
