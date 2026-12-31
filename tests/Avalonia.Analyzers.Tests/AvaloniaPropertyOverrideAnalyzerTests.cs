using System.Diagnostics.CodeAnalysis;
using System.Threading.Tasks;
using Avalonia.Analyzers.Tests.GeneratedProperties;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Testing;
using Microsoft.CodeAnalysis.Testing;
using Xunit;

namespace Avalonia.Analyzers.Tests;

public class AvaloniaPropertyOverrideAnalyzerTests
{
    private static Task Verify([StringSyntax("csharp")] string source)
    {
        var test = new AvaloniaPropertyOverrideAnalyzerTest
        {
            TestCode = """
                       #nullable enable
                       using Avalonia;
                       using Avalonia.Controls;

                       """ + source
        };

        return test.RunAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public Task Override_Outside_Static_Constructor_Reports_AVA2004() => Verify(
        """
        public class MyControl : Control
        {
            public static readonly StyledProperty<bool> FooProperty =
                AvaloniaProperty.Register<MyControl, bool>(nameof(Foo));

            public MyControl()
            {
                {|AVA2004:FooProperty.OverrideDefaultValue<MyControl>(true)|};
            }

            public bool Foo
            {
                get => GetValue(FooProperty);
                set => SetValue(FooProperty, value);
            }
        }
        """);

    [Fact]
    public Task Direct_Property_Override_Outside_Static_Constructor_Reports_AVA2004() => Verify(
        """
        public class MyControl : Control
        {
            public static readonly DirectProperty<MyControl, string?> NameProperty =
                AvaloniaProperty.RegisterDirect<MyControl, string?>(nameof(Name), o => o.Name, (o, v) => o.Name = v);

            private string? _name;

            public string? Name
            {
                get => _name;
                set => SetAndRaise(NameProperty, ref _name, value);
            }

            public void Reset()
            {
                {|AVA2004:NameProperty.OverrideMetadata<MyControl>(new DirectPropertyMetadata<string?>(null))|};
            }
        }
        """);

    [Fact]
    public Task Override_For_Other_Type_Reports_AVA2005() => Verify(
        """
        public class MyControl : Control
        {
            public static readonly StyledProperty<bool> FooProperty =
                AvaloniaProperty.Register<MyControl, bool>(nameof(Foo));

            static MyControl()
            {
                {|AVA2005:FooProperty.OverrideDefaultValue<OtherControl>(true)|};
            }

            public bool Foo
            {
                get => GetValue(FooProperty);
                set => SetValue(FooProperty, value);
            }
        }

        public class OtherControl : Control
        {
        }
        """);

    [Fact]
    public Task Override_In_Static_Constructor_Does_Not_Report() => Verify(
        """
        public class MyControl : Control
        {
            static MyControl()
            {
                FocusableProperty.OverrideDefaultValue<MyControl>(true);
            }
        }
        """);

    [Fact]
    public Task Override_For_Own_Type_In_Helper_Is_Still_Not_Static_Initialization() => Verify(
        """
        public class MyControl : Control
        {
            public static readonly StyledProperty<bool> FooProperty =
                AvaloniaProperty.Register<MyControl, bool>(nameof(Foo));

            static MyControl()
            {
                Setup();
            }

            private static void Setup()
            {
                {|AVA2004:FooProperty.OverrideDefaultValue<MyControl>(true)|};
            }

            public bool Foo
            {
                get => GetValue(FooProperty);
                set => SetValue(FooProperty, value);
            }
        }
        """);

    [Fact]
    public Task Override_With_TypeParameter_Argument_Does_Not_Report() => Verify(
        """
        public static class PropertyHelpers
        {
            public static void ApplyDefaults<TOwner>(StyledProperty<bool> property)
                where TOwner : AvaloniaObject
            {
                property.OverrideDefaultValue<TOwner>(true);
            }
        }
        """);

    private class AvaloniaPropertyOverrideAnalyzerTest : CSharpAnalyzerTest<AvaloniaPropertyOverrideAnalyzer, DefaultVerifier>
    {
        public AvaloniaPropertyOverrideAnalyzerTest()
        {
            ReferenceAssemblies = new ReferenceAssemblies(TestReferences.DefaultTargetFramework);
            foreach (var reference in TestReferences.All.Value)
            {
                TestState.AdditionalReferences.Add(reference);
            }

            TestState.AdditionalReferences.Add(MetadataReference.CreateFromFile(typeof(Avalonia.Controls.Control).Assembly.Location));
        }
    }
}
