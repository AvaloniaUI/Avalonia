using System;
using System.Collections.Generic;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Xunit;

namespace Avalonia.Base.UnitTests.Input
{
    public class KeyGestureTests
    {
        public static readonly IEnumerable<object[]> ParseData = new object[][]
        {
            new object[]{"Ctrl+A", "⌃ A", new KeyGesture(Key.A, KeyModifiers.Control)},
            new object[]{"  \tShift\t+Alt +B", "  \t⇧\t ⌥  B", new KeyGesture(Key.B, KeyModifiers.Shift | KeyModifiers.Alt) },
            new object[]{"Control++", "⌃ +", new KeyGesture(Key.OemPlus, KeyModifiers.Control) },
            new object[]{ "Shift+⌘+A", "⇧ ⌘ A", new KeyGesture(Key.A, KeyModifiers.Meta | KeyModifiers.Shift) },
            new object[]{ "Shift+Cmd+A", "⇧ ⌘ A", new KeyGesture(Key.A, KeyModifiers.Meta | KeyModifiers.Shift) },
            new object[]{"None", "None", new KeyGesture(Key.None)},
            new object[]{"Alt+Shift", "⌥ ⇧", new KeyGesture(Key.None, KeyModifiers.Alt | KeyModifiers.Shift)},

        };

        public static readonly IEnumerable<object[]> ToStringData = new object[][]
        {
            new object[]{new KeyGesture(Key.A), "A", "A"},
            new object[]{new KeyGesture(Key.A, KeyModifiers.Control), "Ctrl+A", "⌃ A"},
            new object[]{new KeyGesture(Key.A, KeyModifiers.Control | KeyModifiers.Shift), "Ctrl+Shift+A", "⌃ ⇧ A"},
            new object[]{new KeyGesture(Key.A, KeyModifiers.Alt | KeyModifiers.Shift), "Shift+Alt+A", "⇧ ⌥ A"},
            new object[]{new KeyGesture(Key.A, KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Shift), "Ctrl+Shift+Alt+A", "⌃ ⇧ ⌥ A"},
            new object[]{new KeyGesture(Key.A, KeyModifiers.Meta | KeyModifiers.Shift), "Shift+Cmd+A", "⇧ ⌘ A"},
            new object[]{new KeyGesture(Key.None), "None", "None"},
            new object[]{new KeyGesture(Key.None, KeyModifiers.Alt | KeyModifiers.Shift), "Shift+Alt", "⇧ ⌥"},
        };

        class AppleFormatProvider : IFormatProvider
        {
            public object? GetFormat(Type? formatType)
            {
                if (formatType == typeof(KeyGestureFormatInfo))
                {
                    return KeyGestureFormatInfo.Apple;
                }

                return null;
            }
        }

        [Theory]
        [MemberData(nameof(ParseData))]
        public void Key_Gesture_Is_Able_To_Parse_Sample_Data(string text, string _ /* Apple text */, KeyGesture gesture)
        {
            Assert.Equal(gesture, KeyGesture.Parse(text));
        }

        [Theory]
        [MemberData(nameof(ParseData))]
        public void Key_Gesture_Is_Able_To_Parse_Sample_Data_With_Apple_Format(string _ /* invariant text */, string text, KeyGesture gesture)
        {
            Assert.Equal(gesture, KeyGesture.Parse(text, KeyGestureFormatInfo.Apple));
        }

        [Theory]
        [InlineData(Key.OemMinus, Key.Subtract)]
        [InlineData(Key.OemPlus, Key.Add)]
        [InlineData(Key.OemPeriod, Key.Decimal)]
        public void Key_Gesture_Matches_NumPad_To_Regular_Digit(Key gestureKey, Key pressedKey)
        {
            var keyGesture = new KeyGesture(gestureKey);

            Assert.True(keyGesture.Matches(new KeyEventArgs
            {
                Key = pressedKey
            }));
        }

        [Theory]
        [MemberData(nameof(ToStringData))]
        public void ToString_Produces_Correct_Results(KeyGesture gesture, string expected, string _ /* Apple text */)
        {
            Assert.Equal(expected, gesture.ToString());
        }

        [Theory]
        [MemberData(nameof(ToStringData))]
        public void ToString_Produces_Correct_Results_With_Apple_Format(KeyGesture gesture, string _ /* invariant text */, string expected)
        {
            Assert.Equal(expected, gesture.ToString("p", new AppleFormatProvider()));
        }
    }
}
