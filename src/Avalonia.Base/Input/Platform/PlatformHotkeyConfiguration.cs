using System;
using System.Collections.Generic;
using Avalonia.Metadata;

namespace Avalonia.Input.Platform
{
    /// <summary>
    /// The PlatformHotkeyConfiguration class represents a configuration for platform-specific hotkeys in an Avalonia application. 
    /// </summary>
    public sealed class PlatformHotkeyConfiguration
    {
        private KeyModifiers _accessKeyModifier = KeyModifiers.Alt;

        [PrivateApi]
        public static PlatformHotkeyConfiguration Apple
        {
            get
            {
                var hotkeys = new PlatformHotkeyConfiguration(KeyModifiers.Meta, wholeWordTextActionModifiers: KeyModifiers.Alt);
                hotkeys.MoveCursorToTheStartOfLine.Add(new KeyGesture(Key.Left, hotkeys.CommandModifiers));
                hotkeys.MoveCursorToTheStartOfLineWithSelection.Add(new KeyGesture(Key.Left, hotkeys.CommandModifiers | hotkeys.SelectionModifiers));
                hotkeys.MoveCursorToTheEndOfLine.Add(new KeyGesture(Key.Right, hotkeys.CommandModifiers));
                hotkeys.MoveCursorToTheEndOfLineWithSelection.Add(new KeyGesture(Key.Right, hotkeys.CommandModifiers | hotkeys.SelectionModifiers));
                return hotkeys;
            }
        }

        [PrivateApi]
        public PlatformHotkeyConfiguration() : this(KeyModifiers.Control)
        {

        }

        [PrivateApi]
        public PlatformHotkeyConfiguration(KeyModifiers commandModifiers,
            KeyModifiers selectionModifiers = KeyModifiers.Shift,
            KeyModifiers wholeWordTextActionModifiers = KeyModifiers.Control)
        {
            CommandModifiers = commandModifiers;
            SelectionModifiers = selectionModifiers;
            WholeWordTextActionModifiers = wholeWordTextActionModifiers;
            Copy = new List<KeyGesture>
            {
                new KeyGesture(Key.C, commandModifiers),
                new KeyGesture(Key.Insert, KeyModifiers.Control)
            };
            Cut = new List<KeyGesture>
            {
                new KeyGesture(Key.X, commandModifiers)
            };
            Paste = new List<KeyGesture>
            {
                new KeyGesture(Key.V, commandModifiers),
                new KeyGesture(Key.Insert, KeyModifiers.Shift)
            };
            Undo = new List<KeyGesture>
            {
                new KeyGesture(Key.Z, commandModifiers)
            };
            Redo = new List<KeyGesture>
            {
                new KeyGesture(Key.Y, commandModifiers),
                new KeyGesture(Key.Z, commandModifiers | selectionModifiers)
            };
            SelectAll = new List<KeyGesture>
            {
                new KeyGesture(Key.A, commandModifiers)
            };
            MoveCursorToTheStartOfLine = new List<KeyGesture>
            {
                new KeyGesture(Key.Home)
            };
            MoveCursorToTheEndOfLine = new List<KeyGesture>
            {
                new KeyGesture(Key.End)
            };
            MoveCursorToTheStartOfDocument = new List<KeyGesture>
            {
                new KeyGesture(Key.Home, commandModifiers)
            };
            MoveCursorToTheEndOfDocument = new List<KeyGesture>
            {
                new KeyGesture(Key.End, commandModifiers)
            };
            MoveCursorToTheStartOfLineWithSelection = new List<KeyGesture>
            {
                new KeyGesture(Key.Home, selectionModifiers)
            };
            MoveCursorToTheEndOfLineWithSelection = new List<KeyGesture>
            {
                new KeyGesture(Key.End, selectionModifiers)
            };
            MoveCursorToTheStartOfDocumentWithSelection = new List<KeyGesture>
            {
                new KeyGesture(Key.Home, commandModifiers | selectionModifiers)
            };
            MoveCursorToTheEndOfDocumentWithSelection = new List<KeyGesture>
            {
                new KeyGesture(Key.End, commandModifiers | selectionModifiers)
            };
            OpenContextMenu = new List<KeyGesture>
            {
                new KeyGesture(Key.Apps)
            };
            Back = new List<KeyGesture>
            {
                new KeyGesture(Key.Left, KeyModifiers.Alt)
            };
            PageLeft = new List<KeyGesture>
            {
                new KeyGesture(Key.PageUp, KeyModifiers.Shift)
            };
            PageRight = new List<KeyGesture>
            {
                new KeyGesture(Key.PageDown, KeyModifiers.Shift)
            };
            PageUp = new List<KeyGesture>
            {
                new KeyGesture(Key.PageUp)
            };
            PageDown = new List<KeyGesture>
            {
                new KeyGesture(Key.PageDown)
            };
        }

        /// <summary>
        /// Gets or sets the modifier used to reveal and activate access keys.
        /// Set this before creating windows. Alt (the default), Control and Meta are supported.
        /// </summary>
        public KeyModifiers AccessKeyModifier
        {
            get => _accessKeyModifier;
            set
            {
                if (value is not (KeyModifiers.Alt or KeyModifiers.Control or KeyModifiers.Meta))
                    throw new ArgumentOutOfRangeException(nameof(value));

                _accessKeyModifier = value;
            }
        }

        public KeyModifiers CommandModifiers { get; set; }
        public KeyModifiers WholeWordTextActionModifiers { get; set; }
        public KeyModifiers SelectionModifiers { get; set; }
        public List<KeyGesture> Copy { get; set; }
        public List<KeyGesture> Cut { get; set; }
        public List<KeyGesture> Paste { get; set; }
        public List<KeyGesture> Undo { get; set; }
        public List<KeyGesture> Redo { get; set; }
        public List<KeyGesture> SelectAll { get; set; }
        public List<KeyGesture> MoveCursorToTheStartOfLine { get; set; }
        public List<KeyGesture> MoveCursorToTheEndOfLine { get; set; }
        public List<KeyGesture> MoveCursorToTheStartOfDocument { get; set; }
        public List<KeyGesture> MoveCursorToTheEndOfDocument { get; set; }
        public List<KeyGesture> MoveCursorToTheStartOfLineWithSelection { get; set; }
        public List<KeyGesture> MoveCursorToTheEndOfLineWithSelection { get; set; }
        public List<KeyGesture> MoveCursorToTheStartOfDocumentWithSelection { get; set; }
        public List<KeyGesture> MoveCursorToTheEndOfDocumentWithSelection { get; set; }
        public List<KeyGesture> OpenContextMenu { get; set; }
        public List<KeyGesture> Back { get; set; }
        public List<KeyGesture> PageUp { get; set; }
        public List<KeyGesture> PageDown { get; set; }
        public List<KeyGesture> PageRight { get; set; }
        public List<KeyGesture> PageLeft { get; set; }
    }
}
