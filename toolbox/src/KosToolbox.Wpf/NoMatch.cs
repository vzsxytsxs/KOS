using System.Collections;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace KosToolbox.Wpf;

/// <summary>
/// What a filtered list says when the search or the filter hides every row. <c>Text</c> on a list of the <c>DataList</c> mold is that
/// sentence; it shows only while the list has rows to filter and none passes, so a list that is still being read, or that has
/// nothing to list, stays with the page's own words for that. A page that hands the list its rows already filtered says so itself
/// with <c>When</c>. A list of another mold shows its own line while <c>Showing</c>.
/// </summary>
public static class NoMatch
{
    public static readonly DependencyProperty TextProperty = DependencyProperty.RegisterAttached("Text", typeof(string), typeof(NoMatch),
        new PropertyMetadata(null, (d, e) =>
        {
            if (d is not ItemsControl list) return;
            if (!(bool)list.GetValue(WatchedProperty)) // once per list, whatever Text becomes later; the handler lives and dies with the list's own Items
            {
                list.SetValue(WatchedProperty, true);
                ((INotifyCollectionChanged)list.Items).CollectionChanged += (_, _) => Update(list);
            }
            Update(list);
        }));

    static readonly DependencyProperty WatchedProperty = DependencyProperty.RegisterAttached("Watched", typeof(bool), typeof(NoMatch), new PropertyMetadata(false));

    public static string? GetText(DependencyObject d) => (string?)d.GetValue(TextProperty);
    public static void SetText(DependencyObject d, string? value) => d.SetValue(TextProperty, value);

    static readonly DependencyPropertyKey ShowingKey = DependencyProperty.RegisterAttachedReadOnly("Showing", typeof(bool), typeof(NoMatch), new PropertyMetadata(false));
    public static readonly DependencyProperty ShowingProperty = ShowingKey.DependencyProperty;
    public static bool GetShowing(DependencyObject d) => (bool)d.GetValue(ShowingProperty);

    /// <summary>For a list whose rows come already filtered: the page's own "there are rows, none passes".</summary>
    public static readonly DependencyProperty WhenProperty = DependencyProperty.RegisterAttached("When", typeof(bool), typeof(NoMatch),
        new PropertyMetadata(false, (d, _) => { if (d is ItemsControl list) Update(list); }));
    public static bool GetWhen(DependencyObject d) => (bool)d.GetValue(WhenProperty);
    public static void SetWhen(DependencyObject d, bool value) => d.SetValue(WhenProperty, value);

    static void Update(ItemsControl list)
    {
        var showing = list.Items.IsEmpty && (GetWhen(list) || HasRows(list.ItemsSource));
        list.SetValue(ShowingKey, showing);
        // a list's automation peer shows only its rows, not the mold's text: a screen reader hears the sentence from the list itself
        if (showing) AutomationProperties.SetHelpText(list, GetText(list) ?? "");
        else list.ClearValue(AutomationProperties.HelpTextProperty);
    }

    /// <summary>Whether what the list is made from has any row, shown or not.</summary>
    internal static bool HasRows(IEnumerable? source)
    {
        if (source is ICollectionView view) source = view.SourceCollection;
        if (source is null) return false;
        if (source is ICollection c) return c.Count > 0;
        var e = source.GetEnumerator();
        try { return e.MoveNext(); }
        finally { (e as IDisposable)?.Dispose(); }
    }
}
