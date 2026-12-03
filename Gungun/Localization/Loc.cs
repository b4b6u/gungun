using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Gungun.Localization;

/// <summary>
/// The markup hooks: <c>loc:Loc.Text="shellpage.glass-clarity"</c> puts a key on an element, and the
/// service keeps that property filled for the life of the element.
/// </summary>
/// <remarks>
/// WinUI has no custom markup extensions, so an attached property per target property is the
/// smallest thing that reads properly in XAML. Each one registers the element's real dependency
/// property with <see cref="LocalizationService"/>; the language change then lands on the property
/// directly, which is why a flyout, a tray row or a dialog gets translated by the same mechanism as
/// the main window, with no per-window plumbing.
///
/// The property is resolved from the element's own type rather than assumed: <c>Text</c> is a
/// TextBlock's text or a TextBox's, and <c>Content</c> is whatever ContentControl the element
/// derives from. An element that has no such property is left alone rather than failing the build.
/// </remarks>
public static class Loc
{
    /// <summary>Text on a TextBlock, TextBox or PasswordBox.</summary>
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached(
        "Text",
        typeof(string),
        typeof(Loc),
        new PropertyMetadata(null, (target, args) => Attach(target, args, TextOf)));

    /// <summary>Content on a Button, CheckBox, ToolTip or any other ContentControl.</summary>
    public static readonly DependencyProperty ContentProperty = DependencyProperty.RegisterAttached(
        "Content",
        typeof(string),
        typeof(Loc),
        new PropertyMetadata(null, (target, args) => Attach(target, args, ContentOf)));

    /// <summary>Header on a TabViewItem, Expander or PivotItem.</summary>
    public static readonly DependencyProperty HeaderProperty = DependencyProperty.RegisterAttached(
        "Header",
        typeof(string),
        typeof(Loc),
        new PropertyMetadata(null, (target, args) => Attach(target, args, HeaderOf)));

    /// <summary>Placeholder text on a TextBox, PasswordBox or AutoSuggestBox.</summary>
    public static readonly DependencyProperty PlaceholderProperty = DependencyProperty.RegisterAttached(
        "Placeholder",
        typeof(string),
        typeof(Loc),
        new PropertyMetadata(null, (target, args) => Attach(target, args, PlaceholderOf)));

    /// <summary>The accessible name a screen reader announces.</summary>
    public static readonly DependencyProperty NameProperty = DependencyProperty.RegisterAttached(
        "Name",
        typeof(string),
        typeof(Loc),
        new PropertyMetadata(null, (target, args) => Attach(target, args, _ => AutomationProperties.NameProperty)));

    /// <summary>A hover tooltip, for the icon-only buttons.</summary>
    public static readonly DependencyProperty ToolTipProperty = DependencyProperty.RegisterAttached(
        "ToolTip",
        typeof(string),
        typeof(Loc),
        new PropertyMetadata(null, (target, args) => Attach(target, args, _ => ToolTipService.ToolTipProperty)));

    public static string? GetText(DependencyObject target) => (string?)target.GetValue(TextProperty);

    public static void SetText(DependencyObject target, string? value) => target.SetValue(TextProperty, value);

    public static string? GetContent(DependencyObject target) => (string?)target.GetValue(ContentProperty);

    public static void SetContent(DependencyObject target, string? value) => target.SetValue(ContentProperty, value);

    public static string? GetHeader(DependencyObject target) => (string?)target.GetValue(HeaderProperty);

    public static void SetHeader(DependencyObject target, string? value) => target.SetValue(HeaderProperty, value);

    public static string? GetPlaceholder(DependencyObject target) => (string?)target.GetValue(PlaceholderProperty);

    public static void SetPlaceholder(DependencyObject target, string? value) => target.SetValue(PlaceholderProperty, value);

    public static string? GetName(DependencyObject target) => (string?)target.GetValue(NameProperty);

    public static void SetName(DependencyObject target, string? value) => target.SetValue(NameProperty, value);

    public static string? GetToolTip(DependencyObject target) => (string?)target.GetValue(ToolTipProperty);

    public static void SetToolTip(DependencyObject target, string? value) => target.SetValue(ToolTipProperty, value);

    /// <summary>Fills a property from code, for elements built in a code-behind rather than in XAML.</summary>
    public static void Set(DependencyObject target, DependencyProperty property, string key) =>
        LocalizationService.Instance.Bind(target, property, key);

    /// <summary>A string for code that builds UI: menus, dialogs, notifications.</summary>
    public static string T(string key) => LocalizationService.Instance.Text(key);

    /// <summary>
    /// A string for code, with the English it was written with as the fallback. Code paths outnumber
    /// XAML attributes by an order of magnitude, and a missing key there should leave a correct
    /// English line rather than a humanised key; the validator still reports the gap.
    /// </summary>
    public static string T(string key, string english) =>
        Localization.Strings.Get(key, english);

    /// <summary>A string with placeholders, and the English it was written with as the floor.</summary>
    public static string T(string key, string english, object? values) =>
        LocalizationService.Instance.Text(key, english, values);

    /// <summary>A string with <c>{placeholders}</c> filled from an anonymous object.</summary>
    public static string T(string key, object? values) => LocalizationService.Instance.Text(key, values);

    private static void Attach(
        DependencyObject target,
        DependencyPropertyChangedEventArgs args,
        Func<DependencyObject, DependencyProperty?> resolve)
    {
        if (args.NewValue is not string key || key.Length == 0)
        {
            return;
        }

        if (resolve(target) is { } property)
        {
            LocalizationService.Instance.Bind(target, property, key);
        }
    }

    private static DependencyProperty? TextOf(DependencyObject target) => target switch
    {
        TextBlock => TextBlock.TextProperty,
        TextBox => TextBox.TextProperty,
        PasswordBox => PasswordBox.PasswordProperty,
        _ => null,
    };

    private static DependencyProperty? ContentOf(DependencyObject target) =>
        target is ContentControl ? ContentControl.ContentProperty : null;

    private static DependencyProperty? HeaderOf(DependencyObject target) => target switch
    {
        TabViewItem => TabViewItem.HeaderProperty,
        Expander => Expander.HeaderProperty,
        _ => null,
    };

    private static DependencyProperty? PlaceholderOf(DependencyObject target) => target switch
    {
        TextBox => TextBox.PlaceholderTextProperty,
        PasswordBox => PasswordBox.PlaceholderTextProperty,
        AutoSuggestBox => AutoSuggestBox.PlaceholderTextProperty,
        _ => null,
    };
}
