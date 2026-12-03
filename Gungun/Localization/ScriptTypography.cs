using System;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace Gungun.Localization;

/// <summary>
/// The layout half of shipping seven Indic scripts: zero letter-spacing while one of them is
/// active, and line boxes tall enough that stacked marks are not clipped.
/// </summary>
/// <remarks>
/// Devanagari, Bengali, Tamil, Telugu, Kannada and Malayalam attach vowel signs and conjuncts to a
/// base glyph. Letter-spacing pulls those apart into floating marks, so the app's tracked headings
/// (the wordmark at 1.4 px, the rail labels at 0.6) are turned off whenever an Indic language is
/// active - not by editing each of them, but by walking the live trees once per switch.
///
/// The originals are remembered per element, because switching back to English has to restore the
/// design's tracking rather than leave everything at zero. Only wrapped text gets a line height: a
/// single-line label given one would grow its own row for no reason.
/// </remarks>
internal static class ScriptTypography
{
    /// <summary>1.55 sits inside the 1.45-1.6 band that keeps Telugu and Kannada stacks apart.</summary>
    private const double LineStretch = 1.55;

    private static readonly List<WeakReference<FrameworkElement>> Roots = new();
    private static readonly List<TextEntry> Text = new();
    private static readonly List<ControlEntry> Controls = new();

    /// <summary>Registers a window's root so it follows the language, and applies it straight away.</summary>
    internal static void Attach(FrameworkElement root)
    {
        Roots.Add(new WeakReference<FrameworkElement>(root));
        ApplyAll();
    }

    /// <summary>Re-applies the active language's typography to every registered window.</summary>
    internal static void ApplyAll()
    {
        var indic = LocalizationService.Instance.IsIndic;

        for (var index = Roots.Count - 1; index >= 0; index--)
        {
            if (!Roots[index].TryGetTarget(out var root))
            {
                Roots.RemoveAt(index);
                continue;
            }

            Walk(root, indic);
        }

        if (!indic)
        {
            Restore();
        }
    }

    private static void Walk(DependencyObject element, bool indic)
    {
        var count = VisualTreeHelper.GetChildrenCount(element);

        for (var index = 0; index < count; index++)
        {
            var child = VisualTreeHelper.GetChild(element, index);

            if (child is TextBlock block)
            {
                Dress(block, indic);
            }
            else if (child is Control control)
            {
                Dress(control, indic);
            }

            Walk(child, indic);
        }
    }

    private static void Dress(TextBlock block, bool indic)
    {
        if (!indic)
        {
            return;
        }

        var entry = Text.Find(candidate => candidate.Is(block));

        if (entry is null)
        {
            entry = new TextEntry(block);
            Text.Add(entry);
        }

        if (block.CharacterSpacing != 0)
        {
            block.CharacterSpacing = 0;
        }

        if (block.TextWrapping == TextWrapping.Wrap && !entry.HasLineHeight)
        {
            entry.HasLineHeight = true;
            block.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            block.LineHeight = Math.Max(block.LineHeight, Math.Round(block.FontSize * LineStretch));
        }
    }

    private static void Dress(Control control, bool indic)
    {
        if (!indic || control.CharacterSpacing == 0)
        {
            return;
        }

        var entry = Controls.Find(candidate => candidate.Is(control));

        if (entry is null)
        {
            entry = new ControlEntry(control);
            Controls.Add(entry);
        }

        control.CharacterSpacing = 0;
    }

    private static void Restore()
    {
        for (var index = Text.Count - 1; index >= 0; index--)
        {
            if (Text[index].TryRestore())
            {
                Text.RemoveAt(index);
            }
        }

        for (var index = Controls.Count - 1; index >= 0; index--)
        {
            if (Controls[index].TryRestore())
            {
                Controls.RemoveAt(index);
            }
        }
    }

    /// <summary>A text block's design values, kept so a switch back to a Latin script is lossless.</summary>
    private sealed class TextEntry
    {
        private readonly WeakReference<TextBlock> _block;
        private readonly int _spacing;

        internal TextEntry(TextBlock block)
        {
            _block = new WeakReference<TextBlock>(block);
            _spacing = block.CharacterSpacing;
        }

        internal bool HasLineHeight { get; set; }

        internal bool Is(TextBlock block) => _block.TryGetTarget(out var target) && ReferenceEquals(target, block);

        /// <summary>Puts the design's tracking back; true once the element is gone.</summary>
        internal bool TryRestore()
        {
            if (!_block.TryGetTarget(out var block))
            {
                return true;
            }

            block.CharacterSpacing = _spacing;

            if (HasLineHeight)
            {
                block.ClearValue(TextBlock.LineHeightProperty);
                block.ClearValue(TextBlock.LineStackingStrategyProperty);
            }

            return false;
        }
    }

    /// <summary>The same idea for buttons, tabs and other controls that draw their own label.</summary>
    private sealed class ControlEntry
    {
        private readonly WeakReference<Control> _control;
        private readonly int _spacing;

        internal ControlEntry(Control control)
        {
            _control = new WeakReference<Control>(control);
            _spacing = control.CharacterSpacing;
        }

        internal bool Is(Control control) => _control.TryGetTarget(out var target) && ReferenceEquals(target, control);

        internal bool TryRestore()
        {
            if (!_control.TryGetTarget(out var control))
            {
                return true;
            }

            control.CharacterSpacing = _spacing;
            return false;
        }
    }
}
