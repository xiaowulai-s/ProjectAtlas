using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace ProjectAtlas.App.Views;

public partial class CommandPaletteWindow : Window
{
    private readonly IReadOnlyList<CommandPaletteItem> _allCommands;

    public CommandPaletteWindow(IReadOnlyList<CommandPaletteItem> commands)
    {
        InitializeComponent();
        _allCommands = commands;
        CommandsList.ItemsSource = commands;
        Loaded += (_, _) => FilterTextBox.Focus();
        PreviewKeyDown += OnPreviewKeyDown;
    }

    public CommandPaletteItem? SelectedCommand { get; private set; }

    private void FilterTextBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        var query = FilterTextBox.Text.Trim();
        CommandsList.ItemsSource = query.Length == 0
            ? _allCommands
            : _allCommands
                .Where(item => item.Label.Contains(query, StringComparison.OrdinalIgnoreCase))
                .ToList();
        CommandsList.SelectedIndex = CommandsList.Items.Count > 0 ? 0 : -1;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            Close();
        }
        else if (e.Key == Key.Enter && CommandsList.SelectedItem is CommandPaletteItem item)
        {
            SelectedCommand = item;
            DialogResult = true;
        }
    }

    private void CommandsList_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (CommandsList.SelectedItem is CommandPaletteItem item)
        {
            SelectedCommand = item;
            DialogResult = true;
        }
    }
}

public sealed record CommandPaletteItem(string Label, Action Execute);
