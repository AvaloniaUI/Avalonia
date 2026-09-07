using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.FreeDesktop;
using Avalonia.FreeDesktop.DBusIme.IBus;
using Avalonia.Harfbuzz;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.UnitTests;
using Tmds.DBus.Protocol;
using Xunit;

namespace Avalonia.Controls.UnitTests
{
    public class IBusTextInputMethodTests : ScopedTestBase
    {
        private static TestServices Services => TestServices.MockThreadingInterface.With(
            renderInterface: new HeadlessPlatformRenderInterface(),
            standardCursorFactory: Moq.Mock.Of<Avalonia.Platform.ICursorFactory>(),
            textShaperImpl: new HarfBuzzTextShaper(),
            fontManagerImpl: new TestFontManager());

        [Fact]
        public void Hiding_The_Preedit_Removes_It_And_Showing_It_Puts_It_Back()
        {
            using var _ = UnitTestApplication.Start(Services);
            var (textBox, client, method) = Create();

            method.OnUpdatePreedit((Text("abc"), 3, true));
            Assert.Equal("xabc", textBox.Text);

            method.OnHidePreedit();
            Assert.Equal("x", textBox.Text);
            Assert.Null(((IStructuredTextInput)client).CompositionRange);

            method.OnShowPreedit();
            Assert.Equal("xabc", textBox.Text);
        }

        [Fact]
        public void An_Invisible_Preedit_Is_Delivered_When_It_Is_Shown()
        {
            using var _ = UnitTestApplication.Start(Services);
            var (textBox, _, method) = Create();

            method.OnUpdatePreedit((Text("abc"), 3, false));
            Assert.Equal("x", textBox.Text);

            method.OnShowPreedit();
            Assert.Equal("xabc", textBox.Text);

            method.OnUpdatePreedit((Text("abc"), 3, false));
            Assert.Equal("x", textBox.Text);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void The_Same_Preedit_Can_Follow_A_Commit(bool hidesBeforeCommit)
        {
            using var _ = UnitTestApplication.Start(Services);
            var (textBox, _, method) = Create();

            method.OnUpdatePreedit((Text("k"), 1, true));

            if (hidesBeforeCommit)
            {
                method.OnHidePreedit();
            }

            method.OnCommitText(Text("k"));

            if (!hidesBeforeCommit)
            {
                method.OnHidePreedit();
            }

            Assert.Equal("xk", textBox.Text);

            // The committed text does not come back as a preedit.
            method.OnShowPreedit();
            Assert.Equal("xk", textBox.Text);

            method.OnUpdatePreedit((Text("k"), 1, true));
            Assert.Equal("xkk", textBox.Text);
        }

        [Fact]
        public void The_Same_Preedit_Can_Follow_A_Commit_Without_A_Hide()
        {
            using var _ = UnitTestApplication.Start(Services);
            var (textBox, _, method) = Create();

            method.OnUpdatePreedit((Text("k"), 1, true));
            method.OnCommitText(Text("k"));
            method.OnUpdatePreedit((Text("k"), 1, true));

            Assert.Equal("xkk", textBox.Text);
        }

        [Fact]
        public void A_Preedit_Does_Not_Move_To_Another_Client()
        {
            using var _ = UnitTestApplication.Start(Services);
            var (_, _, method) = Create();
            method.OnUpdatePreedit((Text("k"), 1, true));

            var (other, otherClient) = CreateTextBox();
            ((ITextInputMethodImpl)method).SetClient(otherClient);

            method.OnShowPreedit();
            Assert.Equal("x", other.Text);

            method.OnUpdatePreedit((Text("k"), 1, true));
            Assert.Equal("xk", other.Text);
        }

        private static VariantValue Text(string text) => VariantValue.Struct(
            VariantValue.String("IBusText"), VariantValue.String(""), VariantValue.String(text));

        private static (TextBox, TextInputMethodClient, IBusX11TextInputMethod) Create()
        {
            var (textBox, client) = CreateTextBox();

            // Nothing listens there: the tests raise the signals of the input context themselves.
            var method = new IBusX11TextInputMethod(new DBusConnection("unix:path=/nonexistent"));
            ((ITextInputMethodImpl)method).SetClient(client);
            ((IX11InputMethodControl)method).Commit += text =>
                textBox.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = text });

            return (textBox, client, method);
        }

        private static (TextBox, TextInputMethodClient) CreateTextBox()
        {
            var textBox = new TextBox
            {
                Template = new FuncControlTemplate<TextBox>((_, scope) =>
                    new TextPresenter { Name = "PART_TextPresenter" }.RegisterInNameScope(scope)),
                Text = "x",
                CaretIndex = 1
            };
            textBox.ApplyTemplate();

            var args = new TextInputMethodClientRequestedEventArgs
            {
                RoutedEvent = InputElement.TextInputMethodClientRequestedEvent
            };
            textBox.RaiseEvent(args);

            return (textBox, args.Client!);
        }
    }
}
