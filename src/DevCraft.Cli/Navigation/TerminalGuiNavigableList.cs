using System.Collections.ObjectModel;
using Terminal.Gui.App;
using Terminal.Gui.Input;
using Terminal.Gui.ViewBase;
using Terminal.Gui.Views;

namespace DevCraft.Cli.Navigation;

/// <summary>
/// A Terminal.Gui list window under the DevCraft header: arrows move, Space or Enter opens the row, and single keys
/// refresh, toggle, filter, create or go back (Beta 12 TASK-010, R2.2, R3.2).
/// </summary>
public static class TerminalGuiNavigableList
{
    /// <summary>The intent a key stands for, or null to let the list handle it (arrows, paging).</summary>
    public static NavigationIntent? IntentFor(Key key)
    {
        if (key == Key.Space || key == Key.Enter)
        {
            return NavigationIntent.Open;
        }

        if (key == Key.Esc)
        {
            return NavigationIntent.Back;
        }

        if (key == Key.R || key == Key.F5)
        {
            return NavigationIntent.Refresh;
        }

        if (key == Key.T)
        {
            return NavigationIntent.Toggle;
        }

        if (key == Key.N)
        {
            return NavigationIntent.New;
        }

        return key == new Key('/') ? NavigationIntent.Filter : null;
    }

    public static NavigationResult Show(NavigationListOptions options)
    {
        NavigationResult result = new(NavigationIntent.Back, null);

        using IApplication app = Application.Create();
        app.Init();

        using Window window = new()
        {
            Title = $"{options.Title} - {options.Hints}",
            Width = Dim.Fill(),
            Height = Dim.Fill(),
        };

        int row = TerminalGuiHeader.AddTo(window, app.Screen.Height);
        foreach (string note in options.Notes ?? [])
        {
            window.Add(new Label { Text = note, X = 0, Y = row++, Width = Dim.Fill(), Height = 1 });
        }

        if (options.Items.Count == 0)
        {
            window.Add(new Label { Text = "(nothing to show)", X = 0, Y = row++, Width = Dim.Fill(), Height = 1 });
        }

        ListView list = new()
        {
            X = 0,
            Y = row,
            Width = Dim.Fill(),
            Height = Dim.Fill(),
        };
        list.SetSource(new ObservableCollection<string>(options.Items.Select(item => item.Label)));
        if (options.Items.Count > 0)
        {
            list.SelectedItem = 0;
        }

        void Finish(NavigationIntent intent)
        {
            string? id = intent == NavigationIntent.Open && list.SelectedItem is int index && index >= 0 && index < options.Items.Count
                ? options.Items[index].Id
                : null;
            if (intent == NavigationIntent.Open && id is null)
            {
                return;
            }

            result = new NavigationResult(intent, id);
            app.RequestStop(window);
        }

        void OnKey(object? sender, Key key)
        {
            if (IntentFor(key) is { } intent)
            {
                key.Handled = true;
                Finish(intent);
            }
        }

        list.KeyDown += OnKey;
        window.KeyDown += OnKey;
        window.Add(list);
        list.SetFocus();

        app.Run(window);

        return result;
    }
}
