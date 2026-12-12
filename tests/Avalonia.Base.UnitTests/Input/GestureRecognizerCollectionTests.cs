using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.GestureRecognizers;
using Avalonia.UnitTests;
using Xunit;

namespace Avalonia.Base.UnitTests.Input;

public class GestureRecognizerCollectionTests : ScopedTestBase
{
    [Fact]
    public void Added_Recognizer_Follows_TemplatedParent_Of_Target()
    {
        var border = new Border();
        var recognizer = new PinchGestureRecognizer();
        var templatedParent = new Border();

        border.GestureRecognizers.Add(recognizer);
        border.TemplatedParent = templatedParent;

        Assert.Same(templatedParent, recognizer.TemplatedParent);
    }

    [Fact]
    public void Removed_Recognizer_Does_Not_Follow_TemplatedParent_Of_Target()
    {
        var border = new Border();
        var recognizer = new PinchGestureRecognizer();

        border.GestureRecognizers.Add(recognizer);
        border.GestureRecognizers.Remove(recognizer);
        border.TemplatedParent = new Border();

        Assert.Null(recognizer.TemplatedParent);
    }
}
